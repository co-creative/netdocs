## Context

The pipeline is Markdown → `DocumentTemplateSpec` (blocks, spans) → layout blocks (`LayoutBlocks.cs`) →
`LaidOutDocument` (pages of `TextRun`, `LinkItem`, `ImageItem`, `LineItem`, `RectangleItem`) → `PdfPainter`. Errors
already name template lines (the binder keeps a list of block lines next to the blocks), but the block specs and
layout blocks don't keep them (`DocumentBlockSpec` has no line), and placeholders are resolved to plain text before
layout, so the data path is lost too.

How placeholders are bound (checked in the code): the placeholder layer (`MdPlaceholders`) replaces every
placeholder with one private-use character before Markdown is parsed and puts the source back afterwards, so a
placeholder reaches the template as a span of its own (`TemplateSpan` of kind `Placeholder`). The template is parsed
once; per record, `MarkdownTemplateDocumentCompiler.BindSpans` binds each placeholder span and merges neighbouring
pieces of the same style into one `DocumentSpanSpec`. So `Dear {{ customer.name }},` reaches layout as one span and
one `TextRun`, and the binder knows exactly which characters of a span each placeholder produced.

## Goals / Non-Goals

**Goals:** keep source (line, data path) through layout; a report that matches the painted layout exactly; events for
the problems people find by eye; a stable JSON form agents can rely on.

**Non-Goals:** checks and thresholds on the report (`add-template-checks`); page images; a public API to modify
layout.

## Decisions

### Line on blocks, segments in runs

The block's template line is a plain field on block specs, `LayoutBlock` and `LaidOutItem`. Data paths are finer:
placeholders are replaced **before** Markdown is parsed (`markdown-templates`, "Placeholders before Markdown"), so
`Dear {{ customer.name }},` reaches layout as one span and one `TextRun`. Splitting runs at placeholder boundaries
would change the content streams. Instead each run carries `SourceSegment(Offset, Length, DataPath)` values: ranges
of its text that came from a placeholder. Alternative considered: a side table from item index to source. Rejected:
indexes shift as layout splits blocks over pages.

### From binding to segments

Segments come straight from binding; no offset map through the Markdown parser is needed. When `BindSpans` binds a
placeholder span, the whole bound value is one segment with the path the placeholder resolved
(`lines[2].description`: the record's own JSON names, `.` for members and `[n]` for indexes, scoped as binding scopes
it: `record.` the record, else the row's item, then the record). A `:::table rowsFrom` row carries its item's path
(`lines[2]`) in the binding context. When pieces merge into one span, the segments of the later piece shift by the
length before it. A value is never Markdown, so an `*` in a name stays text inside its segment; Markdown around a
placeholder (emphasis, escapes, entities) only changes the fixed text and the span the value lands in.

`LayoutBlockMapper` copies the segments onto `StyledText`, and `TextLayouter` keeps them in step with every change
it makes to the text (line ends and tabs normalised, words split at spaces, soft hyphens removed, a hyphen added at
a break, a word broken at a character, pieces joined into runs); a segment split over two lines becomes two
segments, and neighbouring segments with the same path merge. `TextSegment` and `TextRun` carry them to the report.
Code blocks carry the segments of their bound text through `BreakCodeLines` (tabs expanded take the tab's path).

### Events where the decision is made

`TextLayouter` marks a line that ends in a broken word, or is wider than its width, on the `TextLine` it returns
(it also runs to measure, for keep-with-next and table starts, so it can't report events itself without reporting
them twice); `LayoutEngine` turns the marks into `OVERFLOW` events where it places the lines, with the line's or the
cell's box, and reports page breaks with their cause, repeated headers, keep-with-next, widows and orphans when it
places blocks. Events are collected while placing, never by re-analysing the output.

`FONT_FALLBACK` (a font name neither declared nor standard) can't happen today: such a name is a validation error
(`DocumentTemplateSpecValidator`, `DocumentResources`) before layout. The event type exists so the JSON vocabulary is
stable; it is never emitted until a font fallback exists.

### Blocks in the layout

`LaidOutDocument` is flat items. `LayoutEngine` records, as it places them, each block's part on each page
(`PlacedBlock`: kind, line, box, the items it placed, and the table row) on `LaidOutPage.Blocks`, and the events on
`LaidOutDocument.Events`; every `LaidOutItem` gets its block's `Line`. A table gives a `table` part per page and a
`tableRow` part per row (the header row again on every page). Bands (header, footer) are placed last. The painter
ignores all of it. The report (`LayoutReportBuilder`) reads these parts; it never re-derives blocks from items.

### Library API

`Render` returns `byte[]`, so `RenderSettings.IncludeLayoutReport` needs a result type: `RenderDocument` returns a
`RenderedDocument` (`Pdf`, `LayoutReport`), the report only when the flag is set. `LayoutAsync` returns the report
without painting.

### The report is a public model, the JSON is the contract

`LayoutReport` (pages, blocks, events) is a public immutable record set in `Abstractions/`; the JSON writer is
hand-written over `Utf8JsonWriter` with a fixed property order (no reflection, works in WebAssembly, trims well).
`reportVersion` rises on any breaking change of the JSON.

### Not in the PDF

The report is never embedded in the PDF. This keeps PDF bytes unchanged and avoids a cost for callers who don't ask.

## Risks / Trade-offs

- [Memory per item] Two extra fields on every laid-out item → small; strings are shared with the spec.
- [Offset tracking through Markdown parsing is the hard part] → it is task 1 with its own tests (escapes, entities,
  emphasis inside a value, line breaks inside a value) before anything builds on it.
- [Report drifts from painting] → it is built from the same `LaidOutDocument` the painter reads; a test compares
  report text with PdfPig's text per page for every example.
- [Event definitions argued about] (what is a widow) → define each event in `layout-report.md` with a test; the
  layout behaviour itself doesn't change.

## Migration Plan

Additive. No template or output changes.

## Open Questions

- Should the report also list unused data fields (present in the record, never bound)? Useful for agents; it belongs
  more to `add-template-checks`. Proposed: there.
