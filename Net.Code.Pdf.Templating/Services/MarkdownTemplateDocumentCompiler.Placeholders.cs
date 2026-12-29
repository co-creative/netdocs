using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Rendering.Reporting;

namespace Net.Code.Pdf.Templating.Services;

/// <summary>
/// The texts and paths of the template in the form binding uses, each parsed once: a table binds the same few for every row.
/// Both caches only hold what is written in the template, so they don't grow with the data.
/// </summary>
internal sealed partial class MarkdownTemplateDocumentCompiler
{
    private readonly ConcurrentDictionary<string, TemplateText> _texts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, FieldPath> _paths = new(StringComparer.Ordinal);

    private TemplateText TextOf(string text) => _texts.TryGetValue(text, out var parsed) ? parsed : _texts.GetOrAdd(text, ParseText(text));

    private FieldPath PathOf(string path) => _paths.TryGetValue(path, out var parsed) ? parsed : _paths.GetOrAdd(path, FieldPath.Parse(path));

    private TemplateText ParseText(string text)
    {
        var parts = new List<TemplatePart>();
        var literal = new StringBuilder();
        var position = 0;
        foreach (Match match in PlaceholderPattern().Matches(text))
        {
            literal.Append(text, position, match.Index - position);
            position = match.Index + match.Length;
            if (match.Groups["backslash"].Success)
            {
                literal.Append('\\');
                continue;
            }

            if (match.Groups["escape"].Success)
            {
                literal.Append(match.Groups["escape"].ValueSpan[1..]);
                continue;
            }

            AddLiteral();
            var filter = match.Groups["filter"].Success ? GetFilter(match.Groups["filter"].Value) : null;
            parts.Add(new TemplatePart(string.Empty, PathOf(match.Groups["path"].Value), filter));
        }

        literal.Append(text, position, text.Length - position);
        AddLiteral();
        return new TemplateText([.. parts]);

        void AddLiteral()
        {
            if (literal.Length != 0)
            {
                parts.Add(new TemplatePart(literal.ToString(), null, null));
                literal.Clear();
            }
        }
    }

    /// <summary>Whether a property has this name, or the same one in other capitals.</summary>
    private static bool HasName(JsonProperty property, string name)
    {
        // Without a string for the name of every property that is passed over: nearly all names are plain ASCII.
        var raw = JsonMarshal.GetRawUtf8PropertyName(property);
        return Ascii.IsValid(raw) && !raw.Contains((byte)'\\') && Ascii.IsValid(name)
            ? Ascii.EqualsIgnoreCase(raw, name)
            : property.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A text of the template: fixed text and placeholders in order.</summary>
    private sealed record TemplateText(TemplatePart[] Parts)
    {
        /// <summary>The path of the first placeholder; null for fixed text.</summary>
        public FieldPath? FirstPath { get; } = Array.Find(Parts, part => part.Path is not null).Path;
    }

    /// <summary>Fixed text (without escapes), or a placeholder when it has a path.</summary>
    private readonly record struct TemplatePart(string Literal, FieldPath? Path, PlaceholderFilter? Filter);

    /// <summary>
    /// A path as written, whether it starts with <c>record.</c> (it then always addresses the record, also inside a table
    /// row), and its segments after that.
    /// </summary>
    private sealed record FieldPath(string Text, bool FromRecord, string[] Segments)
    {
        private const string RecordPrefix = "record.";

        public static FieldPath Parse(string path)
        {
            var fromRecord = path.StartsWith(RecordPrefix, StringComparison.OrdinalIgnoreCase);
            var segments = (fromRecord ? path[RecordPrefix.Length..] : path)
                .Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return new FieldPath(path, fromRecord, segments);
        }
    }

    /// <summary>The data path of a placeholder in the item and the record it is bound in.</summary>
    private sealed class BoundPath(FieldPath path, JsonElement root, ItemScope? item) : DeferredPath
    {
        protected override string Resolve() => DataPathOf(path, root, item);
    }

    /// <summary>The data path of an item of an array: <c>lines[2]</c>.</summary>
    private sealed class ItemPath(DeferredPath array, int index) : DeferredPath
    {
        protected override string Resolve() => string.Create(CultureInfo.InvariantCulture, $"{array.Text}[{index}]");
    }
}
