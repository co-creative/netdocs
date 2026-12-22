using System.Globalization;
using System.Text;
using Net.Code.Pdf.Templating.Abstractions;
using Net.Code.Pdf.Templating.IO;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>A record's SVG pages for a snapshot, its name and the layout report of the same layout.</summary>
internal sealed record SnapshotRecord(string Name, IReadOnlyList<string> Pages, LayoutReport Report, int Index);

/// <summary>
/// Compares rendered SVG pages with the approved pages in a folder (<c>&lt;name&gt;.page-&lt;n&gt;.svg</c>, by bytes)
/// and writes the result, all or nothing. Without approval it writes only its own working files: a
/// <c>.received.svg</c> per changed or added page and <c>review.html</c>, and deletes received files of the run's
/// names that are left from an earlier run; it never changes an approved page. Compare only, it writes and deletes
/// nothing and returns the received pages in <see cref="SnapshotPage.Received"/>. With approval it writes the changed
/// and added pages as approved, deletes the removed ones, every received file of the run's names and
/// <c>review.html</c>. The folder belongs to one run (one template and data): approved pages of names the run no longer
/// has, records that left the data, are removed pages too, and their received files are left-overs.
/// </summary>
internal static partial class SnapshotFolder
{
    public const string ReviewFileName = "review.html";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string ApprovedFileName(string name, int page) =>
        string.Create(CultureInfo.InvariantCulture, $"{name}.page-{page}.svg");

    public static string ReceivedFileName(string name, int page) =>
        string.Create(CultureInfo.InvariantCulture, $"{name}.page-{page}.received.svg");

    public static SnapshotResult Apply(
        ITemplateFileSystem fileSystem,
        string approvedDirectory,
        IReadOnlyList<SnapshotRecord> records,
        bool approve,
        CancellationToken cancellationToken,
        bool compareOnly = false)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(records);
        if (string.IsNullOrWhiteSpace(approvedDirectory))
        {
            throw new ArgumentException("The approved folder (--approved) is empty.", nameof(approvedDirectory));
        }

        if (approve && compareOnly)
        {
            throw new ArgumentException("A compare-only snapshot can't approve.", nameof(approve));
        }

        var directory = fileSystem.GetFullPath(approvedDirectory);
        if (fileSystem.FileExists(directory))
        {
            throw new ArgumentException($"The approved folder '{directory}' (--approved) is a file.", nameof(approvedDirectory));
        }

        string PathOf(string fileName) => Path.Combine(directory, fileName);

        var pages = new List<SnapshotPage>();
        var reviewPages = new List<ReviewPage>();
        var writes = new List<(string Path, byte[] Bytes)>();
        var deletions = new List<string>();
        for (var r = 0; r < records.Count; r++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = records[r];
            for (var i = 0; i < record.Pages.Count; i++)
            {
                var number = i + 1;
                var fileName = ApprovedFileName(record.Name, number);
                var received = Utf8.GetBytes(record.Pages[i]);
                var approvedPath = PathOf(fileName);
                byte[]? approved = fileSystem.FileExists(approvedPath) ? ReadAll(fileSystem, approvedPath) : null;
                var state = approved is null
                    ? SnapshotState.Added
                    : approved.AsSpan().SequenceEqual(received) ? SnapshotState.Unchanged : SnapshotState.Changed;
                pages.Add(new SnapshotPage(fileName, state, record.Index, number)
                {
                    Case = record.Report.Record,
                    Received = compareOnly && state != SnapshotState.Unchanged ? record.Pages[i] : null,
                });
                reviewPages.Add(new ReviewPage(fileName, state, approved, received, Events(record.Report, number)));

                if (state != SnapshotState.Unchanged)
                {
                    writes.Add((approve ? approvedPath : PathOf(ReceivedFileName(record.Name, number)), received));
                }
            }

            // Approved pages past the last page are removed; received files left from earlier runs go (approval
            // deletes them all, a comparison those it doesn't write again).
            var last = record.Pages.Count;
            for (var number = last + 1; fileSystem.FileExists(PathOf(ApprovedFileName(record.Name, number))) || fileSystem.FileExists(PathOf(ReceivedFileName(record.Name, number))); number++)
            {
                var approvedPath = PathOf(ApprovedFileName(record.Name, number));
                if (fileSystem.FileExists(approvedPath))
                {
                    var fileName = ApprovedFileName(record.Name, number);
                    pages.Add(new SnapshotPage(fileName, SnapshotState.Removed, record.Index, number) { Case = record.Report.Record });
                    reviewPages.Add(new ReviewPage(fileName, SnapshotState.Removed, ReadAll(fileSystem, approvedPath), null, []));
                    if (approve)
                    {
                        deletions.Add(approvedPath);
                    }
                }

                last = number;
            }

            for (var number = 1; number <= last; number++)
            {
                var receivedPath = PathOf(ReceivedFileName(record.Name, number));
                if (fileSystem.FileExists(receivedPath) && !writes.Any(write => write.Path == receivedPath))
                {
                    deletions.Add(receivedPath);
                }
            }
        }

