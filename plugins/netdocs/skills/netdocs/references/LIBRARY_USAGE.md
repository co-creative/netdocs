<!-- Generated from docs/LIBRARY_USAGE.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# Library Usage

`Net.Code.Pdf.Templating` renders the same Markdown templates as the `netpdf` CLI, in-process: parse a template
once, then render one record at a time to a `byte[]` or a `Stream`. Use it to generate quotes, invoices or letters
in a web application, a worker or a container. The template format is described in
[template-format.md](TEMPLATE_FORMAT.md).

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/quote.md");

byte[] pdf = template.Render(new { Number = "Q-1", Customer = new { Name = "Contoso" }, Total = 1234.5m });
```

## Parse Once, Render Many

| Source | Call | Default assets |
| --- | --- | --- |
| A file | `DocumentTemplate.Load(path)` or `await DocumentTemplate.LoadAsync(path, options, ct)` | the template's directory |
| An embedded resource | `DocumentTemplate.FromResource(assembly, "Quote.md")` | the resources next to the template |
| A string | `DocumentTemplate.Parse(markdown, options)` | none (only `data:` URI images) |

Parsing checks everything that doesn't depend on a record: the syntax, directives, filters, `culture`, the font
declarations and the font files (read once and kept). An invalid template throws a `DocumentTemplateException`
naming the template and the line, before any record is rendered.

A `DocumentTemplate` is immutable and thread-safe: keep one per template (for example as a singleton) and render
from as many threads as you like. Parsing is the expensive part; don't parse per request. [On a server](#on-a-server) says what
else matters there.

`TemplateOptions` sets the name used in error messages (`Name`, default: the file or resource name, or
`"template"`) and where images and fonts come from (`Assets`, see [Assets](#assets)):

```csharp
var template = DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "quote.md", Assets = assets });
```

`FromResource` accepts the full manifest resource name or its end (`Quote.md`, `Templates.Quote.md`). For a template
embedded as `MyApp.Templates.Quote.md`, the asset path `fonts/Lato-Regular.ttf` is the resource
`MyApp.Templates.fonts.Lato-Regular.ttf`. Embed templates and fonts in the `.csproj`:

```xml
<ItemGroup>
  <EmbeddedResource Include="Templates\**\*.md;Templates\**\*.ttf;Templates\**\*.png" />
</ItemGroup>
```

### A mail merge

`RenderAll` renders one document per record, in order. This renders and saves a list of invoices:

```csharp
foreach (var document in template.RenderAll(invoices, invoice => new RenderSettings { RecordId = invoice.Number }))
{
    await File.WriteAllBytesAsync($"{++count}.pdf", document.Pdf, cancellationToken);
}
```

- **Each PDF is the same** as `Render` gives for that record.
- **The images the template names are read once** for the whole run, so every document has the same logo. They are released when the loop
  ends, and the next run reads them again. An image whose path has a placeholder (`path="{{ photo }}"`) is read for its document only.
- **One document at a time:** a record is rendered when the loop asks for it. Leave the loop, and no more are rendered.
- **Settings per record** are optional: its name in error messages, its culture or its attachments.
- **The first record that fails ends the run** with a `DocumentTemplateException` that names it. To know that before the first document is
  sent, call [`Validate`](#validation) with all records first.
- To use several threads, give each its own part of the records and its own call to `RenderAll`.

### One PDF to print

`RenderMerged` renders all records into one PDF, for a printer:

```csharp
byte[] pdf = template.RenderMerged(
    invoices,
    invoice => new RenderSettings { RecordId = invoice.Number },
    new MergeSettings { DoubleSided = true });
