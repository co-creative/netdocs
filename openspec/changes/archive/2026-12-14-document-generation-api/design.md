## Context

See proposal.md. Today `TemplateRenderService` takes the template text plus a JSON array and writes files through
`ITemplateFileSystem`; `MarkdownTemplateDocumentCompiler` is already immutable after construction, so a parsed
template can be shared. Placeholders are `{{ path }}` resolved case-insensitively against the record, with a local
row scope inside tables.

## Goals / Non-Goals

**Goals:** a small public API that an application can use without the CLI's file conventions; formatting that
covers amounts, numbers, percentages and dates; the CLI as a thin client of the same API.

**Non-Goals:** dependency-injection extensions, a template cache, a fluent C# document builder.

## Decisions

### D1. API shape
```csharp
var template = DocumentTemplate.Parse(markdown, new TemplateOptions { Name = "quote.md", Assets = assets });
// or DocumentTemplate.Load("templates/quote.md") / DocumentTemplate.FromResource(typeof(App).Assembly, "Quote.md")

byte[] pdf = template.Render(record, settings);                       // record: JsonElement or any object
await template.RenderAsync(record, stream, settings, cancellationToken);
ValidationResult result = template.Validate(sampleRecords);
```
`RenderSettings` holds `Culture`, `CreationDate` and (from `pdfa-attachments`) conformance and attachments.
`TemplateRenderService` (batch, file output, name patterns, `--force`) stays as the CLI-oriented layer on top.
- *Alternative:* extend `TemplateRenderService` with stream overloads. Rejected: it mixes file planning with
  rendering, and its options record would keep growing.

### D2. Asset providers
`IAssetProvider { bool TryOpen(string path, out Stream stream); }` with `DirectoryAssetProvider` (default: the
template's directory, paths can't escape it), `InMemoryAssetProvider` (name → bytes) and
`EmbeddedResourceAssetProvider` (assembly + namespace prefix). `data:image/png;base64,…` and
`data:image/jpeg;base64,…` are decoded before the provider is consulted. `ITemplateFileSystem` remains only for the
CLI's output side.

### D3. Filters
Parsed at template parse time into a small pipeline per placeholder (`{{ path | filter:arg }}`, one filter per
placeholder for now). Implemented with .NET formatting: `number` → `N{decimals}`, `currency` → `C` with the ISO
code's symbol for the culture, `percent` → `P{decimals}` (value 0.21 → "21 %"), `date` → `DateTime`/`DateOnly`
parsed from ISO-8601 strings with the given format or `d`. Numbers come from JSON as `decimal` to avoid binary
rounding. Unknown filters fail at parse time; wrong value types fail at render time with field and line.
- *Alternative:* adopt a template engine (Scriban, Fluid). Rejected: the project moved away from Scriban; filters
  are the only missing piece and stay small.

### D4. Records as objects
Objects are serialised once per render with `JsonSerializerOptions(JsonSerializerDefaults.Web)` (camelCase); lookup
stays case-insensitive, so PascalCase JSON also works. Callers that care about allocation pass `JsonElement`.

### D5. Packaging
`Net.Code.Pdf.Templating` gets `IsPackable`, `PackageId` (current name), `Description`, package README and
`VersionPrefix 0.1.0` + `VersionSuffix preview.1` in `Directory.Build.props`. CI runs `dotnet pack` and uploads the
artifact; no publish step until the owner decides name and feed.

## Risks / Trade-offs

- [Public API locks in names] → ship as `-preview` until a second consumer has used it.
- [Culture data differs between ICU versions (e.g. the space before `%`)] → tests assert with the culture's own
  `NumberFormatInfo` where exact glyphs vary; containers must not run in invariant-globalization mode when culture
  formatting is used (documented).
- [Base64 images in data bloat records] → documented as a convenience; providers remain the efficient path.

## Migration Plan

Additive. The CLI switches to the new API in the same change; its behaviour and tests stay unchanged.

## Implementation Notes

- **API additions.** `RenderSettings.RecordId` names the record in error messages instead of its index (the spec's
  "caller-supplied identifier"). `DocumentTemplate.LoadAsync` reads the file asynchronously. `Validate(null)`
  returns success (parsing already checked the template). `DocumentTemplateException` carries `TemplateName`,
  `Line`, `Record` and `Errors`; the CLI wraps it in an `InvalidOperationException` so its messages and exit codes
  stay as before.
- **Render then write.** `RenderAsync` renders into memory and writes the finished PDF to the caller's stream, so a
  failed or cancelled render writes nothing; the stream is never closed.
- **Parse-time work.** Fonts are read through the provider and checked once at parse time and kept in memory for
  every render; images are read per render (they may come from the record).
- **Default asset providers.** `Parse` has no assets (`InMemoryAssetProvider.Empty`; `data:` URIs still work),
  `Load` uses a `DirectoryAssetProvider` rooted at the template's directory, and `FromResource` uses the embedded
  resources next to the template (the resource name without its last two segments is the prefix). The CLI keeps an
  unconfined file-system provider relative to the template, because existing templates use `../assets/...` and
  absolute paths and the CLI user owns those files; applications get the confined provider. A
  `DirectoryAssetProvider` takes a root and an optional base inside it, so `../assets` stays possible while
  nothing outside the root is read.
- **Filters.** `default` applies to a missing or `null` value, not to an empty string (the spec says "null or
  absent"). `number` without decimals keeps the value's own scale (`3` stays `3`, `19.50` stays `19.50`).
  `currency` uses the culture's own symbol when the culture's region uses that currency, else the symbol and
  decimals of a culture that does (the currency's own country first, then the same language), else the ISO code.
  `date` accepts ISO dates and date-times; a value with an offset or `Z` is printed as written, never converted to
  the machine's time zone. Numbers in JSON strings are accepted for numeric filters.
- **Spaces.** ICU uses a narrow no-break space in some cultures (fr-BE digit grouping); many fonts lack it, so it is
  written as a no-break space. With a standard font (ASCII only) no-break spaces are written as plain spaces.
- **Page numbering.** `theme.pageNumberText: ""` hides the page number line; the text is checked like other theme
  texts (ASCII for standard fonts).
- **Packaging.** Only `Net.Code.Pdf.Templating` is packable (the CLI sets `IsPackable=false`). The package has XML
  documentation (`CS1591` suppressed until every public member is documented) but no licence expression, because
  the repository has no licence file yet; that is an owner decision together with the package name and feed. CI
  uploads the `.nupkg` as the `nupkg` workflow artifact.
- **Example.** The invoice example is now Dutch (Belgium): it embeds a copy of Lato (OFL, with `OFL.txt`) for the
  euro sign, its data carries `amount` per line and a `totals` array (the caller computes them), and `taxRate` is a
  fraction (`0.21`) for the `percent` filter.