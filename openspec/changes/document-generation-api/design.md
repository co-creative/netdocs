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
