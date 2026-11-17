## Why

The templating library only works the way the CLI uses it: template and assets on disk, JSON arrays in, PDF files
out. Applications that generate documents in-process (quotes, invoices, letters in a web app or a container) need to
render one record to a stream or byte array, supply images and fonts from memory (an embedded resource, a per-record
QR code), and print numbers, amounts and dates in the reader's language. Values are printed raw today (`19.00`,
`2026-02-10`), so data has to be preformatted by the caller.

Depends on `pdfpig-layout-engine` (embedded fonts, platform independence, determinism).

## What Changes

- A public, documented library API: parse a template once (from a string, file or embedded resource), then render
  any number of records, each to a `byte[]` or a `Stream`, synchronously or async with a `CancellationToken`. A
  record is a `JsonElement` or any object serialised with System.Text.Json. Parsed templates are immutable and
  thread-safe.
- Assets (images, fonts) come from an asset provider: the template's directory (default), an in-memory set, or
  embedded resources. Image paths may also be `data:` URIs (PNG/JPEG, base64), so a record can carry its own image.
- Value formatting in placeholders: `{{ value | number:2 }}`, `{{ value | currency:EUR }}`, `{{ value | percent }}`,
  `{{ value | date:dd/MM/yyyy }}`, `{{ value | default:"-" }}`, using a culture from front matter (`culture: nl-BE`)
  that render settings can override.
- Table options: `header=false` (no header row), `borders=grid|rows|none`; these cover totals and summary blocks.
- `theme.pageNumberText` (default `"{page} / {pages}"`) for the footer's page numbering, so it can be translated.
- `Net.Code.Pdf.Templating` becomes packable (package metadata, README, SemVer `-preview`); CI packs it. Where it is
  published and under which name stays an owner decision (see AGENTS.md, "Pending onboarding").
- The CLI keeps its commands and options; it uses the new API internally. Templates gain the new syntax; existing
  templates keep working (**not breaking**).

## Non-goals

- Business calculations (totals, VAT breakdowns): the caller supplies them in the data.
- General expressions, loops outside tables, inline styling, HTML input.
- Publishing the package (owner decision).

## Capabilities

### New Capabilities

- `document-generation`: the library contract for in-process rendering: template sources, record input, output
  targets, asset providers, settings, thread safety, errors.
- `template-formatting`: placeholder formatting with culture, table header/border options and translatable page
  numbering in the template format.

### Modified Capabilities

(none yet; `pdf-rendering` from `pdfpig-layout-engine` is used, not changed)

## Impact

- Code: new public API in `Net.Code.Pdf.Templating` (template, settings, asset providers); compiler gains the
  filter pipeline; parser gains table options and `culture`; CLI switches to the API.
- Docs: `docs/templating/template-format.md` (filters, culture, table options, page numbering), a new
  `docs/templating/library-usage.md`, package README.
- CI: `dotnet pack` artifact.