```

- **Every document starts on a new page** and looks as it does alone, with its own page numbers, header and footer.
- **`DoubleSided`** adds an empty page after a document with an odd number of pages, so the next one starts on the front of a sheet. Without
  it the documents follow each other directly.
- **Every font and image is in the PDF once.** 500 example invoices are 0.7 MB in one PDF, and 10 MB as separate files.
- **It is for printing only:** no PDF/A, PDF/UA, tags, bookmarks, links or attachments, also when the template asks for them. Asking for one of them in
  the settings of a record is an error. For files to send or to keep, use `RenderAll`.
- **A record that fails** ends the call with a `DocumentTemplateException` that names it, and there is no PDF. No records is an error too.
- The whole PDF is in memory. For a very large run, divide the records over several calls.

## Records

A record is one JSON object:

- a `JsonElement` (or `JsonDocument`, `JsonNode`) as is, or
- any object, serialised with System.Text.Json web defaults (camelCase property names).

Placeholder lookup is case-insensitive, so `{{ number }}` matches `Number` and `number`. Numbers keep their exact
decimal value (`decimal` properties are not rounded). Callers that care about allocations pass a `JsonElement`.

The library renders one record per call. The CLI's "JSON array in, one file per record" contract lives in the CLI.

## Output

```csharp
byte[] pdf = template.Render(record);                                   // nothing touches the disk

await template.RenderAsync(record, response.Body, settings, cancellationToken);
```

- `RenderAsync` writes to the caller's stream and never closes or disposes it.
- The PDF is complete before anything is written: when rendering fails or the token is cancelled, nothing is
  written and the call throws (`DocumentTemplateException` or `OperationCanceledException`).
- Output is deterministic: the same template, record, assets and settings give the same bytes. Streams are
  compressed with .NET's `ZLibStream`, so this assumes the runtime's zlib compresses the same way everywhere.
  Microsoft's .NET builds bundle the same zlib-ng on Windows, Linux and macOS; a runtime built by a Linux
  distribution against the system zlib may compress differently. The PDF is then still correct, but its bytes
  (and `/ID`) can differ from another runtime's.

## Render Settings

```csharp
using System.Globalization;

var settings = new RenderSettings
{
    Culture = CultureInfo.GetCultureInfo("fr-BE"),            // overrides the template's culture
    CreationDate = DateTimeOffset.UtcNow,                     // written in the PDF; default: a fixed date
    RecordId = "Q-2026-0042",                                 // used in error messages instead of "record 1"
    Tagged = true,                                            // a tagged PDF; default: the template's tagged
    Accessibility = PdfAccessibility.PdfUA1,                  // None or PdfUA1; overrides the template's accessibility
};
byte[] pdf = template.Render(record, settings);
```

Without settings (or with `RenderSettings.Default`) the template's `culture` and `conformance` apply (invariant and
none without them) and the creation date is fixed, so output stays byte-deterministic. Set `CreationDate` when the
PDF should carry the real date. `Conformance`, `Attachments` and `XmpMetadata` are described in
[Archiving and attachments](#archiving-and-attachments).

**Tagged PDF and PDF/UA.** `Tagged = true` writes a tagged PDF: a structure tree read from the template (headings,
paragraphs, lists, quotes, code, tables, links and figures in the template's order), with the page furniture as
artifacts and the document language from the culture. `Accessibility = PdfAccessibility.PdfUA1` writes a PDF that
follows PDF/UA-1: tagged (whatever `Tagged` says), with the PDF/UA identification in the XMP metadata, and it fails
validation unless every font is embedded, `documentTitle` is set and the headings start at level 1 without skipping
a level. It combines with `Conformance` (PDF/A-2b and PDF/UA-1 in one file). Without these settings the template's
`tagged` and `accessibility` apply (see [Accessibility](TEMPLATE_FORMAT.md#accessibility));
`DocumentTemplate.Tagged` and `DocumentTemplate.Accessibility` tell what the template declares, and with PDF/UA
`DocumentTemplate.Warnings` includes a `DECORATIVE_IMAGE` warning for each image without alternative text. Untagged
output is unchanged.

## Layout Report

```csharp
LayoutReport report = await template.LayoutAsync(record, settings, cancellationToken);   // no PDF
File.WriteAllText("quote.layout.json", report.ToJson());

