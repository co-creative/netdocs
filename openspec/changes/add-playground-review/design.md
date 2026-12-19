## Context

The playground is Blazor WebAssembly with CodeMirror editors (`wwwroot/js/editors.js`), a PDF preview and share
links that compress state into the query string. After `add-layout-report` and `add-page-snapshots`, the library can
return the layout report and SVG pages for a record, in the browser.

## Goals / Non-Goals

**Goals:** close the loop between what a person sees and the source an agent edits; no server.

**Non-Goals:** collaboration, storage, PDF annotations.

## Decisions

### SVG view next to the PDF, not instead of it

The PDF preview stays the truth (what users download). The review view uses SVG because the browser can hit-test it and
attributes can carry source; a PDF in an iframe can't do either. Both come from the same layout.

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