        // Records that left the data: every page of a name the run doesn't have is removed, in name and page order.
        var names = records.Select(record => record.Name).ToHashSet(StringComparer.Ordinal);
        var leftovers = fileSystem.EnumerateFiles(directory)
            .Select(path => (Path: path, Match: SnapshotFileName().Match(Path.GetFileName(path))))
            .Where(file => file.Match.Success && !names.Contains(file.Match.Groups["name"].Value))
            .Select(file => (
                file.Path,
                Name: file.Match.Groups["name"].Value,
                Page: int.Parse(file.Match.Groups["page"].Value, CultureInfo.InvariantCulture),
                Received: file.Match.Groups["received"].Success))
            .OrderBy(file => file.Name, StringComparer.Ordinal)
            .ThenBy(file => file.Page)
            .ToArray();
        foreach (var file in leftovers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (file.Received)
            {
                deletions.Add(file.Path);
                continue;
            }

            var fileName = ApprovedFileName(file.Name, file.Page);
            pages.Add(new SnapshotPage(fileName, SnapshotState.Removed, Record: null, file.Page));
            reviewPages.Add(new ReviewPage(fileName, SnapshotState.Removed, ReadAll(fileSystem, file.Path), null, []));
            if (approve)
            {
                deletions.Add(file.Path);
            }
        }

        if (compareOnly)
        {
            return new SnapshotResult(pages, directory, Approved: false, ReviewPath: null);
        }

        var reviewPath = PathOf(ReviewFileName);
        var changed = pages.Any(page => page.State != SnapshotState.Unchanged);
        string? writtenReview = null;
        if (changed && !approve)
        {
            writes.Add((reviewPath, Utf8.GetBytes(SnapshotReviewPage.Write(reviewPages))));
            writtenReview = reviewPath;
        }
        else if (fileSystem.FileExists(reviewPath))
        {
            // A review page of an earlier run describes changes that are approved or gone.
            deletions.Add(reviewPath);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (writes.Count != 0 || deletions.Count != 0)
        {
            // Working files and approval replace files: that is what they are for (specs/output-safety).
            using var staging = new StagedOutputFiles(fileSystem, force: true);
            foreach (var (path, bytes) in writes)
            {
                using var stream = staging.Create(path);
                stream.Write(bytes);
            }

            foreach (var path in deletions)
            {
                staging.Delete(path);
            }

            staging.Commit();
        }

        return new SnapshotResult(pages, directory, approve, writtenReview);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(?<name>.+)\.page-(?<page>[1-9][0-9]{0,8})(?<received>\.received)?\.svg$")]
    private static partial System.Text.RegularExpressions.Regex SnapshotFileName();

    private static IReadOnlyList<LayoutEvent> Events(LayoutReport report, int page) =>
        report.Events.Where(layoutEvent => layoutEvent.Page == page).ToArray();

    private static byte[] ReadAll(ITemplateFileSystem fileSystem, string path)
    {
        using var stream = fileSystem.OpenRead(path);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