foreach (var overflow in report.Events.Where(e => e.Type == LayoutEventType.Overflow))
{
    Console.WriteLine($"page {overflow.Page}, line {overflow.Line}: {overflow.DataPath} {overflow.Message}");
}

RenderedDocument rendered = template.RenderDocument(record, new RenderSettings { IncludeLayoutReport = true });
```

`LayoutAsync` lays out one record as `Render` would with the same settings, without painting it, and returns its
`LayoutReport`: the page size, per page (`Pages`) the blocks in reading order (`LayoutReportBlock`: `Kind`, `Line`,
`Box`, `Text`, `DataPaths`, `Runs`, and `Row` for table rows), each run (`LayoutTextRun`) with its `Segments`
(`SourceSegment`: the range of the run's text bound from a placeholder and its `DataPath`, such as
`lines[2].description`), and the layout events (`LayoutEvent`: `Type`, `Page`, `Box`, `Line`, `DataPath`, `Message`,
and `Cause` for page breaks). Boxes (`LayoutBox`) are in points from the top-left corner of the page.

`RenderDocument` renders as `Render` does and, with `RenderSettings.IncludeLayoutReport`, returns the report of the
same layout next to the PDF (`RenderedDocument.Pdf`, `RenderedDocument.LayoutReport`). The PDF bytes are the same
with or without the report. `ToJson()` (or `ToJsonUtf8()`) writes the report in its stable, versioned JSON form; the
[layout report](LAYOUT_REPORT.md) page describes the format and every event. Errors are the same
`DocumentTemplateException`s as for rendering.

## Checks

```csharp
CheckReport checks = await template.CheckAsync(record, settings, cancellationToken);   // no PDF
if (!checks.Passed)
{
    foreach (var failed in checks.Failures)
    {
        Console.WriteLine($"check \"{failed.Name}\": {failed.Message}");
    }
}
```

`CheckAsync` lays out one record as `LayoutAsync` does and evaluates the template's
[checks](TEMPLATE_FORMAT.md#checks) (its `checks:` front matter) on that layout. The `CheckReport` has the template
name, the `Record` identifier (`RenderSettings.RecordId`), the `PageCount` and one `CheckResult` per check in
template order: `Name` (its `name:` or its kind), `Kind` (`CheckKind.Pages`, `OnPage`, `Shown`, `NoEvents`,
`AllFieldsShown`), `Line`, `Outcome` (`CheckOutcome.Passed`, `Failed` or `Skipped`), `Message` (the first failure with
its page, line and data path, or why the check was skipped) and `Failures` (`CheckFailure`: `Page`, `Line`,
`DataPath`, `Message`; each may be `null` where it doesn't apply). `Passed` is true when no check failed; `Failures`
lists the failed checks. `ToJson()` writes the report as JSON (`checkVersion: 2`), in the shape of one record of
[`template check --format json`](CLI.md#template-check), but with the identifier as `record`. `HasChecks` tells whether the template declares any; a
template without checks gives a report without results.

Check errors in the template (an unknown kind, a field the data declaration doesn't have) fail `Parse` and `Load`
like other template errors. A record that doesn't bind throws the same `DocumentTemplateException` as rendering.
For checks the fixed vocabulary can't express, evaluate the public `LayoutReport` yourself.

### Edge cases

```csharp
string cases = template.GenerateEdgeCases(sampleRecord, new EdgeCaseOptions { ManyItems = 200 });
foreach (var record in JsonDocument.Parse(cases).RootElement.EnumerateArray())
{
    var name = record.GetProperty("$case").GetString();   // "long customer.name", "many items", ...
    try
    {
        var report = await template.CheckAsync(record, new RenderSettings { RecordId = name }, cancellationToken);
        // report.Failures name the page, line and data path
    }
    catch (DocumentTemplateException ex)
    {
        // the case can't be rendered: a character the font can't write, a value a block rejects
    }
}
```

`GenerateEdgeCases` returns records generated from the template's data shape (declared, or inferred) as a JSON array,
each varying one field of the sample (or, with `null`, of the minimal record) and named in a `$case` field; the
variations are listed under [Template cases](CLI.md#template-cases). The same template and sample give the same
text. `EdgeCaseOptions.ManyItems` (default 200, at least 2) is the item count of the `many` cases. `CheckAsync`
throws for a case that doesn't bind; `template check --cases` reports it in `CheckReport.Error` instead.

## SVG Pages

```csharp
IReadOnlyList<string> pages = await template.RenderSvgPagesAsync(record, settings, cancellationToken);   // no PDF
File.WriteAllText("invoice.page-1.svg", pages[0]);
```

`RenderSvgPagesAsync` lays out one record as `Render` would with the same settings and returns each page as a
self-contained SVG document, for review: a browser shows it without a PDF viewer, and a text diff of two versions is
meaningful. The page is its size in points; every text run is a `<text>` at its position with its measured width
(`textLength`); declared fonts are embedded as `@font-face` data of the characters each page uses; images are
embedded as data URIs; lines and rectangles are shapes and links `<a>` elements. The PDF standard fonts are named by
a generic family (`sans-serif`, `serif`, `monospace`), so their glyphs differ from a PDF viewer's while positions and
widths stay exact. The output is byte-deterministic: the same record gives the same strings on every platform. It is
a review format; the PDF stays the product. [Reviewing changes](REVIEWING.md) shows how `template snapshot` compares
these pages with approved ones. Errors are the same `DocumentTemplateException`s as for rendering.

## Assets

Images, fonts and the template's brand file (`brand:`, see [Brand files](TEMPLATE_FORMAT.md#brand-files)) are read
through an `IAssetProvider`, chosen when the template is parsed; the fonts a brand file names resolve relative to it
and are read through the same provider:

| Provider | Use |
| --- | --- |
| `DirectoryAssetProvider(root, baseDirectory)` | Files on disk. Paths resolve against `baseDirectory` (default: `root`) and can never leave `root`, even with `..` or absolute paths. `Load` uses the template's directory as root. |
| `InMemoryAssetProvider(assets)` | Name → bytes (generated, downloaded or cached files). Names match case-insensitively; `/` and `\` are the same. |
| `EmbeddedResourceAssetProvider(assembly, prefix)` | Embedded resources: `fonts/Lato.ttf` under prefix `MyApp.Templates` is `MyApp.Templates.fonts.Lato.ttf`. Paths with `..` are never resolved. |

An image path that comes from record data and leaves the `DirectoryAssetProvider` root fails with a
`DocumentTemplateException` saying it "resolves outside the asset root", naming the record, the line and the path
(symbolic links inside the root that point outside it count as outside).

For templates in `templates/` that refer to `../assets/logo.png`, use the parent as root and `templates` (relative
to the root) as base:

```csharp
var assets = new DirectoryAssetProvider("example/invoices", baseDirectory: "templates");
var template = DocumentTemplate.Load("example/invoices/templates/invoice.md", new TemplateOptions { Assets = assets });
```

An image path that is a `data:` URI with a base64 PNG or JPEG (or an SVG, base64 or percent-encoded) is decoded without the provider, so a record can carry
its own image:

```md
:::image path="{{ qrImage }}" width=3
:::
```

```csharp
template.Render(new { QrImage = "data:image/png;base64," + Convert.ToBase64String(qrPng) });
```

Implement `IAssetProvider` (`bool TryOpen(string path, out Stream? stream)`) for other stores; it must be safe to
call from several threads at once. A missing asset fails with an error naming the path, the template line and the
record.

## Archiving and Attachments

Documents that are archived (invoices at posting, signed-off reports) are best kept as PDF/A, and PDF/A-3 lets a
document carry the machine-readable data it was generated from. Both are generic: what is attached, and why, is the
application's business; the library never reads the attached files.

```csharp
var ubl = new PdfAttachment("invoice.xml", ublBytes, "application/xml")
{
    Relationship = AttachmentRelationship.Alternative,   // Source, Data, Alternative, Supplement or Unspecified
    Description = "UBL 2.1 invoice INV-2026-001",        // optional, shown by PDF readers (at most 32767 bytes kept)
    ModificationDate = invoice.IssuedAt,                 // optional; default: the document's creation date
};

