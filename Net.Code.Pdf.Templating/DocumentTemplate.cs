using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Net.Code.Pdf.Templating.Checks;
using Net.Code.Pdf.Templating.Diagnostics;
using Net.Code.Pdf.Templating.Models;
using Net.Code.Pdf.Templating.Rendering;
using Net.Code.Pdf.Templating.Rendering.Archiving;
using Net.Code.Pdf.Templating.Rendering.Fonts;
using Net.Code.Pdf.Templating.Rendering.Hyphenation;
using Net.Code.Pdf.Templating.Rendering.Images;
using Net.Code.Pdf.Templating.Rendering.Reporting;
using Net.Code.Pdf.Templating.Services;
using Net.Code.Pdf.Templating.Validation;

namespace Net.Code.Pdf.Templating;

/// <summary>
/// A parsed and validated Markdown document template. Parse it once (<see cref="Parse"/>, <see cref="Load"/>,
/// <see cref="FromResource"/>), then render any number of records to PDF. A parsed template is immutable and safe to
/// render from several threads at once.
/// </summary>
/// <example>
/// <code>
/// var template = DocumentTemplate.Load("templates/quote.md");
/// byte[] pdf = template.Render(new { Number = "Q-1", Total = 1234.5m });
/// await template.RenderAsync(record, stream, new RenderSettings { Culture = new CultureInfo("nl-BE") }, ct);
/// </code>
/// </example>
public sealed partial class DocumentTemplate
{
    private const string DefaultName = "template";

    private static readonly JsonSerializerOptions RecordSerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly MarkdownTemplateDocumentCompiler _compiler;
    private readonly AssetLoader _assets;

    private DocumentTemplate(MarkdownTemplateDocumentCompiler compiler, string name, AssetLoader assets)
    {
        _compiler = compiler;
        _assets = assets;
        Name = name;
        DataSchema = DataSchemaWriter.Write(compiler.DataShape, array: false);
        Warnings = WarningsFor(Accessibility);
    }

    /// <summary>The name used in error messages.</summary>
    public string Name { get; }

    /// <summary>The template's <c>culture</c> front matter, or the invariant culture when it has none.</summary>
    public CultureInfo Culture => _compiler.Definition.Culture ?? CultureInfo.InvariantCulture;

    /// <summary>The template's <c>conformance</c> front matter, or <see cref="PdfConformance.None"/> when it has none.</summary>
    public PdfConformance Conformance => _compiler.Definition.Conformance ?? PdfConformance.None;

    /// <summary>
    /// Whether the template's PDFs are tagged: its <c>tagged</c> front matter, or an <c>accessibility</c> standard.
    /// </summary>
    public bool Tagged => _compiler.Definition.Tagged == true || Accessibility != PdfAccessibility.None;

    /// <summary>The template's <c>accessibility</c> front matter, or <see cref="PdfAccessibility.None"/> when it has none.</summary>
    public PdfAccessibility Accessibility => _compiler.Definition.Accessibility ?? PdfAccessibility.None;

    /// <summary>Where the template's images and fonts come from.</summary>
    public IAssetProvider Assets => _assets.Provider;

    /// <summary>
    /// Text in the template that parses but probably doesn't mean what it looks like (a <c>---</c> line under text
    /// makes a heading, <c>2026.</c> at the start of a line starts a list, ...), by line. Warnings never fail parsing
    /// or rendering; an empty list means none. Under PDF/UA (<c>accessibility: pdfua-1</c>) every image without
    /// alternative text is a <c>DECORATIVE_IMAGE</c> warning.
    /// </summary>
    public IReadOnlyList<TemplateWarning> Warnings { get; }

    /// <summary>The warnings with <paramref name="accessibility"/> in effect (a render setting may turn PDF/UA on).</summary>
    internal IReadOnlyList<TemplateWarning> WarningsFor(PdfAccessibility accessibility)
    {
        var definition = _compiler.Definition;
        return accessibility == PdfAccessibility.None || definition.DecorativeImages.Count == 0
            ? definition.Warnings
            : Array.AsReadOnly(definition.Warnings.Concat(definition.DecorativeImages).OrderBy(warning => warning.Line).ToArray());
    }

    /// <summary>
    /// The JSON Schema (draft 2020-12) of one record, as JSON text: from the template's <c>data:</c> section, or, without
    /// one, inferred from the fields the template uses (then it only describes the template and isn't enforced).
    /// Properties are in template order; optional fields are left out of <c>required</c> and accept <c>null</c>.
    /// </summary>
    public string DataSchema { get; }

    /// <summary>The record's data shape: declared in the <c>data:</c> section, or inferred.</summary>
    internal DataShape DataShape => _compiler.DataShape;

    /// <summary>The JSON Schema of a JSON array of records, the CLI's data file (<c>template schema</c>).</summary>
    internal string DataFileSchema() => DataSchemaWriter.Write(_compiler.DataShape, array: true);

    /// <summary>How the body was read, one entry per block (<c>template explain</c>).</summary>
    internal IReadOnlyList<TemplateOutlineEntry> Outline => _compiler.Definition.Outline;

    /// <summary>The brand file the template uses (<c>brand:</c>), or <see langword="null"/>.</summary>
    internal TemplateBrand? Brand => _compiler.Definition.Brand;

    /// <summary>Every look key in effect, with its value and source (<c>template explain --effective</c>).</summary>
    internal IReadOnlyList<LookValue> EffectiveLook => Services.EffectiveLook.Of(_compiler.Definition);

    /// <summary>
    /// Parses and validates a template from its Markdown text. Without <see cref="TemplateOptions.Assets"/> the
    /// template has no assets (only <c>data:</c> URI images work).
    /// </summary>
    /// <exception cref="DocumentTemplateException">The template is invalid; the message names the line.</exception>
    public static DocumentTemplate Parse(string markdown, TemplateOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        return Create(markdown, options?.Name ?? DefaultName, options?.Assets ?? InMemoryAssetProvider.Empty);
    }

    /// <summary>
    /// Reads, parses and validates a template file. Assets default to the template's directory (paths can't leave it).
    /// </summary>
    /// <exception cref="DocumentTemplateException">The template is invalid; the message names the line.</exception>
    public static DocumentTemplate Load(string path, TemplateOptions? options = null)
    {
        var fullPath = GetTemplatePath(path);
        return CreateFromFile(fullPath, File.ReadAllText(fullPath), options);
    }

    /// <inheritdoc cref="Load"/>
    public static async Task<DocumentTemplate> LoadAsync(
        string path,
        TemplateOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var fullPath = GetTemplatePath(path);
        var markdown = await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(false);
        return CreateFromFile(fullPath, markdown, options);
    }

