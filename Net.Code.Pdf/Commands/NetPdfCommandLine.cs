using System.CommandLine;
using System.CommandLine.Parsing;
using System.Runtime.InteropServices;
using System.Text;

namespace Net.Code.Pdf.Commands;

/// <summary>
/// The <c>netpdf</c> command line (System.CommandLine): <c>merge</c>, <c>split</c>, <c>template render</c>,
/// <c>template validate</c>, <c>template explain</c>, <c>template schema</c>, <c>template cases</c>, <c>template layout</c>,
/// <c>template check</c>, <c>template snapshot</c>, <c>template fix</c> and <c>mcp</c> (the MCP server for agents, on stdin
/// and stdout). Each action hands its parsed values to <see cref="PdfCommands"/> or
/// <see cref="TemplateCommands"/> and writes to the <see cref="InvocationConfiguration"/>'s output and error writers.
/// Exit codes: 0 on success, 1 on failure (including parse errors), with the message on stderr. <c>merge</c>,
/// <c>split</c> and <c>template render</c> take a cancellation token: cancelled (Ctrl+C or SIGTERM in
/// <see cref="RunProcessAsync"/>), they stop at the next page, input or record, remove their temporary files, write
/// "Cancelled." to stderr and return 1.
/// </summary>
internal static class NetPdfCommandLine
{
    /// <summary>Builds the root command.</summary>
    /// <param name="input">STDIN for <c>--data -</c>; null means <see cref="Console.In"/>.</param>
    public static RootCommand Create(TextReader? input = null)
    {
        var root = new RootCommand("Split, merge and render PDF files.")
        {
            CreateMergeCommand(),
            CreateSplitCommand(),
            CreateTemplateCommand(input),
            CreateMcpCommand(),
        };

        return root;
    }

    /// <summary>Parses <paramref name="args"/> and runs the matching command.</summary>
    public static int Run(string[] args, InvocationConfiguration? configuration = null, TextReader? input = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        return Create(input).Parse(args).Invoke(configuration);
    }

