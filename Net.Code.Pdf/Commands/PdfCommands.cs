using Net.Code.Pdf.IO;
using Net.Code.Pdf.Parsing;
using Net.Code.Pdf.Services;
using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.Commands;

/// <summary>
/// The <c>merge</c> and <c>split</c> commands. <see cref="NetPdfCommandLine"/> maps the command line onto these
/// methods; they write their messages to the given writers (the console by default).
/// </summary>
internal sealed class PdfCommands
{
    private readonly PdfMergeService _mergeService = new();
    private readonly PdfSplitService _splitService = new();
    private readonly TextWriter? _output;
    private readonly TextWriter? _error;

    /// <summary>Writes messages to <see cref="Console.Out"/> and <see cref="Console.Error"/>.</summary>
    public PdfCommands()
        : this(output: null, error: null)
    {
    }

    /// <summary>Writes messages to <paramref name="output"/> and <paramref name="error"/> (null: the console).</summary>
    public PdfCommands(TextWriter? output, TextWriter? error)
    {
        _output = output;
        _error = error;
    }

    // Resolved on every write, so a redirected console is honoured.
    private TextWriter Output => _output ?? Console.Out;

    private TextWriter Error => _error ?? Console.Error;

    public int Merge(string[] inputs, string output, bool force = false, CancellationToken cancellationToken = default)
    {
        try
        {
            if (inputs.Length < 2)
            {
                throw new ArgumentException("Merge requires at least two input files.", nameof(inputs));
            }

            var normalizedInputs = inputs
                .Select(Path.GetFullPath)
                .ToArray();

            var normalizedOutput = NormalizePdfOutputPath(output);

            PathValidator.EnsureInputFilesExist(normalizedInputs);
            PathValidator.EnsureOutputPathsWritable([normalizedOutput], force, normalizedInputs);

            _mergeService.Merge(normalizedInputs, normalizedOutput, force, cancellationToken);

            Output.WriteLine($"Merged {normalizedInputs.Length} files into '{normalizedOutput}'.");
            return 0;
        }
        catch (OperationCanceledException)
        {
            Error.WriteLine("Cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    public int Split(
        string input,
        string ranges,
        string? output = null,
        string? suffixes = null,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var normalizedInput = Path.GetFullPath(input);
            PathValidator.EnsureInputFilesExist([normalizedInput]);

            var parsedRanges = PageRangeParser.Parse(ranges);
            var parsedSuffixes = ParseSuffixes(suffixes);
            var normalizedOutputBase = string.IsNullOrWhiteSpace(output)
                ? null
                : NormalizePdfOutputPath(output);

            var outputPaths = OutputNameBuilder.BuildSplitOutputPaths(
                normalizedInput,
                normalizedOutputBase,
                parsedSuffixes,
                parsedRanges.Count);

            PathValidator.EnsureOutputPathsWritable(outputPaths, force, [normalizedInput]);

            var writtenFiles = _splitService.Split(normalizedInput, parsedRanges, outputPaths, force, cancellationToken);

            Output.WriteLine($"Created {writtenFiles.Count} files:");
            foreach (var path in writtenFiles)
            {
                Output.WriteLine(path);
            }

            return 0;
        }
        catch (OperationCanceledException)
        {
            Error.WriteLine("Cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static IReadOnlyList<string>? ParseSuffixes(string? suffixes)
    {
        if (string.IsNullOrWhiteSpace(suffixes))
        {
            return null;
        }

        var tokens = suffixes.Split(',');
        var parsed = new List<string>(tokens.Length);

        foreach (var token in tokens)
        {
            var suffix = token.Trim();
            if (suffix.Length == 0)
            {
                throw new ArgumentException("Suffix list contains an empty value.", nameof(suffixes));
            }

            parsed.Add(suffix);
        }

        return parsed;
    }

    private static string NormalizePdfOutputPath(string outputPath)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Output path is required.", nameof(outputPath));
        }

        var fullPath = Path.GetFullPath(outputPath);
        var extension = Path.GetExtension(fullPath);

        if (string.IsNullOrWhiteSpace(extension))
        {
            return $"{fullPath}.pdf";
        }

        if (!extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Output path extension must be .pdf.", nameof(outputPath));
        }

        return fullPath;
    }
}

