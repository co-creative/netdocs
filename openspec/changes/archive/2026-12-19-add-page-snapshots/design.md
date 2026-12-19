## Context

`PdfPainter` writes a `LaidOutDocument` to PDF. The same document can be written to SVG. Browsers display SVG
natively, text diffs of SVG are meaningful, and determinism makes byte comparison exact. A PDF rasteriser would be a
native or large dependency, which the project rules out.

## Goals / Non-Goals

**Goals:** a visual review of every change, page by page; exact "nothing changed"; approval as a deliberate act.

**Non-Goals:** SVG as a supported product format; pixel diffs; glyph-exact standard fonts.

## Decisions

### SVG from the layout, not from the PDF

A second painter over `LaidOutDocument` (`SvgPainter`) keeps one layout and two outputs, both from facts we own.
Converting the PDF to SVG would need a PDF interpreter.

### Text positioning

Each `TextRun` becomes one `<text x y>` with `textLength` and `lengthAdjust="spacingAndGlyphs"` set to the run's
measured width, so lines keep their width even when a viewer substitutes a font. Declared fonts are embedded (subset
TTF as base64 in `@font-face`), so they render exactly.

### Standard fonts are approximate

The bundled standard fonts are metrics only (Adobe Core 14 AFM). In SVG they map to generic families, so glyph shapes
differ from a PDF viewer's Helvetica; positions and widths stay exact through `textLength`. The review page says so.
Templates that need an exact look declare a font (as PDF/A already requires).

### Byte comparison, visual overlay

Comparison is by bytes (deterministic output). The overlay in `review.html` stacks the two SVGs with CSS
`mix-blend-mode: difference`, which the browser computes; no image processing on our side.

### Approval is explicit and local

`--approve` is the only writer of approved files, and snapshots live in the repository, so approval is a reviewed
commit. CI never approves.

## Risks / Trade-offs

- [Approved SVGs bloat the repository] → subset fonts only; one folder per example; a typical page is tens of KB.
- [People approve without looking] → the review page is the product of the command; the PR diff shows the SVG
  change too.

## Migration Plan

Additive. Snapshots for examples are added in this change.

## Open Questions

- Should snapshots also store the layout report, so a text-only change shows as a short JSON diff? Proposed: yes,
  optional `--with-report`, in a follow-up if the SVG diff proves hard to read.