    /// <summary>
    /// Runs <paramref name="args"/> as the <c>netpdf</c> process. The first Ctrl+C (SIGINT) or SIGTERM cancels the
    /// command, and the process waits for it to clean up and return (System.CommandLine's own handler, which ends the
    /// process two seconds after Ctrl+C, is turned off). A second Ctrl+C ends the process at once.
    /// </summary>
    public static async Task<int> RunProcessAsync(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        UseUtf8WhenRedirected();

        using var cancellation = new CancellationTokenSource();
        var requests = 0;
        void OnTerminationRequest(PosixSignalContext context)
        {
            if (Interlocked.Increment(ref requests) == 1)
            {
                context.Cancel = true;
                cancellation.Cancel();
            }
        }

        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, OnTerminationRequest);
        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnTerminationRequest);

        return await RunAsync(
            args,
            new InvocationConfiguration { ProcessTerminationTimeout = null },
            input: null,
            cancellation.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads and writes UTF-8 where a stream is a file or a pipe: .NET would use the console's code page there, which
    /// on Windows loses every character it doesn't have. A stream that is the console itself stays as it is.
    /// </summary>
    private static void UseUtf8WhenRedirected()
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (Console.IsOutputRedirected)
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
        }

        if (Console.IsErrorRedirected)
        {
            Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
        }

        if (Console.IsInputRedirected)
        {
            Console.SetIn(new StreamReader(Console.OpenStandardInput(), utf8));
        }
    }

    /// <summary>
    /// Parses <paramref name="args"/> and runs the matching command; <paramref name="cancellationToken"/> cancels it.
    /// With the default <paramref name="configuration"/>, System.CommandLine also handles Ctrl+C (and ends the process
    /// two seconds later); <see cref="RunProcessAsync"/> waits instead.
    /// </summary>
    public static Task<int> RunAsync(
        string[] args,
        InvocationConfiguration? configuration = null,
        TextReader? input = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        return Create(input).Parse(args).InvokeAsync(configuration, cancellationToken);
    }

    private static Command CreateMergeCommand()
    {
        var inputs = new Argument<string[]>("inputs")
        {
            Description = "Input PDF files in merge order.",
            Arity = ArgumentArity.OneOrMore,
        };

        var output = new Option<string>("--output")
        {
            Description = "Output PDF file path.",
            Required = true,
        };
        var force = new Option<bool>("--force")
        {
            Description = "Overwrite output when it already exists.",
        };

        var command = new Command("merge", "Merge multiple PDF files into a single output file.")
        {
            inputs,
            output,
            force,
        };

        command.SetAction((parseResult, cancellationToken) =>
        {
            // A variadic argument would otherwise swallow an unknown option such as --outptu as an input file name.
            if (FindOptionLikeInput(parseResult, inputs) is { } unknown)
            {
                parseResult.InvocationConfiguration.Error.WriteLine($"Unrecognized command or argument '{unknown}'.");
                return Task.FromResult(1);
            }

            return RunInBackground(() => PdfCommandsFor(parseResult).Merge(
                parseResult.GetRequiredValue(inputs),
                parseResult.GetRequiredValue(output),
                parseResult.GetValue(force),
                cancellationToken));
        });

        return command;
    }

    private static Command CreateMcpCommand()
    {
        var root = new Option<string>("--root")
        {
            Description = "The folder the server may read (and with --allow-write write); paths outside it are refused. Default: the current directory.",
        };
        var allowWrite = new Option<bool>("--allow-write")
        {
            Description = "Let the render tool write PDFs (never overwriting without its force argument). Without it the server writes nothing.",
        };

        var command = new Command("mcp", "Run a Model Context Protocol server over stdin/stdout for agents (Claude Code, VS Code, ...): validate, fix, check, lay out, snapshot and render templates. Logs go to stderr.")
        {
            root,
            allowWrite,
        };

        command.SetAction((parseResult, cancellationToken) => new McpCommand(parseResult.InvocationConfiguration.Error).RunAsync(
            parseResult.GetValue(root),
            parseResult.GetValue(allowWrite),
            cancellationToken));

        return command;
    }

    private static Command CreateSplitCommand()
    {
        var input = new Argument<string>("input")
        {
            Description = "Input PDF file path.",
        };
        var ranges = new Option<string>("--ranges")
        {
            Description = "Comma-separated ranges: 3-5, -5, 5-, or -.",
            Required = true,
        };
        var output = new Option<string?>("--output")
        {
            Description = "Output base file path. Default: input file base name.",
        };
        var suffixes = new Option<string?>("--suffixes")
        {
            Description = "Comma-separated suffixes for outputs, one per range.",
        };
        var force = new Option<bool>("--force")
        {
            Description = "Overwrite output files when they already exist.",
        };

        var command = new Command("split", "Split a PDF file into separate files by page ranges.")
        {
            input,
            ranges,
            output,
            suffixes,
            force,
        };

        command.SetAction((parseResult, cancellationToken) => RunInBackground(() => PdfCommandsFor(parseResult).Split(
            parseResult.GetRequiredValue(input),
            parseResult.GetRequiredValue(ranges),
            parseResult.GetValue(output),
            parseResult.GetValue(suffixes),
            parseResult.GetValue(force),
            cancellationToken)));

        return command;
    }

    private static Command CreateTemplateCommand(TextReader? stdin)
    {
        return new Command("template", "Template-based PDF generation commands.")
        {
            CreateRenderCommand(stdin),
            CreateValidateCommand(stdin),
            CreateExplainCommand(stdin),
            CreateSchemaCommand(stdin),
            CreateCasesCommand(stdin),
            CreateLayoutCommand(stdin),
            CreateCheckCommand(stdin),
            CreateSnapshotCommand(stdin),
            CreateFixCommand(stdin),
        };
    }

    private static Command CreateRenderCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };
        var data = new Option<string?>("--data")
        {
            Description = "Data JSON array file path or '-' for STDIN; without it, one empty record (as [{}]), for a template without data such as a book.",
        };
        var output = new Option<string>("--output")
        {
            Description = "Output PDF file path (single record, or --merged) or output directory (multiple records).",
            Required = true,
        };
        var name = new Option<string?>("--name")
        {
            Description = "Output file name pattern for multiple records, e.g. '{invoiceNo}.pdf'.",
        };
        var force = new Option<bool>("--force")
        {
            Description = "Overwrite output files when they already exist.",
        };
        var conformance = new Option<string?>("--conformance")
        {
            Description = "PDF/A conformance level of every output file: pdfa-2b, pdfa-3b or none (overrides the template's conformance).",
        };
        var tagged = new Option<bool>("--tagged")
        {
            Description = "Tag every output file: a structure tree from the template (headings, lists, tables, figures, links), header and footer as artifacts (as the template's tagged: true).",
        };
        var accessibility = new Option<string?>("--accessibility")
        {
            Description = "Accessibility standard of every output file: pdfua-1 or none (overrides the template's accessibility; pdfua-1 tags the PDF).",
        };
        var assets = CreateAssetsOption();
        var report = new Option<string?>("--report")
        {
            Description = "Also write each PDF's layout report (JSON): a file path for one record, a directory for several ('<name>.layout.json').",
        };

        var check = new Option<bool>("--check")
        {
            Description = "Run the template's checks on every record first; render nothing when one fails.",
        };

        var merged = new Option<bool>("--merged")
        {
            Description = "Render all records into one PDF for printing; --output is then the file.",
        };
        var doubleSided = new Option<bool>("--double-sided")
        {
            Description = "With --merged: add an empty page after a document with an odd number of pages, so every document starts on the front of a sheet.",
        };

        var command = new Command("render", "Render one or more PDFs from a template and JSON array data payload.")
        {
            template,
            data,
            output,
            name,
            force,
            conformance,
            tagged,
            accessibility,
            assets,
            report,
            check,
            merged,
            doubleSided,
        };

        command.SetAction((parseResult, cancellationToken) => RunInBackground(() => TemplateCommandsFor(parseResult, stdin).Render(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(data),
            parseResult.GetRequiredValue(output),
            parseResult.GetValue(name),
            parseResult.GetValue(force),
            parseResult.GetValue(conformance),
            parseResult.GetValue(assets),
            cancellationToken,
            parseResult.GetValue(report),
            parseResult.GetValue(check),
            parseResult.GetValue(tagged) ? true : null,
            parseResult.GetValue(accessibility),
            parseResult.GetValue(merged),
            parseResult.GetValue(doubleSided))));

        return command;
    }

    private static Command CreateLayoutCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };
        var data = new Option<string?>("--data")
        {
            Description = "Data JSON array file path or '-' for STDIN; without it, one empty record (as [{}]), for a template without data such as a book.",
        };
        var record = new Option<int>("--record")
        {
            Description = "The record to lay out, counted from 1 (default: the first).",
            DefaultValueFactory = _ => 1,
        };
        var conformance = new Option<string?>("--conformance")
        {
            Description = "PDF/A conformance level to lay out for: pdfa-2b, pdfa-3b or none (overrides the template's conformance).",
        };
        var assets = CreateAssetsOption();

        var command = new Command("layout", "Print the layout report (JSON) of one record to stdout, without writing a PDF.")
        {
            template,
            data,
            record,
            conformance,
            assets,
        };

        command.SetAction((parseResult, cancellationToken) => RunInBackground(() => TemplateCommandsFor(parseResult, stdin).Layout(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(data),
            parseResult.GetValue(record),
            parseResult.GetValue(conformance),
            parseResult.GetValue(assets),
            cancellationToken)));

        return command;
    }

    private static Command CreateCheckCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };
        var data = new Option<string?>("--data")
        {
            Description = "Data JSON array file path or '-' for STDIN; without it, one empty record (as [{}]); with --cases its first record is the base of the cases.",
        };
        var cases = CreateCasesOption("Check the template's edge cases (generated from its data shape) instead of the data's records.");
        var format = new Option<string>("--format")
        {
            Description = "Output format: text (one line per failed check and a summary) or json.",
            DefaultValueFactory = _ => "text",
        };
        format.AcceptOnlyFromAmong("text", "json");
        var conformance = new Option<string?>("--conformance")
        {
            Description = "PDF/A conformance level to lay out for: pdfa-2b, pdfa-3b or none (overrides the template's conformance).",
        };
        var assets = CreateAssetsOption();

        var command = new Command("check", "Run the template's checks on every record, without writing a PDF; exit code 1 when one fails.")
        {
            template,
            data,
            cases,
            format,
            conformance,
            assets,
        };

        command.SetAction((parseResult, cancellationToken) => RunInBackground(() => TemplateCommandsFor(parseResult, stdin).Check(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(data),
            parseResult.GetValue(format),
            parseResult.GetValue(conformance),
            parseResult.GetValue(assets),
            cancellationToken,
            parseResult.GetValue(cases))));

        return command;
    }

    private static Command CreateSnapshotCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };
        var data = new Option<string?>("--data")
        {
            Description = "Data JSON array file path or '-' for STDIN; without it, one empty record (as [{}]); with --cases its first record is the base of the cases.",
        };
        var cases = CreateCasesOption("Snapshot the template's edge cases (generated from its data shape) instead of the data's records; each case's pages are named '<template>.<case>'.");
        var approved = new Option<string>("--approved")
        {
            Description = "Folder of the approved pages ('<name>.page-<n>.svg'); the received pages and review.html are written there too.",
            Required = true,
        };
        var name = new Option<string?>("--name")
        {
            Description = "Name pattern of each record's pages, as for render, e.g. '{invoiceNo}' (default: the template's file name, numbered when there are several records).",
        };
        var approve = new Option<bool>("--approve")
        {
            Description = "Replace the approved pages with the received ones, delete removed pages, the received pages and review.html.",
        };
        var conformance = new Option<string?>("--conformance")
        {
            Description = "PDF/A conformance level to render for: pdfa-2b, pdfa-3b or none (overrides the template's conformance).",
        };
        var assets = CreateAssetsOption();

        var command = new Command("snapshot", "Render every record's pages as SVG and compare them with the approved pages; exit code 1 when a page changed, was added or removed.")
        {
            template,
            data,
            cases,
            approved,
            name,
            approve,
            conformance,
            assets,
        };


        command.SetAction((parseResult, cancellationToken) => RunInBackground(() => TemplateCommandsFor(parseResult, stdin).Snapshot(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(data),
            parseResult.GetRequiredValue(approved),
            parseResult.GetValue(name),
            parseResult.GetValue(approve),
            parseResult.GetValue(conformance),
            parseResult.GetValue(assets),
            cancellationToken,
            parseResult.GetValue(cases))));

        return command;
    }

    private static Command CreateCasesCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };
        var sample = new Option<string?>("--sample")
        {
            Description = "Data JSON array file path or '-' for STDIN; its first record is the base of every case. Default: the minimal record of the data shape.",
        };
        var output = new Option<string>("--output")
        {
            Description = "Output JSON file path: the cases as a JSON array, the input of render, check and snapshot.",
            Required = true,
        };
        var many = new Option<int>("--many")
        {
            Description = "Number of items of the 'many' cases (at least 2).",
            DefaultValueFactory = _ => Templating.EdgeCaseOptions.DefaultManyItems,
        };
        many.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() < 2)
            {
                result.AddError("--many must be at least 2.");
            }
        });
        var force = new Option<bool>("--force")
        {
            Description = "Overwrite the output file when it already exists.",
        };

        var command = new Command("cases", "Write edge-case records generated from a template's data shape (long, empty and non-ASCII strings, empty and many items, missing fields, extreme numbers and dates), one variation per record, named in '$case'.")
        {
            template,
            sample,
            output,
            many,
            force,
        };

        command.SetAction(parseResult => TemplateCommandsFor(parseResult, stdin).Cases(
            parseResult.GetRequiredValue(template),
            parseResult.GetRequiredValue(output),
            parseResult.GetValue(sample),
            parseResult.GetValue(many),
            parseResult.GetValue(force)));

        return command;
    }

    private static Option<bool> CreateCasesOption(string description) => new("--cases") { Description = description };

    private static Option<string?> CreateAssetsOption()
    {
        return new Option<string?>("--assets")
        {
            Description = "Directory that image paths taken from the data must stay inside. Default: the template's directory.",
        };
    }

    private static Command CreateValidateCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };
        var data = new Option<string?>("--data")
        {
            Description = "Optional data JSON array file path or '-' for STDIN.",
        };
        var conformance = new Option<string?>("--conformance")
        {
            Description = "Also check that the template can be rendered as pdfa-2b or pdfa-3b.",
        };
        var assets = CreateAssetsOption();
        var warningsAsErrors = new Option<bool>("--warnings-as-errors")
        {
            Description = "Fail (exit code 1) when the template has warnings.",
        };
        var format = new Option<string>("--format")
        {
            Description = "Output format: text (messages) or json (every error and warning with its range and fixes, on stdout).",
            DefaultValueFactory = _ => "text",
        };
        format.AcceptOnlyFromAmong("text", "json");

        var accessibility = new Option<string?>("--accessibility")
        {
            Description = "Accessibility standard to validate for: pdfua-1 or none (overrides the template's accessibility).",
        };

        var command = new Command("validate", "Validate a template, optionally against sample JSON array data.")
        {
            template,
            data,
            conformance,
            accessibility,
            assets,
            warningsAsErrors,
            format,
        };

        command.SetAction(parseResult => TemplateCommandsFor(parseResult, stdin).Validate(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(data),
            parseResult.GetValue(conformance),
            parseResult.GetValue(assets),
            parseResult.GetValue(warningsAsErrors),
            parseResult.GetValue(format),
            parseResult.GetValue(accessibility)));

        return command;
    }

    private static Command CreateFixCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path; fixed in place.",
            Required = true,
        };
        var includeUnsafe = new Option<bool>("--unsafe")
        {
            Description = "Also apply the first fix of each diagnostic that has only unsafe fixes (every warning fix is unsafe).",
        };
        var dryRun = new Option<bool>("--dry-run")
        {
            Description = "Print a unified diff of the fixes and write nothing.",
        };

        var command = new Command("fix", "Apply the template's safe fixes (did-you-mean with one candidate) in place, printing each change.")
        {
            template,
            includeUnsafe,
            dryRun,
        };

        command.SetAction(parseResult => TemplateCommandsFor(parseResult, stdin).Fix(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(includeUnsafe),
            parseResult.GetValue(dryRun)));

        return command;
    }

    private static Command CreateExplainCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };

        var effective = new Option<bool>("--effective")
        {
            Description = "First print the brand and every look key in effect (page, fonts, theme, defaults, culture) with its value and source: template, brand or default.",
        };

        var command = new Command("explain", "Show how a template's body was read, one line per block, and its warnings.")
        {
            template,
            effective,
        };

        command.SetAction(parseResult => TemplateCommandsFor(parseResult, stdin).Explain(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(effective)));

        return command;
    }

    private static Command CreateSchemaCommand(TextReader? stdin)
    {
        var template = new Option<string>("--template")
        {
            Description = "Template file path.",
            Required = true,
        };
        var output = new Option<string?>("--output")
        {
            Description = "Output JSON Schema file path. Default: standard output.",
        };
        var force = new Option<bool>("--force")
        {
            Description = "Overwrite the output file when it already exists.",
        };
        var record = new Option<bool>("--record")
        {
            Description = "Write the schema of one record instead of the data file (a JSON array of records).",
        };

        var command = new Command("schema", "Write the JSON Schema of a template's data: declared in its data section, or inferred.")
        {
            template,
            output,
            force,
            record,
        };

        command.SetAction(parseResult => TemplateCommandsFor(parseResult, stdin).Schema(
            parseResult.GetRequiredValue(template),
            parseResult.GetValue(output),
            parseResult.GetValue(force),
            parseResult.GetValue(record)));

        return command;
    }

    /// <summary>
    /// The first value of <paramref name="argument"/> that looks like an option (starts with <c>-</c>) and comes before
    /// <c>--</c>; values after <c>--</c> are file names, whatever they start with. Validators can't see where a value
    /// stands relative to <c>--</c>, so this runs on the parse result's tokens (the argument's tokens are the same
    /// instances).
    /// </summary>
    private static string? FindOptionLikeInput(ParseResult parseResult, Argument argument)
    {
        var tokens = parseResult.Tokens.ToList();
        var doubleDash = tokens.FindIndex(token => token.Type == TokenType.DoubleDash);
        var values = parseResult.GetResult(argument)?.Tokens ?? [];

        foreach (var value in values)
        {
            if (value.Value.Length < 2 || value.Value[0] != '-')
            {
                continue;
            }

            var position = tokens.FindIndex(token => ReferenceEquals(token, value));
            if (doubleDash < 0 || position < doubleDash)
            {
                return value.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Runs a synchronous command off the invoking thread, so a termination handler can signal the token while the
    /// command runs. The command itself observes the token and returns 1 when cancelled.
    /// </summary>
    private static Task<int> RunInBackground(Func<int> command) => Task.Run(command, CancellationToken.None);

    private static PdfCommands PdfCommandsFor(ParseResult parseResult)
    {
        var configuration = parseResult.InvocationConfiguration;
        return new PdfCommands(configuration.Output, configuration.Error);
    }

    private static TemplateCommands TemplateCommandsFor(ParseResult parseResult, TextReader? stdin)
    {
        var configuration = parseResult.InvocationConfiguration;
        return new TemplateCommands(stdin, configuration.Output, configuration.Error);
    }
}
