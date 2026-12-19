## 1. Source tracking

- [x] 1.1 Line on `DocumentBlockSpec`, set by the binder from the template nodes' lines (spans don't need one: a
  run's block gives its line) (tests for each block kind, inside `:::if` and list items)
- [x] 1.2 Placeholder ranges and data paths recorded where placeholders are bound (`BindSpans`; placeholders survive
  Markdown as spans of their own, so no offset map through the parser is needed), with indexes in `rowsFrom` (the
  only loop)
- [x] 1.3 `SourceSegment`s on spans, `StyledText`, line segments and `TextRun` (split across lines); line on `LayoutBlock` and `LaidOutItem`; tests (escapes, entities, emphasis or line breaks inside a value)
- [x] 1.4 Every example renders byte-identical PDFs before and after (test: with and without the report in
  `LayoutReportTests`; hashes of every example compared before and after the change by hand)

## 2. Events

- [x] 2.1 `OVERFLOW` and broken words in `TextLayouter`; image wider than its box (a positioned image past the page
  edge: a flow image is scaled to its box)
- [x] 2.2 `PAGE_BREAK` with cause, `HEADER_REPEATED`, keep-with-next in `LayoutEngine`
- [ ] 2.3 `WIDOW`, `ORPHAN`, `FONT_FALLBACK`; tests per event. `WIDOW` and `ORPHAN` are done and tested.
  `FONT_FALLBACK` is open: a font name that is neither declared nor standard is a validation error before layout,
  so the event can't occur. The type is in the model and the JSON vocabulary; the spec's definition needs a
  decision (drop it, or define a fallback that exists).

## 3. Report

- [x] 3.1 Public `LayoutReport` model; `DocumentTemplate.LayoutAsync`; `RenderSettings.IncludeLayoutReport` (with
  `DocumentTemplate.RenderDocument` returning `RenderedDocument`)
- [x] 3.2 JSON writer (fixed order, two-decimal points, `reportVersion: 1`); determinism test
- [x] 3.3 Test: report text per page equals PdfPig's text per page for every example (the same characters, and every
  run found on its page); no example has `OVERFLOW`

## 4. CLI and docs

- [x] 4.1 `template render --report` (file or directory, `--force` rule); `template layout`
- [x] 4.2 Docs: `layout-report.md` (format, events), `CLI.md`, `library-usage.md`, `docs/site.json`, release notes
