## Why

To check a rendered PDF today, an agent or a person has to look at it. An agent can't do that reliably, and a person
misses details: a name that overflows its column on page 3 of record 17, a heading left alone at the bottom of a
page. The layout engine already knows every one of these facts, but it throws them away after
painting. It also doesn't keep where content came from: layout blocks don't carry the template line or the data path
they were built from, so no message can point back to the source.

This change keeps those facts and writes them out as a **layout report**: a structured description of the laid-out
pages that agents read instead of pixels, and that later changes build on (`add-template-checks`,
`add-page-snapshots`, `add-playground-review`).

## What Changes

- **Source tracking:** every template block keeps its template line. Every laid-out item keeps the line of its block,
  and every text run keeps **source segments**: character ranges of the run that came from a placeholder, each with
  the data path it was bound from (`lines[3].description`). Runs are not split for this, so the PDF is unchanged.
- **Layout report:** a JSON document per rendered record with the page size, and per page the blocks with their kind,
  box (x, y, width, height in points), template line, data paths and text. It also lists **layout events**: overflow
  (text or an image wider than its box, a word broken because it didn't fit), page breaks with their cause, a table
  header repeated, a heading kept with its next block, and a widow or orphan line. (A font name that is neither
  declared nor a standard font is a validation error before layout, so it is no event.)
- **Library:** `DocumentTemplate.LayoutAsync(record, ...)` returns a `LayoutReport` without writing a PDF;
  `RenderSettings.IncludeLayoutReport` returns it next to the PDF bytes. The report's JSON form is stable and
  versioned (`"reportVersion": 1`).
- **CLI:** `template render --report <file|dir>` writes one report per output file (`<name>.layout.json`); new
  `template layout --template <t> --data <d> [--index <n>]` prints the report to stdout without writing a PDF.

**CLI surface:** one new command, one new option; nothing removed. **Template format:** unchanged. The PDF bytes are
unchanged (the report is a separate output, so determinism holds).

**Non-goals:** checks on the report (that is `add-template-checks`); images of pages (`add-page-snapshots`); a report
for split and merge; reading layout back from an existing PDF.

## Capabilities

### New Capabilities

- `layout-report`: source tracking from template line and data path to laid-out items, the layout report and its
  JSON form, in the library and the CLI.

### Modified Capabilities

(none)

## Impact

- `Net.Code.Pdf.Templating`: a `Line` on `DocumentBlockSpec` (set by the binder), source segments recorded where
  placeholders are bound (they survive Markdown parsing as spans of their own) and carried on spans, `StyledText`,
  line segments and `TextRun`, a line on `LayoutBlock` and `LaidOutItem`, block parts and layout events collected in
  `LayoutEngine` (overflow marks from `TextLayouter`), a public `LayoutReport` model, `RenderedDocument`, and its JSON
  writer (`System.Text.Json`, already in the BCL).
- `Net.Code.Pdf`: `template render --report`, `template layout`.
- Docs: `CLI.md`, `docs/templating/library-usage.md`, a new `docs/templating/layout-report.md` (the JSON format),
  release notes.
- No new dependencies. Small cost per item (two fields); the report is only built when asked for.

## Order

This change comes first. `add-template-checks`, `add-page-snapshots`, `add-agent-tools` and `add-playground-review`
build on it.