    /// <summary>
    /// Reads, parses and validates a template embedded in <paramref name="assembly"/>. <paramref name="resourceName"/>
    /// is the full manifest resource name or its end (<c>Quote.md</c>, <c>Templates.Quote.md</c>). Assets default to
    /// the resources next to the template: <c>fonts/Lato.ttf</c> next to <c>MyApp.Templates.Quote.md</c> is
    /// <c>MyApp.Templates.fonts.Lato.ttf</c>.
    /// </summary>
    /// <exception cref="DocumentTemplateException">The template is invalid; the message names the line.</exception>
    public static DocumentTemplate FromResource(Assembly assembly, string resourceName, TemplateOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);

        var fullName = ResolveResourceName(assembly, resourceName);
        using var stream = assembly.GetManifestResourceStream(fullName)
            ?? throw new FileNotFoundException($"Embedded resource '{fullName}' can't be read.", fullName);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var markdown = reader.ReadToEnd();

        // The template's "folder": everything before its file name (the last two segments, name and extension).
        var segments = fullName.Split('.');
        var prefix = segments.Length > 2 ? string.Join('.', segments[..^2]) : string.Empty;

        return Create(
            markdown,
            options?.Name ?? resourceName,
            options?.Assets ?? new EmbeddedResourceAssetProvider(assembly, prefix));
    }

    /// <summary>Renders one record to PDF bytes.</summary>
    /// <param name="record">A <see cref="JsonElement"/> object, or any object (serialised with camelCase names).</param>
    /// <param name="settings">
    /// Culture, creation date, record identifier, conformance level, attachments and XMP metadata;
    /// <see langword="null"/> uses the defaults.
    /// </param>
    /// <exception cref="DocumentTemplateException">
    /// The record doesn't bind, the document is invalid, an asset is missing, or the document can't be written with
    /// the requested conformance level, attachments or XMP metadata.
    /// </exception>
    public byte[] Render(object record, RenderSettings? settings = null)
    {
        return RenderCore(record, settings ?? RenderSettings.Default, CancellationToken.None);
    }

    /// <summary>
    /// Renders one record and writes the PDF to <paramref name="output"/>, which is left open. Nothing is written
    /// when rendering fails or is cancelled.
    /// </summary>
    /// <param name="record">A <see cref="JsonElement"/> object, or any object (serialised with camelCase names).</param>
    /// <param name="settings">
    /// Culture, creation date, record identifier, conformance level, attachments and XMP metadata;
    /// <see langword="null"/> uses the defaults.
    /// </param>
    /// <param name="output">The stream the PDF is written to; the caller owns and disposes it.</param>
    /// <param name="cancellationToken">Cancels the render; the call then throws <see cref="OperationCanceledException"/>.</param>
    public async Task RenderAsync(
        object record,
        Stream output,
        RenderSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();

        var bytes = RenderCore(record, settings ?? RenderSettings.Default, cancellationToken);
        await output.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Renders one record to PDF bytes and, when <see cref="RenderSettings.IncludeLayoutReport"/> is set, returns its
    /// layout report next to them. The PDF is the same as <see cref="Render"/> gives.
    /// </summary>
    /// <param name="record">A <see cref="JsonElement"/> object, or any object (serialised with camelCase names).</param>
    /// <param name="settings">The render settings; <see langword="null"/> uses the defaults (no report).</param>
    /// <exception cref="DocumentTemplateException">As <see cref="Render"/>.</exception>
    public RenderedDocument RenderDocument(object record, RenderSettings? settings = null)
    {
        return RenderDocumentCore(record, settings ?? RenderSettings.Default, CancellationToken.None);
    }

    /// <summary>
    /// Renders many records, such as the letters of a mail merge: one document per record, in order. An image that the template
    /// names (a logo) is read and decoded once for all of them, and released when the enumeration ends. Each PDF is the same as
    /// <see cref="Render"/> gives for its record.
    /// </summary>
    /// <remarks>
    /// A record is rendered when its document is asked for, so only one document is in memory at a time and stopping early
    /// renders no more. Enumerating the result again renders everything again, with the images as they are then. The
    /// result is for one thread; several threads can each call this method with a part of the records.
    /// </remarks>
    /// <typeparam name="T">The type of a record: <see cref="JsonElement"/>, or any type (serialised with camelCase names).</typeparam>
    /// <param name="records">The records, read one by one.</param>
    /// <param name="settings">
    /// The render settings of a record, such as its <see cref="RenderSettings.RecordId"/> and attachments; <see langword="null"/>
    /// uses the defaults for every record.
    /// </param>
    /// <param name="cancellationToken">Cancels the run; asking for a document then throws <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="DocumentTemplateException">
    /// Thrown while enumerating, for the first record that fails, as <see cref="Render"/> does. It names the record by its
    /// identifier, or by its number in the run. The run ends there.
    /// </exception>
    public IEnumerable<RenderedDocument> RenderAll<T>(
        IEnumerable<T> records,
        Func<T, RenderSettings>? settings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        return Run();

        IEnumerable<RenderedDocument> Run()
        {
            var images = StartRun();
            var index = 0;
            foreach (var record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var recordSettings = settings?.Invoke(record) ?? RenderSettings.Default;
                var reference = new RecordReference(index++, recordSettings.RecordId);

                yield return RenderDocumentCore(
                    ToRunRecordElement(record, reference),
                    recordSettings,
                    reference,
                    reference.ToString(),
                    new ImageStore(_assets, keepsDataImages: true, images),
                    cancellationToken);
            }
        }
    }

    /// <summary>
    /// Renders many records into one PDF for a printer: the documents one after the other, each on new pages, with its own page numbers
    /// and with the same visible pages as <see cref="Render"/> gives for its record. Every font and image is in the PDF once.
    /// </summary>
    /// <remarks>
    /// The PDF is for printing: it has no PDF/A or PDF/UA identification, tags, outline, links or attachments, also when the template asks for
    /// them. For PDFs to send or to keep, use <see cref="RenderAll"/>.
    /// </remarks>
    /// <typeparam name="T">The type of a record: <see cref="JsonElement"/>, or any type (serialised with camelCase names).</typeparam>
    /// <param name="records">The records, at least one, read one by one.</param>
    /// <param name="settings">
    /// The render settings of a record: its <see cref="RenderSettings.RecordId"/> and <see cref="RenderSettings.Culture"/>. A conformance level,
    /// an accessibility standard, tags, attachments, XMP metadata or a creation date is an error;
    /// <see cref="RenderSettings.IncludeLayoutReport"/> doesn't matter here. <see langword="null"/> uses the defaults for every record.
    /// </param>
    /// <param name="mergeSettings">The settings of the PDF, such as double-sided printing; <see langword="null"/> uses the defaults.</param>
    /// <param name="cancellationToken">Cancels the run; the call then throws <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="DocumentTemplateException">
    /// There are no records, or a record fails as in <see cref="Render"/>. The error names the record by its identifier, or by its number in
    /// the run.
    /// </exception>
    public byte[] RenderMerged<T>(
        IEnumerable<T> records,
        Func<T, RenderSettings>? settings = null,
        MergeSettings? mergeSettings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        return RenderMergedBound(Bound(), mergeSettings ?? MergeSettings.Default, cancellationToken);

        IEnumerable<(BoundDocument, RecordReference)> Bound()
        {
            var images = StartRun();
            var index = 0;
            foreach (var record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var recordSettings = settings?.Invoke(record) ?? RenderSettings.Default;
                var reference = new RecordReference(index++, recordSettings.RecordId);
                CheckForMerge(recordSettings, reference);

                // The template's fonts and looks are checked as for a plain PDF.
                ResolveArchiving(ForMerge(recordSettings), reference.ToString());
                yield return (
                    Bind(
                        ToRunRecordElement(record, reference),
                        reference,
                        recordSettings.Culture,
                        PdfConformance.None,
                        PdfAccessibility.None,
                        new ImageStore(_assets, keepsDataImages: true, images)),
                    reference);
            }
        }
    }

    /// <summary>
    /// Lays out one record without writing a PDF and returns its layout report: per page the blocks with their kind,
    /// box, template line, data paths and text, and the layout events. The layout is the one
    /// <see cref="Render"/> paints with the same settings.
    /// </summary>
    /// <param name="record">A <see cref="JsonElement"/> object, or any object (serialised with camelCase names).</param>
    /// <param name="settings">
    /// Culture, record identifier (the report's <c>record</c>) and conformance level; <see langword="null"/> uses the
    /// defaults. <see cref="RenderSettings.IncludeLayoutReport"/> doesn't matter here.
    /// </param>
    /// <param name="cancellationToken">Cancels the layout; the call then throws <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="DocumentTemplateException">The record doesn't bind, the document is invalid or an asset is missing.</exception>
    public Task<LayoutReport> LayoutAsync(
        object record,
        RenderSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<LayoutReport>(cancellationToken);
        }

        // Layout reads assets that are already loaded or in memory: it runs synchronously, its errors in the task.
        try
        {
            settings ??= RenderSettings.Default;
            var recordReference = new RecordReference(0, settings.RecordId);
            var archive = ResolveArchiving(settings, settings.RecordId is null ? null : recordReference.ToString());
            var bound = Bind(ToRecordElement(record, recordReference), recordReference, settings.Culture, archive.Conformance, archive.Accessibility);
            return Task.FromResult(LayoutBound(bound, settings, archive.Conformance, recordReference, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<LayoutReport>(cancellationToken);
        }
        catch (Exception ex)
        {
            return Task.FromException<LayoutReport>(ex);
        }
    }

    /// <summary>
    /// Lays out one record and returns its pages as SVG documents, one string per page in page order: a review format
    /// from the same layout as the PDF (<see cref="Render"/> with the same settings). Text runs are
    /// <c>&lt;text&gt;</c> elements at their positions; declared fonts are embedded as <c>@font-face</c> data of the
    /// characters each page uses; standard fonts are named by a generic family (<c>sans-serif</c>, <c>serif</c>,
    /// <c>monospace</c>), so their glyphs differ from a PDF viewer's while positions and widths stay exact; images are
    /// embedded. A page references no external file, and the same record gives the same strings on every platform.
    /// </summary>
    /// <param name="record">A <see cref="JsonElement"/> object, or any object (serialised with camelCase names).</param>
    /// <param name="settings">
    /// Culture, record identifier and conformance level, as for <see cref="LayoutAsync"/>; <see langword="null"/> uses
    /// the defaults.
    /// </param>
    /// <param name="cancellationToken">Cancels the render; the call then throws <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="DocumentTemplateException">The record doesn't bind, the document is invalid or an asset is missing.</exception>
    public Task<IReadOnlyList<string>> RenderSvgPagesAsync(
        object record,
        RenderSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<IReadOnlyList<string>>(cancellationToken);
        }

        // Like layout, painting reads assets that are already loaded or in memory: it runs synchronously.
        try
        {
            settings ??= RenderSettings.Default;
            var recordReference = new RecordReference(0, settings.RecordId);
            var archive = ResolveArchiving(settings, settings.RecordId is null ? null : recordReference.ToString());
            var bound = Bind(ToRecordElement(record, recordReference), recordReference, settings.Culture, archive.Conformance, archive.Accessibility);
            return Task.FromResult(RenderSvgBound(bound, settings, archive.Conformance, recordReference, cancellationToken).Pages);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<IReadOnlyList<string>>(cancellationToken);
        }
        catch (Exception ex)
        {
            return Task.FromException<IReadOnlyList<string>>(ex);
        }
    }

    /// <summary>
    /// Runs the template's checks (its <c>checks:</c> front matter) on one record: lays it out without writing a PDF
    /// and evaluates every check on the layout. A template without checks gives a report without results.
    /// </summary>
    /// <param name="record">A <see cref="JsonElement"/> object, or any object (serialised with camelCase names).</param>
    /// <param name="settings">
    /// Culture, record identifier (the report's <c>record</c>) and conformance level, as for <see cref="LayoutAsync"/>;
    /// <see langword="null"/> uses the defaults.
    /// </param>
    /// <param name="cancellationToken">Cancels the layout; the call then throws <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="DocumentTemplateException">The record doesn't bind, the document is invalid or an asset is missing.</exception>
    public Task<CheckReport> CheckAsync(
        object record,
        RenderSettings? settings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<CheckReport>(cancellationToken);
        }

        try
        {
            settings ??= RenderSettings.Default;
            var recordReference = new RecordReference(0, settings.RecordId);
            var archive = ResolveArchiving(settings, settings.RecordId is null ? null : recordReference.ToString());
            var element = ToRecordElement(record, recordReference);
            var bound = Bind(element, recordReference, settings.Culture, archive.Conformance, archive.Accessibility);
            var report = LayoutBound(bound, settings, archive.Conformance, recordReference, cancellationToken);
            return Task.FromResult(CheckLaidOut(element, recordReference, report));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<CheckReport>(cancellationToken);
        }
        catch (Exception ex)
        {
            return Task.FromException<CheckReport>(ex);
        }
    }

    /// <summary>
    /// Generates edge-case records from the template's data shape (its <c>data:</c> declaration, or the shape inferred
    /// from the template): records that each vary one field of a base record, such as a very long or unbroken string,
    /// an empty string, a string with non-ASCII characters, an empty array, an array with one or many items, a missing
    /// or <c>null</c> optional field, 0, a negative, large or many-decimal number, or a date at the start or end of a
    /// year or on 29 February. Each record names its case in a <c>$case</c> field (<c>long customer.name</c>,
    /// <c>many items</c>, <c>negative items[].amount</c>). Run the records through <see cref="CheckAsync"/> or render
    /// them to find what breaks the layout.
    /// </summary>
    /// <param name="sample">
    /// The base record (a <see cref="JsonElement"/> object, or any object serialised with camelCase names); its own
    /// <c>$case</c> is dropped. <see langword="null"/> uses the minimal record: the shortest valid value of every
    /// required field and one item in every array.
    /// </param>
    /// <param name="options">The number of items of the <c>many</c> cases; <see langword="null"/> uses the defaults.</param>
    /// <returns>
    /// The records as a JSON array (the input format of <c>template render</c>, <c>check</c> and <c>snapshot</c>),
    /// indented with <c>\n</c> line ends: the same template and sample give the same text on every platform.
    /// </returns>
    /// <exception cref="ArgumentException">The sample isn't a JSON object, or <see cref="EdgeCaseOptions.ManyItems"/> is below 2.</exception>
    public string GenerateEdgeCases(object? sample = null, EdgeCaseOptions? options = null) =>
        EdgeCaseGenerator.Generate(
            _compiler.DataShape,
            _compiler.Uses,
            sample is null ? null : ToJsonElement(sample),
            options ?? EdgeCaseOptions.Default);

    /// <summary>Whether the template declares checks (a <c>checks:</c> front matter section).</summary>
    public bool HasChecks => _compiler.Definition.Checks.Count != 0;

    /// <summary>Evaluates the checks on a record's layout report.</summary>
    internal CheckReport CheckLaidOut(JsonElement record, RecordReference recordReference, LayoutReport report) =>
        CheckEvaluator.Evaluate(_compiler, record, recordReference, report);

    /// <summary>
    /// Binds and validates sample records without writing PDFs: missing fields, wrong value types, invalid blocks and
    /// missing assets. With <paramref name="settings"/>, also checks that the document can be written with their
    /// conformance level, attachments and XMP metadata, and binds with their culture. Template errors were already
    /// reported by parsing.
    /// </summary>
    public ValidationResult Validate(IEnumerable<object>? sampleRecords = null, RenderSettings? settings = null)
    {
        var errors = new List<string>();
        var conformance = settings?.Conformance ?? Conformance;
        var accessibility = settings?.Accessibility ?? Accessibility;
        if (settings is not null)
        {
            try
            {
                var archive = ResolveArchiving(settings, recordLabel: null);
                conformance = archive.Conformance;
                accessibility = archive.Accessibility;
            }
            catch (DocumentTemplateException ex)
            {
                errors.AddRange(ex.Errors);
            }
        }

        if (sampleRecords is null)
        {
            return Validated(errors);
        }

        var index = 0;
        foreach (var record in sampleRecords)
        {
            var recordReference = new RecordReference(index, null);
            if (record is null)
            {
                errors.Add($"Record {recordReference} for '{Name}' is null; a record must be a JSON object.");
                index++;
                continue;
            }

            try
            {
                Bind(ToRecordElement(record, recordReference), recordReference, settings?.Culture, conformance, accessibility);
            }
            catch (DocumentTemplateException ex)
            {
                errors.AddRange(ex.Errors);
            }

            index++;
        }

        return Validated(errors);
    }

    private static ValidationResult Validated(List<string> errors)
    {
        var distinct = errors.Distinct(StringComparer.Ordinal).ToArray();
        return new ValidationResult(distinct, TemplateErrorDiagnostics.FromErrors(null, distinct, TemplateDiagnostic.ErrorCode, keepLocation: true));
    }

    /// <summary>
    /// Parses and validates a template: syntax, directives, filters, culture, theme, page, font declarations and font
    /// files (read once here and kept for every render). These template-level errors carry no record.
    /// </summary>
    internal static DocumentTemplate Create(string markdown, string name, IAssetProvider assets)
    {
        ArgumentNullException.ThrowIfNull(assets);

        // The names looked up while parsing give the did-you-mean fixes of the errors.
        using var names = NameSuggestion.Recorder.Start();
        try
        {
            return CreateChecked(markdown, name, assets);
        }
        catch (DocumentTemplateException ex) when (ex.Diagnostics.Count == 0 && markdown is not null)
        {
            // An error in a brand value is marked on the template's brand line, without fixes: they would edit the
            // template, not the brand file.
            ex.Diagnostics = TemplateErrorDiagnostics.From(new SourceText(markdown), ex, names.Names)
                .Select(diagnostic => diagnostic.Message.Contains(BrandSourceMarker, StringComparison.Ordinal) ? diagnostic with { Fixes = [] } : diagnostic)
                .ToArray();
            throw;
        }
    }

    // The fonts and hyphenation the :::paragraph directives set themselves, as those of the styles are checked.
    private static IEnumerable<(string Message, int Line)> ValidateLooks(
        MarkdownTemplateDocumentCompiler compiler,
        PdfConformance conformance,
        PdfAccessibility accessibility,
        CultureInfo? culture)
    {
        var definition = compiler.Definition;
        foreach (var block in compiler.TemplateBlocks())
        {
            if (block.Block.Look is not { } look)
            {
                continue;
            }

            var key = $"{block.Label}.fontName";
            if (look.FontName is { } name && !FontRegistry.TryResolve(name, definition.Fonts, out _))
            {
                yield return (FontRegistry.UnknownFontMessage(name, key), block.Line);
            }

            if (ArchivingValidator.ValidateFont(conformance, accessibility, key, look.FontName, definition.Fonts) is { } embedding)
            {
                yield return (embedding, block.Line);
            }

            if (culture is not null &&
                HyphenationLanguages.Validate($"{block.Label}.hyphenate", look.Hyphenate, definition.Theme?.Hyphenate, culture) is { } language)
            {
                yield return (language, block.Line);
            }
        }
    }

    // How an error message names the brand file a value comes from: "(from brand file 'acme.yml' at line 2)".
    private const string BrandSourceMarker = "from brand file ";

    private static DocumentTemplate CreateChecked(string markdown, string name, IAssetProvider assets)
    {

        var compiler = new MarkdownTemplateDocumentCompiler(markdown, name, assets);
        var definition = compiler.Definition;
        var loader = new AssetLoader(assets);

        // Template-level checks run once here; Bind only checks what depends on the record. Font files are only
        // checked and read when the font declarations are valid; theme and page errors don't hold that back.
        var fontErrors = DocumentTemplateSpecValidator.ValidateFonts(definition.Theme, definition.Fonts, definition.Styles).ToList();
        var accessibility = definition.Accessibility ?? PdfAccessibility.None;
        if (fontErrors.Count == 0 && (definition.Conformance is not (null or PdfConformance.None) || accessibility != PdfAccessibility.None))
        {
            fontErrors.AddRange(ArchivingValidator.ValidateFonts(
                definition.Conformance ?? PdfConformance.None, definition.Theme, definition.Fonts, compiler.UsesCodeFont, accessibility, definition.Styles));
        }

        var errors = DocumentTemplateSpecValidator
            .ValidateTemplate(definition.Theme, definition.Page, definition.Fonts, definition.Styles)
            .Union(fontErrors, StringComparer.Ordinal)
            .Union(definition.Culture is { } culture ? HyphenationLanguages.Validate(definition.Theme?.Hyphenate, definition.Styles, culture) : [], StringComparer.Ordinal)
            .Union(AccessibilityValidator.ValidateTitle(accessibility, definition.DocumentTitleTemplate), StringComparer.Ordinal)
            .ToList();

        // Block attributes are written in the template, so they are checked here once, at the block's line; so are
        // the heading levels under PDF/UA.
        var blockErrors = compiler.TemplateBlocks()
            .SelectMany(block => DocumentTemplateSpecValidator.ValidateBlockAttributes(block.Block, block.Label)
                .Select(error => (Message: error, Line: block.LineOf(error))))
            .Concat(AccessibilityValidator.ValidateHeadings(accessibility, definition.Nodes))
            .Concat(ValidateLooks(compiler, definition.Conformance ?? PdfConformance.None, accessibility, definition.Culture))
            .ToList();
        var fonts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (fontErrors.Count == 0)
        {
            foreach (var font in definition.Fonts)
            {
                LoadFont(loader, font.Regular, $"fonts.{font.Name}.regular", fonts, errors);
                LoadFont(loader, font.Bold, $"fonts.{font.Name}.bold", fonts, errors);
                LoadFont(loader, font.Italic, $"fonts.{font.Name}.italic", fonts, errors);
                LoadFont(loader, font.BoldItalic, $"fonts.{font.Name}.boldItalic", fonts, errors);
            }
        }

        var template = new DocumentTemplate(compiler, name, new AssetLoader(assets, fonts));
        if (errors.Count != 0 || blockErrors.Count != 0)
        {
            var located = errors.Select(error => template.Locate(error, null, null))
                .Concat(blockErrors.Select(error => $"{error.Message} (in '{name}' at line {error.Line})"))
                .ToArray();
            throw new DocumentTemplateException(
                $"Template '{name}' is invalid:{Environment.NewLine}{string.Join(Environment.NewLine, located)}",
                name,
                errors.Count != 0 ? template.LineOf(errors[0], null) : blockErrors[0].Line,
                record: null,
                located);
        }

        return template;
    }

    /// <summary>
    /// Binds one record and validates the result, including that every image exists, is a PNG or JPEG within the
    /// pixel limit and suits <paramref name="conformance"/>, so a batch can check all records before writing anything.
    /// <paramref name="images"/> are those of the run (<see cref="StartRun"/>); without it the document has its own.
    /// </summary>
    internal BoundDocument Bind(
        JsonElement record,
        RecordReference recordReference,
        CultureInfo? culture,
        PdfConformance conformance,
        PdfAccessibility accessibility = PdfAccessibility.None,
        ImageStore? images = null)
    {
        var recordLabel = recordReference.ToString();
        if (record.ValueKind != JsonValueKind.Object)
        {
            throw new DocumentTemplateException(
                $"Record {recordLabel} for '{Name}' must be a JSON object, not {record.ValueKind}.",
                Name,
                line: null,
                recordLabel);
        }

        ValidateDeclaredData(record, recordLabel);
        var bound = _compiler.Bind(record, recordReference, culture ?? Culture);

        var errors = DocumentTemplateSpecValidator.ValidateRecord(bound.Spec)
            .Concat(AccessibilityValidator.ValidateRecordHeadings(accessibility, bound.Spec))
            .ToArray();
        if (errors.Length != 0)
        {
            var located = errors.Select(error => Locate(error, bound, recordLabel)).ToArray();
            throw new DocumentTemplateException(
                $"Rendered document specification of '{Name}' is invalid for record {recordLabel}:{Environment.NewLine}" +
                string.Join(Environment.NewLine, located),
                Name,
                LineOf(errors[0], bound),
                recordLabel,
                located);
        }

        bound = bound with { Images = images ?? new ImageStore(_assets, keepsDataImages: true) };
        ValidateImages(bound, recordLabel, conformance);
        return bound;
    }

    /// <summary>
    /// Checks a record against the template's <c>data:</c> declaration, when it has one: every problem, each with its
    /// JSON path and the line that declares the field, in one error naming the record.
    /// </summary>
    private void ValidateDeclaredData(JsonElement record, string recordLabel)
    {
        if (_compiler.Definition.Data is not { } shape)
        {
            return;
        }

        var problems = DataRecordValidator.Validate(shape, record);
        if (problems.Count == 0)
        {
            return;
        }

        // Located here, not with Locate: a field named like a front matter key (page, theme) isn't that key.
        var located = problems
            .Select(problem => $"{problem} (in '{Name}' at line {problem.Line} for record {recordLabel})")
            .ToArray();
        throw new DocumentTemplateException(
            $"Record {recordLabel} for '{Name}' doesn't match the template's data declaration:{Environment.NewLine}" +
            string.Join(Environment.NewLine, located),
            Name,
            problems[0].Line,
            recordLabel,
            located);
    }

    /// <summary>
    /// Checks that the document can be written with the conformance level (the settings', else the template's),
    /// attachments and XMP metadata of <paramref name="settings"/>, before anything is bound or laid out.
    /// </summary>
    /// <exception cref="DocumentTemplateException">The settings can't be honoured; every reason is listed.</exception>
    internal PdfArchiveOptions ResolveArchiving(RenderSettings settings, string? recordLabel)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var conformance = settings.Conformance ?? Conformance;
        var accessibility = settings.Accessibility ?? Accessibility;
        var attachments = settings.Attachments?.ToArray() ?? [];
        var xmpMetadata = settings.XmpMetadataSnapshot;

        var errors = new List<string>();
        var headingErrors = new List<(string Message, int Line)>();
        if (!Enum.IsDefined(conformance))
        {
            errors.Add($"Conformance level {(int)conformance} is not a known conformance level.");
        }
        else if (!Enum.IsDefined(accessibility))
        {
            errors.Add($"Accessibility standard {(int)accessibility} is not a known accessibility standard.");
        }
        else
        {
            var definition = _compiler.Definition;
            errors.AddRange(ArchivingValidator.ValidateFonts(conformance, definition.Theme, definition.Fonts, _compiler.UsesCodeFont, accessibility, definition.Styles));
            errors.AddRange(ArchivingValidator.ValidateAttachments(conformance, attachments));
            errors.AddRange(ArchivingValidator.ValidateXmpMetadata(conformance, xmpMetadata));
            errors.AddRange(AccessibilityValidator.ValidateTitle(accessibility, definition.DocumentTitleTemplate));
            headingErrors.AddRange(AccessibilityValidator.ValidateHeadings(accessibility, definition.Nodes));
            headingErrors.AddRange(ValidateLooks(_compiler, conformance, accessibility, culture: null));
        }

        if (errors.Count != 0 || headingErrors.Count != 0)
        {
            var record = recordLabel is null ? string.Empty : $" for record {recordLabel}";
            var located = errors.Select(error => Locate(error, null, recordLabel))
                .Concat(headingErrors.Select(error => $"{error.Message} (in '{Name}' at line {error.Line}{record})"))
                .ToArray();
            var target = recordLabel is null ? $"'{Name}'" : $"'{Name}' for record {recordLabel}";
            throw new DocumentTemplateException(
                $"Render settings are invalid for {target}:{Environment.NewLine}{string.Join(Environment.NewLine, located)}",
                Name,
                errors.Count != 0 ? LineOf(errors[0], null) : headingErrors[0].Line,
                recordLabel,
                located);
        }

        var tagged = accessibility != PdfAccessibility.None || (settings.Tagged ?? Tagged);
        if (conformance == PdfConformance.None && attachments.Length == 0 && !tagged)
        {
            return PdfArchiveOptions.None;
        }

        return new PdfArchiveOptions(conformance, attachments, xmpMetadata)
        {
            Tagged = tagged,
            Accessibility = accessibility,
            Language = LanguageOf(settings.Culture ?? Culture),
        };
    }

    /// <summary>The images shared by a run of documents, for <see cref="Bind"/>.</summary>
    internal ImageStore StartRun() => new(_assets, keepsDataImages: false);

    // The document language (/Lang) of a culture: its BCP 47 name, English for the invariant culture.
    private static string LanguageOf(CultureInfo culture) => string.IsNullOrEmpty(culture.Name) ? "en" : culture.Name;

    /// <summary>Lays out and writes a bound record; layout and asset errors name the template, line and record.</summary>
    internal byte[] RenderBound(
        BoundDocument bound,
        RenderSettings settings,
        PdfArchiveOptions archive,
        RecordReference recordReference,
        CancellationToken cancellationToken)
    {
        return RenderBoundDocument(bound, settings, archive, recordReference, cancellationToken).Pdf;
    }

    /// <summary>
    /// Lays out and writes a bound record, with its layout report when <see cref="RenderSettings.IncludeLayoutReport"/>
    /// is set; the PDF is the same either way.
    /// </summary>
    internal RenderedDocument RenderBoundDocument(
        BoundDocument bound,
        RenderSettings settings,
        PdfArchiveOptions archive,
        RecordReference recordReference,
        CancellationToken cancellationToken)
    {
        return Located(bound, recordReference, () =>
        {
            var (pdf, layout) = DocumentTemplateRenderer.Render(bound.Spec, bound.Images, settings.CreationDate, archive, cancellationToken);
            return new RenderedDocument(pdf, settings.IncludeLayoutReport ? LayoutReportBuilder.Build(layout, ReportName, settings.RecordId) : null);
        });
    }

    /// <summary>The settings without what a merged PDF leaves out, also when the template asks for it.</summary>
    internal static RenderSettings ForMerge(RenderSettings settings) =>
        settings with { Conformance = PdfConformance.None, Accessibility = PdfAccessibility.None, Tagged = false };

    /// <summary>Lays out bound records one by one and writes them into one PDF (<see cref="RenderMerged"/>).</summary>
    internal byte[] RenderMergedBound(
        IEnumerable<(BoundDocument Bound, RecordReference Reference)> documents,
        MergeSettings settings,
        CancellationToken cancellationToken)
    {
        using var merged = new PdfPainter.Merged(settings.DoubleSided);
        (BoundDocument Bound, RecordReference Reference)? last = null;
        foreach (var document in documents)
        {
            Located(document.Bound, document.Reference, () =>
            {
                DocumentTemplateRenderer.AddTo(merged, document.Bound.Spec, document.Bound.Images, cancellationToken);
                return true;
            });
            last = document;
        }

        if (last is not { } end)
        {
            var message = $"There are no records to render, and a PDF needs at least one page (in '{Name}')";
            throw new DocumentTemplateException(message, Name, line: null, record: null, [message]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Located(end.Bound, end.Reference, () =>
            merged.Finish(DocumentTemplateRenderer.DefaultTitle, settings.CreationDate ?? PdfRenderSettings.DefaultCreationDate));
    }

    // What belongs to one customer's file can't be in a PDF for the printer; asking for it is an error, so nobody counts on it.
    private void CheckForMerge(RenderSettings settings, RecordReference record)
    {
        var refused = new List<string>();
        if (settings.Conformance is not (null or PdfConformance.None))
        {
            refused.Add(nameof(RenderSettings.Conformance));
        }

        if (settings.Accessibility is not (null or PdfAccessibility.None))
        {
            refused.Add(nameof(RenderSettings.Accessibility));
        }

        if (settings.Tagged == true)
        {
            refused.Add(nameof(RenderSettings.Tagged));
        }

        if (settings.Attachments is { Count: > 0 })
        {
            refused.Add(nameof(RenderSettings.Attachments));
        }

        if (settings.XmpMetadataSnapshot is not null)
        {
            refused.Add(nameof(RenderSettings.XmpMetadata));
        }

        var errors = refused
            .Select(name => $"A merged PDF is for printing and can't have {nameof(RenderSettings)}.{name}; use {nameof(RenderAll)} for separate PDFs")
            .ToList();
        if (settings.CreationDate is not null)
        {
            errors.Add($"The creation date of a merged PDF is {nameof(MergeSettings)}.{nameof(MergeSettings.CreationDate)}, not that of a record");
        }

        if (errors.Count != 0)
        {
            var label = record.ToString();
            var located = errors.Select(error => Locate(error, null, label)).ToArray();
            throw new DocumentTemplateException(string.Join(Environment.NewLine, located), Name, line: null, label, located);
        }
    }

    // A missing record is an error of that record, not of the call.
    private JsonElement ToRunRecordElement<T>(T record, RecordReference reference) =>
        record is null ? JsonSerializer.SerializeToElement<object?>(null) : ToRecordElement(record, reference);

    /// <summary>Lays out a bound record without writing a PDF and describes the layout.</summary>
    internal LayoutReport LayoutBound(
        BoundDocument bound,
        RenderSettings settings,
        PdfConformance conformance,
        RecordReference recordReference,
        CancellationToken cancellationToken)
    {
        return Located(bound, recordReference, () =>
            LayoutReportBuilder.Build(
                DocumentTemplateRenderer.Layout(bound.Spec, bound.Images, conformance, cancellationToken),
                ReportName,
                settings.RecordId));
    }

    /// <summary>Lays out a bound record once and returns its SVG pages and the layout report of the same layout.</summary>
    internal (IReadOnlyList<string> Pages, LayoutReport Report) RenderSvgBound(
        BoundDocument bound,
        RenderSettings settings,
        PdfConformance conformance,
        RecordReference recordReference,
        CancellationToken cancellationToken)
    {
        var (svg, report) = RenderSvgBound(bound, settings, conformance, recordReference, Rendering.Svg.SvgPaintOptions.Default, cancellationToken);
        return (svg.Pages, report);
    }

    /// <summary>
    /// Lays out a bound record once and returns its SVG pages, written with <paramref name="options"/>, and the layout
    /// report of the same layout.
    /// </summary>
    internal (Rendering.Svg.SvgDocument Svg, LayoutReport Report) RenderSvgBound(
        BoundDocument bound,
        RenderSettings settings,
        PdfConformance conformance,
        RecordReference recordReference,
        Rendering.Svg.SvgPaintOptions options,
        CancellationToken cancellationToken)
    {
        return Located(bound, recordReference, () =>
        {
            var (svg, layout) = DocumentTemplateRenderer.RenderSvg(bound.Spec, bound.Images, conformance, options, cancellationToken);
            return (svg, LayoutReportBuilder.Build(layout, ReportName, settings.RecordId));
        });
    }

    /// <summary>
    /// The playground's live preview of one record from one layout: the SVG pages written with
    /// <paramref name="options"/>, the layout report and, when the template has checks, their results on that report.
    /// </summary>
    /// <exception cref="DocumentTemplateException">The record doesn't bind, the document is invalid or an asset is missing.</exception>
    internal Rendering.Svg.SvgPreview Preview(
        JsonElement record,
        RenderSettings settings,
        Rendering.Svg.SvgPaintOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(options);

        var recordReference = new RecordReference(0, settings.RecordId);
        var archive = ResolveArchiving(settings, settings.RecordId is null ? null : recordReference.ToString());
        var bound = Bind(record, recordReference, settings.Culture, archive.Conformance, archive.Accessibility);
        var (svg, report) = RenderSvgBound(bound, settings, archive.Conformance, recordReference, options, cancellationToken);
        return new Rendering.Svg.SvgPreview(svg, report, HasChecks ? CheckLaidOut(record, recordReference, report) : null);
    }

    // The template in a layout report: its file name, so a report doesn't depend on where the template lies.
    internal string ReportName => Path.GetFileName(Name);

    // Runs layout (and painting); layout and asset errors name the template, line and record.
    private T Located<T>(BoundDocument bound, RecordReference recordReference, Func<T> render)
    {
        try
        {
            return render();
        }
        catch (Rendering.Fonts.MissingGlyphException ex) when (ex.Line is not null)
        {
            var recordLabel = recordReference.ToString();
            var message = $"{ex.Message} (in '{Name}' at line {ex.Line} for record {recordLabel})";
            throw new DocumentTemplateException(message, Name, ex.Line, recordLabel, [message], ex);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            var recordLabel = recordReference.ToString();
            var message = Locate(ex.Message, bound, recordLabel);
            throw new DocumentTemplateException(message, Name, LineOf(ex.Message, bound), recordLabel, [message], ex);
        }
        catch (Exception ex) when (IsUnexpected(ex))
        {
            // Anything else (an asset provider's UnauthorizedAccessException, a writer bug) is still a template error.
            var recordLabel = recordReference.ToString();
            var message = Locate($"Rendering failed: {ex.Message}", bound, recordLabel);
            throw new DocumentTemplateException(message, Name, line: null, recordLabel, [message], ex);
        }
    }

    /// <summary>
    /// The record as JSON (<see cref="ToJsonElement"/>); a record that can't be serialised is a
    /// <see cref="DocumentTemplateException"/> naming the record.
    /// </summary>
    internal JsonElement ToRecordElement(object record, RecordReference recordReference)
    {
        try
        {
            return ToJsonElement(record);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            var recordLabel = recordReference.ToString();
            throw new DocumentTemplateException(
                $"Record {recordLabel} for '{Name}' can't be serialised to JSON: {ex.Message}",
                Name,
                line: null,
                recordLabel,
                errors: null,
                ex);
        }
    }

    /// <summary>A record as JSON: a <see cref="JsonElement"/> as is, anything else serialised with web defaults.</summary>
    internal static JsonElement ToJsonElement(object record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return record switch
        {
            JsonElement element => element,
            JsonDocument document => document.RootElement,
            JsonNode node => JsonSerializer.SerializeToElement(node, RecordSerializerOptions),
            _ => JsonSerializer.SerializeToElement(record, record.GetType(), RecordSerializerOptions)
        };
    }

    private byte[] RenderCore(object record, RenderSettings settings, CancellationToken cancellationToken)
    {
        return RenderDocumentCore(record, settings, cancellationToken).Pdf;
    }

    private RenderedDocument RenderDocumentCore(object record, RenderSettings settings, CancellationToken cancellationToken)
    {
        var recordReference = new RecordReference(0, settings.RecordId);
        return RenderDocumentCore(
            ToRecordElement(record, recordReference),
            settings,
            recordReference,
            settings.RecordId is null ? null : recordReference.ToString(),
            images: null,
            cancellationToken);
    }

    private RenderedDocument RenderDocumentCore(
        JsonElement record,
        RenderSettings settings,
        RecordReference recordReference,
        string? settingsLabel,
        ImageStore? images,
        CancellationToken cancellationToken)
    {
        var archive = ResolveArchiving(settings, settingsLabel);
        var bound = Bind(record, recordReference, settings.Culture, archive.Conformance, archive.Accessibility, images);
        return RenderBoundDocument(bound, settings, archive, recordReference, cancellationToken);
    }

    private void ValidateImages(BoundDocument bound, string recordLabel, PdfConformance conformance)
    {
        var blocks = bound.Spec.Blocks;
        for (var index = 0; index < blocks.Count; index++)
        {
            var block = blocks[index];
            if (!block.Type.Equals(DocumentBlockTypes.Image, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var label = $"blocks[{index}].imagePath";
            try
            {
                // The whole image: a JPEG's frame header (size, components) can follow large metadata segments.
                var image = bound.Images.Read(block.ImagePath ?? string.Empty, label, block.ImagePathFromData);
                var described = $"{label} '{AssetLoader.Describe(block.ImagePath!)}'";
                var error = ArchivingValidator.ValidateImage(conformance, image.Info(described), described);
                if (error is not null)
                {
                    throw new InvalidOperationException(error);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException)
            {
                var message = Locate(ex.Message, bound, recordLabel);
                throw new DocumentTemplateException(message, Name, bound.BlockLines[index], recordLabel, [message], ex);
            }
            catch (Exception ex) when (IsUnexpected(ex))
            {
                var message = Locate(
                    $"{label} '{AssetLoader.Describe(block.ImagePath ?? string.Empty)}' can't be read: {ex.Message}",
                    bound,
                    recordLabel);
                throw new DocumentTemplateException(message, Name, bound.BlockLines[index], recordLabel, [message], ex);
            }
        }
    }

    /// <summary>
    /// An exception to wrap in a <see cref="DocumentTemplateException"/>: not cancellation, not already a template
    /// error and not running out of memory.
    /// </summary>
    private static bool IsUnexpected(Exception exception)
    {
        return exception is not (OperationCanceledException or DocumentTemplateException or OutOfMemoryException);
    }

    private static void LoadFont(
        AssetLoader loader,
        string? path,
        string label,
        Dictionary<string, byte[]> fonts,
        List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(path) || fonts.ContainsKey(path))
        {
            return;
        }

        try
        {
            var (bytes, error) = FontRegistry.ReadFontFile(loader.ReadAll(path, label), $"{label} '{path}'");
            error ??= FontRegistry.CheckEmbeddingPermission(bytes, $"{label} '{path}'");
            if (error is null)
            {
                fonts[path] = bytes!;
            }
            else
            {
                errors.Add(error);
            }
        }
        catch (IOException ex)
        {
            errors.Add(ex.Message);
        }
        catch (Exception ex) when (IsUnexpected(ex))
        {
            errors.Add($"{label} '{path}' can't be read: {ex.Message}");
        }
    }

    /// <summary>Appends where an error applies: the template, the line (when known) and the record.</summary>
    private string Locate(string message, BoundDocument? bound, string? record)
    {
        var line = LineOf(message, bound);
        var location = line is null ? $"in '{Name}'" : $"in '{Name}' at line {line.Value}";

        // A value the brand file supplies: its line there; the location stays the template's brand line.
        if (_compiler.Definition.Brand is { } brand && FrontMatterKeyOf(message) is { } key &&
            brand.KeyLines.TryGetValue(key, out var brandLine))
        {
            message = $"{message} ({BrandSourceMarker}'{brand.Path}' at line {brandLine})";
        }

        return record is null ? $"{message} ({location})" : $"{message} ({location} for record {record})";
    }

    /// <summary>
    /// The template line of an error message that starts with a block (<c>blocks[3]</c>) or a front matter key
    /// (<c>theme.accentColor</c>, <c>fonts.Lato.bold</c>).
    /// </summary>
    private int? LineOf(string message, BoundDocument? bound)
    {
        var blockMatch = BlockReference().Match(message);
        if (blockMatch.Success && bound is not null &&
            int.TryParse(blockMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var blockIndex) &&
            blockIndex < bound.BlockLines.Count)
        {
            return bound.BlockLines[blockIndex];
        }

        return FrontMatterKeyOf(message) is { } key ? _compiler.Definition.FrontMatterLines[key] : null;
    }

    /// <summary>The longest front matter key (<c>theme.accentColor</c>, <c>fonts.Lato.bold</c>) a message starts with.</summary>
    private string? FrontMatterKeyOf(string message)
    {
        string? matched = null;
        foreach (var key in _compiler.Definition.FrontMatterLines.Keys)
        {
            if (key.Length > (matched?.Length ?? 0) &&
                message.StartsWith(key, StringComparison.OrdinalIgnoreCase) &&
                (message.Length == key.Length || !char.IsLetterOrDigit(message[key.Length])))
            {
                matched = key;
            }
        }

        return matched;
    }

    private static string GetTemplatePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path);
    }

    private static DocumentTemplate CreateFromFile(string fullPath, string markdown, TemplateOptions? options)
    {
        var assets = options?.Assets ?? new DirectoryAssetProvider(Path.GetDirectoryName(fullPath)!);
        return Create(markdown, options?.Name ?? Path.GetFileName(fullPath), assets);
    }

    private static string ResolveResourceName(Assembly assembly, string resourceName)
    {
        var wanted = resourceName.Trim().Replace('/', '.').Replace('\\', '.');
        var names = assembly.GetManifestResourceNames();

        var exact = names.FirstOrDefault(name => name.Equals(wanted, StringComparison.Ordinal))
            ?? names.FirstOrDefault(name => name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        var matches = names
            .Where(name => name.EndsWith("." + wanted, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToArray();

        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new FileNotFoundException(
                $"Assembly {assembly.GetName().Name} has no embedded resource named '{resourceName}' or ending in " +
                $"'.{wanted}'.",
                resourceName),
            _ => throw new ArgumentException(
                $"Several embedded resources end in '.{wanted}': {string.Join(", ", matches)}. Use the full name.",
                nameof(resourceName))
        };
    }

    [GeneratedRegex(@"blocks\[(\d+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex BlockReference();
}
