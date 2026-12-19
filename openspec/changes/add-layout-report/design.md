## Context

The pipeline is Markdown → `DocumentTemplateSpec` (blocks, spans) → layout blocks (`LayoutBlocks.cs`) →
`LaidOutDocument` (pages of `TextRun`, `LinkItem`, `ImageItem`, `LineItem`, `RectangleItem`) → `PdfPainter`. Errors
already name template lines, but the block specs and layout blocks don't keep them (`DocumentBlockSpec` has no
line), and placeholders are resolved to plain text before layout, so the data path is lost too.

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

### From substitution to segments

Substitution records, per placeholder, the range it produced in the substituted text and the path it walked
(`lines[2].description`, the record's JSON names, `.` for members and `[n]` for indexes, as in
`template-data-schema`'s diagnostics). The Markdown parser keeps source offsets on inline nodes; when the compiler
builds spans it intersects their offsets with the placeholder ranges, and `TextLayouter` carries the segments through
line breaking (a segment split over two lines becomes two segments). A placeholder whose value Markdown turns into
syntax (an `*` in a name) keeps the range of the text that remains.

### Events where the decision is made

`TextLayouter` reports overflow and broken words when it measures a line; `LayoutEngine` reports page breaks with
their cause, repeated headers, keep-with-next, widows and orphans when it places blocks. Events are collected in a
list passed in, never by re-analysing the output.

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
