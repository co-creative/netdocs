## Context

The playground is Blazor WebAssembly with CodeMirror editors (`wwwroot/js/editors.js`), a PDF preview and share
links that compress state into the query string. After `add-layout-report` and `add-page-snapshots`, the library can
return the layout report and SVG pages for a record, in the browser.

## Goals / Non-Goals

**Goals:** close the loop between what a person sees and the source an agent edits; no server.

**Non-Goals:** collaboration, storage, PDF annotations.

## Decisions

### SVG as the live preview, PDF on demand

The SVG painter and the PDF painter draw the same `LaidOutDocument`, so line breaks, page breaks and positions can't
differ. What differs is drawing only: declared fonts are the same embedded glyphs; standard fonts (metrics only, no
glyph data) are drawn by a browser substitute, kept at their exact width by `textLength`, hence the note. The SVG path
skips the PDF writer (object graph, xref, compression) and the viewer reload, and the browser can hit-test it and
carry source in attributes, which a PDF in an iframe can't. The PDF stays the product: the PDF tab and Download render
it from the same input, and a test checks page count and text per page are equal for every sample.

### Fonts once per document

Snapshots need self-contained pages; the preview doesn't. The painter gets an option to write the `@font-face` rules
once (a `<style>` the playground puts in the page) and pages that reference them, so a keystroke doesn't re-encode
font data. The font subset can grow as text changes; the playground replaces the style only when it changed.

### Source in attributes, only for review

`data-line`/`data-path` on `<text>` make hit testing a DOM lookup. They are behind an option so approved snapshots
stay small and stable.

### Comments as data with source attached

At the moment of pinning, the comment captures the lines and paths inside its box, so the hand-off still points at the
right place after the user keeps editing. `reviewVersion` keeps the JSON stable for tools that read it later.

### Share link size

Comments are short text; they go through the same compression as template and data. Links get longer; the existing
limit and message apply.

## Risks / Trade-offs

- [Hit testing on overlapping items] → topmost text wins; boxes select everything inside.
- [Standard-font look differs in SVG] → same note as `add-page-snapshots`; positions are exact.

## Migration Plan

Additive.

## Open Questions

- Should `netpdf mcp` get a `review` resource that reads `review.json`? Proposed: yes, small follow-up in
  `add-agent-tools` once both exist.
