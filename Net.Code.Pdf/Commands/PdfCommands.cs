using Cocona;
using Net.Code.Pdf.IO;
using Net.Code.Pdf.Parsing;
using Net.Code.Pdf.Services;
using Net.Code.Pdf.Validation;

namespace Net.Code.Pdf.Commands;

[HasSubCommands(typeof(TemplateCommands), "template", Description = "Template-based PDF generation commands.")]
public sealed class PdfCommands
{
    private readonly PdfMergeService _mergeService = new();
    private readonly PdfSplitService _splitService = new();

    [Command("merge", Description = "Merge multiple PDF files into a single output file.")]
    public int Merge(
        [Argument(Description = "Input PDF files in merge order.")] string[] inputs,
        [Option("output", Description = "Output PDF file path.")] string output,
        [Option("force", Description = "Overwrite output when it already exists.")] bool force = false)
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

            _mergeService.Merge(normalizedInputs, normalizedOutput);

            Console.WriteLine($"Merged {normalizedInputs.Length} files into '{normalizedOutput}'.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    [Command("split", Description = "Split a PDF file into separate files by page ranges.")]
    public int Split(
        [Argument(Description = "Input PDF file path.")] string input,
        [Option("ranges", Description = "Comma-separated ranges: 3-5, -5, 5-, or -.")] string ranges,
        [Option("output", Description = "Output base file path. Default: input file base name.")] string? output = null,
        [Option("suffixes", Description = "Comma-separated suffixes for outputs, one per range.")] string? suffixes = null,
        [Option("force", Description = "Overwrite output files when they already exist.")] bool force = false)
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

            var writtenFiles = _splitService.Split(normalizedInput, parsedRanges, outputPaths);

            Console.WriteLine($"Created {writtenFiles.Count} files:");
            foreach (var path in writtenFiles)
            {
                Console.WriteLine(path);
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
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

