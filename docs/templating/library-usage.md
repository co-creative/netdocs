# Library Usage

`Net.Code.Pdf.Templating` renders the same Markdown templates as the `netpdf` CLI, in-process: parse a template
once, then render one record at a time to a `byte[]` or a `Stream`. Use it to generate quotes, invoices or letters
in a web application, a worker or a container. The template format is described in
[template-format.md](template-format.md).

```csharp
using Net.Code.Pdf.Templating;
using Net.Code.Pdf.Templating.Abstractions;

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
from as many threads as you like. Parsing is the expensive part; don't parse per request.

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
- Output is deterministic: the same template, record, assets and settings give the same bytes.

## Render Settings

```csharp
var settings = new RenderSettings
{
    Culture = CultureInfo.GetCultureInfo("fr-BE"),            // overrides the template's culture
    CreationDate = DateTimeOffset.UtcNow,                     // written in the PDF; default: a fixed date
    RecordId = "Q-2026-0042",                                 // used in error messages instead of "record 1"
};
byte[] pdf = template.Render(record, settings);
```

Without settings (or with `RenderSettings.Default`) the template's `culture` applies (invariant without one) and the
creation date is fixed, so output stays byte-deterministic. Set `CreationDate` when the PDF should carry the real
date.

## Assets

Images and fonts are read through an `IAssetProvider`, chosen when the template is parsed:

| Provider | Use |
| --- | --- |
| `DirectoryAssetProvider(root, baseDirectory)` | Files on disk. Paths resolve against `baseDirectory` (default: `root`) and can never leave `root`, even with `..` or absolute paths. `Load` uses the template's directory as root. |
| `InMemoryAssetProvider(assets)` | Name → bytes (generated, downloaded or cached files). Names match case-insensitively; `/` and `\` are the same. |
| `EmbeddedResourceAssetProvider(assembly, prefix)` | Embedded resources: `fonts/Lato.ttf` under prefix `MyApp.Templates` is `MyApp.Templates.fonts.Lato.ttf`. Paths with `..` are never resolved. |

For templates in `templates/` that refer to `../assets/logo.png`, use the parent as root and `templates` (relative
to the root) as base:

```csharp
var assets = new DirectoryAssetProvider("example/invoices", baseDirectory: "templates");
var template = DocumentTemplate.Load("example/invoices/templates/invoice.md", new TemplateOptions { Assets = assets });
```

An image path that is a `data:` URI with a base64 PNG or JPEG is decoded without the provider, so a record can carry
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

## Validation

```csharp
ValidationResult result = template.Validate(sampleRecords);
if (!result.IsValid) { foreach (var error in result.Errors) Console.WriteLine(error); }
```

`Validate` binds sample records without writing PDFs and reports every failing record: missing fields, values of the
wrong type for a filter, invalid blocks and missing or unsupported images. Template errors were already reported by
parsing.

## Errors

Every error is a `DocumentTemplateException` whose message names the template, the line and the record (its index
counted from 1, or `RenderSettings.RecordId`), plus the field, filter or asset path involved: a missing field
(`Field 'customer.vat' could not be resolved`), a filter on a value of the wrong type, an invalid block, a missing
image or a table row that doesn't fit on a page. Its properties carry the same information: `TemplateName`, `Line` (when known), `Record` (`null` at parse time) and
`Errors` (all messages, when there are several). A record that isn't a JSON object throws `ArgumentException`.

## Culture and Containers

Formatting filters use .NET culture data (ICU). Container images often enable invariant globalization
(`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` or `<InvariantGlobalization>true</InvariantGlobalization>`); a template
with a `culture` then fails to parse. Turn invariant globalization off and install ICU (`libicu` on Debian/Ubuntu,
`icu-libs` on Alpine) in such images. Exact glyphs can differ slightly between ICU versions (for example the space
before `%` in some cultures).

Formatted values may contain `€`, `£`, accented month names and no-break spaces; declare a TrueType font in the
template for them, because the PDF standard fonts only write ASCII.

## Dependencies

The library is managed-only (PdfPig, Apache-2.0) and has no native or HTML engine dependencies, so it runs on
Windows, Linux and macOS and in containers. Fonts are always embedded from the declared files; fonts installed on
the machine are never used.