byte[] pdf = template.Render(record, new RenderSettings
{
    Conformance = PdfConformance.PdfA3B,                 // None (default), PdfA2B or PdfA3B
    Attachments = [ubl],
});
```

**Conformance.** `PdfA2B` and `PdfA3B` write PDF/A-2b or PDF/A-3b (ISO 19005-2/3, level B): every font embedded, an
sRGB output intent and an XMP packet declaring the level, title and dates. A template selects a level with the front
matter key `conformance: pdfa-3b`; `RenderSettings.Conformance` overrides it (`PdfConformance.None` turns it off).
Validation fails before anything is laid out when the document can't conform: the PDF standard fonts are not
embedded, so a conformant document needs a declared font as `theme.fontName` (the error names the standard
font). The CLI option is `--conformance none|pdfa-2b|pdfa-3b`. PDF/A-1 and PDF/A level "a" are not supported; for
tagged PDF and PDF/UA-1 see [Render settings](#render-settings).

**Attachments.** Any number of files, with PDF/A-3b or without a conformance level. With `PdfA2B` the library
accepts no attachments (PDF/A-2 only allows attachments that are PDF/A files themselves), so they fail validation. Each attachment has a file name (no directory; unique,
case-insensitive), the content (`byte[]`/`ReadOnlyMemory<byte>`, or a stream with
`PdfAttachment.FromStream`/`FromStreamAsync`), a `type/subtype` MIME type without parameters, a relationship, an
optional description and an optional modification date. Each one appears in the reader's attachment list, is
associated with the document (`/AF`) and extracts byte-for-byte. Attachments are library-only; the CLI has no option
for them.

**Custom XMP.** `XmpMetadata` takes an `XDocument` (`x:xmpmeta` or `rdf:RDF` with `rdf:Description` elements) that is
merged into the document's XMP packet, for example a profile's properties and the PDF/A extension schema that
describes them. The library's own entries win on conflict: the PDF/A identification (`pdfaid:*`), `dc:title`,
`dc:format`, the `xmp:` dates, `pdf:Producer` and `pdf:PDFVersion`. Every description gets `rdf:about=""`, as XMP
requires all descriptions in a packet to describe the same resource. Custom XMP needs a conformance level. With
PDF/UA-1 too, the library adds the PDF/UA identification (`pdfuaid:part`) and its extension schema entry, after
yours when you supply `pdfaExtension:schemas`. `RenderSettings` keeps its own copy of the document: changing your
`XDocument` after creating the settings, or the copy the property returns, doesn't change them, so one settings
instance can be shared between threads.

```csharp
using System.Xml.Linq;

