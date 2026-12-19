## Context

`MarkdownBodyCompiler` knows each block's kind; layout blocks keep a reduced kind (`TextBlock`, `TableBlock`, ...);
`PdfPainter` writes content streams with our own writer. PDF/A-2b/3b output (XMP, output intent) exists and is
validated by veraPDF in CI. Standard fonts are not embedded.

## Goals / Non-Goals

**Goals:** a correct structure tree from what the template already says; PDF/UA-1 that veraPDF accepts; no change
for untagged output.

**Non-Goals:** default tagging, PDF/UA-2, tagging inside SVG figures.

## Decisions

### Role on the layout block, structure built by the painter

Each layout block gets a `StructureRole` (and table cells a header flag). The painter opens a structure element per
block, wraps its runs in `BDC /<role> <</MCID n>> ... EMC`, and builds the parent tree per page. Blocks split over
pages produce several marked-content sequences under one element. Alternative: build the tree in the layout engine.
Rejected: MCIDs are a PDF concept; layout stays PDF-free (and is reused by the SVG painter).

### Opt-in first

`tagged` is opt-in so existing outputs stay byte-identical and the tests that pin bytes don't move. Making it the
default is a later change once the examples and veraPDF have run on it for a while.

### Empty alt means decorative

Markdown has no separate "decorative" marker; `alt=""` meaning decorative is the HTML convention authors know. Under
PDF/UA a warning lists each one, so a forgotten alt text is still seen in review; CI can fail on it with
`validate --warnings-as-errors`.

### PDF/UA needs declared fonts

As with PDF/A, standard fonts are not embedded and so not allowed; the error says so and points at `fonts:`.

## Risks / Trade-offs

- [Reading order differs from visual order in frames/columns] → reading order is the template's block order, which
  is the author's order; stated in the docs.
- [veraPDF UA profile strictness] → the sample is added first, with CI, and failures drive the implementation.

## Migration Plan

Additive and opt-in.

## Open Questions

- Should `tagged: true` become the default with PDF/A? Proposed: decide after one release with it opt-in.