var xmp = XDocument.Parse("""
    <x:xmpmeta xmlns:x="adobe:ns:meta/">
      <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:ex="urn:example:document#">
          <ex:DocumentType>INVOICE</ex:DocumentType>
        </rdf:Description>
        <!-- plus an rdf:Description with the pdfaExtension:schemas entry that describes ex:DocumentType -->
      </rdf:RDF>
    </x:xmpmeta>
    """);
var settings = new RenderSettings { Conformance = PdfConformance.PdfA3B, Attachments = [ubl], XmpMetadata = xmp };
```

A Factur-X or ZUGFeRD invoice can be built the same way: attach the CII XML under the file name and relationship the
profile prescribes, and supply the profile's XMP properties and extension schema as `XmpMetadata`. The library has no
built-in knowledge of Factur-X, ZUGFeRD, XRechnung or Peppol.

Output stays byte-deterministic with a conformance level, attachments and custom XMP. The complete, runnable example
(including the extension schema) is `example/archiving/render-pdfa.cs`; CI validates its output with
[veraPDF](https://verapdf.org).

## Validation

```csharp
ValidationResult result = template.Validate(sampleRecords);
if (!result.IsValid) { foreach (var error in result.Errors) Console.WriteLine(error); }

ValidationResult archival = template.Validate(sampleRecords, new RenderSettings { Conformance = PdfConformance.PdfA2B });
```

`Validate` binds sample records without writing PDFs and reports every failing record, as text in `Errors` and with its
template line in `Diagnostics`: missing fields, values that
don't match the template's [data section](TEMPLATE_FORMAT.md#data-declaration), values of the wrong type for a filter, invalid blocks and missing or unsupported images. With render settings it also reports what
prevents rendering with their conformance level, attachments and XMP metadata, and binds with their culture.
Template errors were already reported by parsing.

### Warnings

```csharp
var template = DocumentTemplate.Parse("Total due\n---\n");
foreach (TemplateWarning warning in template.Warnings)
{
    Console.WriteLine($"line {warning.Line}: {warning.Code} {warning.Message}");
}
```

`Warnings` lists text that parses but probably doesn't mean what it looks like, by line: a `---` line under text
(a heading, not a divider), a single list item numbered like a year, text indented into a code block, a `[note]`
without a link definition, extra blank lines with `markdown.blankLines: collapse`. Each `TemplateWarning` has a
stable `Code` (`SETEXT_HEADING`, `ORDERED_LIST_START`, `INDENTED_CODE`, `UNDEFINED_REFERENCE`,
`COLLAPSED_BLANK_LINES`, `BRAND_OVERRIDE`), the template `Line` and a `Message` that says what to write instead. Warnings never fail
parsing or rendering; they are computed once when the template is parsed, not per record. See
[Warnings](TEMPLATE_FORMAT.md#warnings).

Each warning also has a range, `Line` and `Column` to `EndLine` and `EndColumn` (1-based, columns in UTF-16 code
units, the end exclusive), and `Fixes`: `TemplateFix` records with a `Title`, `Edits` (`TextEdit`: a range and its
`NewText`) and `Safe`, which is false for every warning fix (a person or agent chooses).
`warning.ToDiagnostic()` gives the warning as a `TemplateDiagnostic`, the shape errors use too.

```csharp
try
{
    DocumentTemplate.Parse("Total: {{ total | currncy:EUR }}\n");
}
catch (DocumentTemplateException ex) when (ex.Diagnostic is { } diagnostic)
{
    // line 1, columns 19-26; one safe fix: Replace 'currncy' with 'currency'
    TemplateFix fix = diagnostic.Fixes.Single(fix => fix.Safe);
}
```

A template that fails to parse has `DocumentTemplateException.Diagnostics`: one `TemplateDiagnostic` per entry of
`Errors`, with its `Severity`, `Code` (`TEMPLATE`), range, `Message` (without the template name and line) and
`Fixes`; `Diagnostic` is the first. A did-you-mean with one candidate is a safe fix; equally close candidates give
one unsafe fix each. Errors raised while rendering a record have no diagnostics.

## Data Schema

```csharp
var template = DocumentTemplate.Load("templates/invoice.md");
File.WriteAllText("invoice.schema.json", template.DataSchema);
```

`DataSchema` is the JSON Schema (draft 2020-12) of one record, as JSON text, computed once when the template is
parsed. With a [data section](TEMPLATE_FORMAT.md#data-declaration) it describes the declared fields; the template was
checked against it when parsed, and every record is checked against it before it is bound (`Render`, `RenderAsync`
and `Validate`), with all problems of a record in one `DocumentTemplateException`, one entry per problem in
`Errors`. Without a data section it is inferred from the fields the template uses and describes them, but nothing is
enforced. Properties are in template order; optional fields are left out of `required` and also accept `null`;
`date` and `datetime` fields are strings with `format: date` and `date-time`; a required `any` field, and an item of
an `any` array, is any value but `null` (`{"not": {"type": "null"}}`), an optional `any` field is `{}`; other
properties are allowed. The schema accepts the records the record check accepts.

## Errors

Every error is a `DocumentTemplateException` whose message names the template, the line and the record (its index
counted from 1, or `RenderSettings.RecordId`), plus the field, filter or asset path involved: a missing field that
the data section doesn't declare optional (`Field 'customer.vat' could not be resolved`; when a name in the record is close, the message ends with a
suggestion: `Field 'custmer.vat' could not be resolved. Did you mean 'customer'?`), a filter on a value of the wrong type, an invalid block, a missing
image, a table row that doesn't fit on a page, or a render setting that can't be honoured (a standard font with a
conformance level, attachments with PDF/A-2b, duplicate attachment names). Its properties carry the same information: `TemplateName`, `Line` (when known), `Record` (`null` at parse time) and
`Errors` (all messages, when there are several). An empty template, a record that isn't a JSON object or can't be
serialised, and an unexpected failure while reading assets or writing the PDF (the original exception is the
`InnerException`) are `DocumentTemplateException`s too. `Validate` reports such records in its result instead.
Exceptions of other types: a `null` argument throws `ArgumentNullException`, a cancelled render throws
`OperationCanceledException`, and reading the template itself (`Load`, `LoadAsync`, `FromResource`) throws the
usual file errors (`FileNotFoundException`, `IOException`, `UnauthorizedAccessException`, `ArgumentException` for
an empty path).

## Public API

The package's public types are the ones above: `DocumentTemplate` and `DocumentTemplateException` (namespace
`Net.Code.Pdf.Templating`), `TemplateOptions`, `RenderSettings`, `ValidationResult`, `TemplateWarning`, the diagnostic
types (`TemplateDiagnostic`, `TemplateDiagnosticSeverity`, `TemplateFix`, `TextEdit`), `PdfConformance`,
`PdfAccessibility`,
`PdfAttachment`, `AttachmentRelationship`, `MergeSettings`, `RenderedDocument` and the layout report types (`LayoutReport`,
`LayoutReportPage`, `LayoutReportBlock`, `LayoutTextRun`, `SourceSegment`, `LayoutBox`, `LayoutBlockKind`,
`LayoutEvent`, `LayoutEventType`, `PageBreakCause`) and the check types (`CheckReport`, `CheckResult`,
`CheckFailure`, `CheckKind`, `CheckOutcome`) and `EdgeCaseOptions`, and `IAssetProvider`,
`DirectoryAssetProvider`, `InMemoryAssetProvider` and `EmbeddedResourceAssetProvider`. Everything else is internal and may change between versions.

## Culture and Containers

Formatting filters use .NET culture data (ICU). Container images often enable invariant globalization
(`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` or `<InvariantGlobalization>true</InvariantGlobalization>`); a template
with a `culture` then fails to parse. Turn invariant globalization off and install ICU (`libicu` on Debian/Ubuntu,
`icu-libs` on Alpine) in such images. Exact glyphs can differ slightly between ICU versions (for example the space
before `%` in some cultures).

Formatted values may contain `€`, `£`, accented month names and no-break spaces. The PDF standard fonts write the
WinAnsi characters, which cover these; for other characters (`₹`, `zł`, non-Latin scripts) declare a font
in the template.

## On a Server

A server renders many documents at the same time. Four things decide how many:

- **One template for all threads.** Keep each `DocumentTemplate` as a singleton: it holds the parsed template and its fonts, and
  every render shares them.
- **Images in memory.** Every render reads its images from the asset provider, each once, so a new logo is used for the next document.
  [`RenderAll`](#a-mail-merge) reads those of the template once for many records. With an
  `InMemoryAssetProvider`, a render reads nothing from disk; parse the template again when an image changes.
- **The server garbage collector.** The collector stops every thread while it works, and the default one (workstation) does that much
  more often. ASP.NET Core uses the server collector by default. A worker service or a console program turns it on in its project
  file:

  ```xml
  <ServerGarbageCollection>true</ServerGarbageCollection>
  ```

- **A limit on large documents.** A document is in memory until it is complete, so a few hundred pages take tens of megabytes
  each. Render only some of them at the same time; one-page documents need no limit:

  ```csharp
  // One for the whole application, for example half of the processors.
  private static readonly SemaphoreSlim LargeReports = new(Math.Max(1, Environment.ProcessorCount / 2));

  await LargeReports.WaitAsync(cancellationToken);
  try
  {
      await template.RenderAsync(record, stream, cancellationToken: cancellationToken);
  }
  finally
  {
      LargeReports.Release();
  }
  ```

Documents per second for all threads together, on a Ryzen 9 9900X3D (24 logical processors) with .NET 11:

| Document | Allocated | Collector | 1 thread | 4 | 12 | 24 | Largest heap at 24 |
|---|---:|---|---:|---:|---:|---:|---:|
| Invoice, 1 page, two embedded fonts | 0.21 MB | workstation | 918 | 4,766 | 10,457 | 10,886 | 62 MB |
| | | server | 901 | 4,641 | 9,366 | 9,905 | 48 MB |
| Report, 17 pages | 3.5 MB | workstation | 197 | 540 | 589 | 366 | 125 MB |
| | | server | 199 | 606 | 1,312 | 1,537 | 163 MB |
| Table, 10,000 rows, 400 pages | 71 MB | workstation | 5.7 | 7.2 | 8.6 | 9.1 | 1,725 MB |
| | | server | 7.2 | 20.4 | 34.3 | 36.1 | 2,472 MB |

With the default collector, more than four threads hardly make long documents faster. With the server collector, the
large table is rendered nearly as often on 12 threads as on 24, in two thirds of the memory. Two runs can differ by 30%; measure your own
documents with
[`throughput.cs`](https://github.com/co-creative/netdocs/blob/master/tools/measure-memory/throughput.cs).

## Blazor WebAssembly

The library runs in the browser with Blazor WebAssembly and writes the same bytes there as on a server; the
[playground](https://co-creative.github.io/netdocs/playground/) is such an app.
Three things differ from a server:

- **Culture data.** Blazor loads only the ICU data for the browser's language group by default, so a template with
  `culture: nl-BE` fails to parse in an English browser. To load every culture (about 1.1 MB more), set this in the
  app's project file:

  ```xml
  <BlazorWebAssemblyLoadAllGlobalizationData>true</BlazorWebAssemblyLoadAllGlobalizationData>
  ```

- **Assets.** The browser has no file system with your fonts and images. Embed them in the app and use an
  `EmbeddedResourceAssetProvider`, or download them with `HttpClient` into an `InMemoryAssetProvider`.
- **Output.** Render to a `byte[]` and hand it to JavaScript, which shows or downloads it through a blob URL:

  ```csharp
  byte[] pdf = template.Render(record);
  await JS.InvokeVoidAsync("downloadPdf", "quote.pdf", pdf);   // a byte[] arrives as a Uint8Array
  ```

  ```js
  window.downloadPdf = (name, bytes) => {
    const url = URL.createObjectURL(new Blob([bytes], { type: "application/pdf" }));
    Object.assign(document.createElement("a"), { href: url, download: name }).click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  };
  ```

Rendering runs on the browser's single thread: a one-page document takes a few milliseconds, the two-page invoice
example about 30 ms after the first render.

## Dependencies

The library has no package dependencies: it writes PDFs with its own writer (no third-party PDF library) and has no
native or HTML engine, so it runs on Windows, Linux and macOS, in containers and
in the browser with Blazor WebAssembly. Fonts are always embedded from the declared files; fonts installed on the
machine are never used.
