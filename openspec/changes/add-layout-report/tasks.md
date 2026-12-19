## 1. Source tracking

- [ ] 1.1 Line on `DocumentBlockSpec` and spans, set by `MarkdownBodyCompiler` (tests for each block kind, inside `:::if` and list items)
- [ ] 1.2 Placeholder ranges and data paths recorded at substitution, with indexes in `rowsFrom` and list loops; offset map into the Markdown parser's inline offsets
- [ ] 1.3 `SourceSegment`s on spans, `StyledText`, line segments and `TextRun` (split across lines); line on `LayoutBlock` and `LaidOutItem`; tests (escapes, entities, emphasis or line breaks inside a value)
- [ ] 1.4 Every example renders byte-identical PDFs before and after (test)

## 2. Events

- [ ] 2.1 `OVERFLOW` and broken words in `TextLayouter`; image wider than its box
- [ ] 2.2 `PAGE_BREAK` with cause, `HEADER_REPEATED`, keep-with-next in `LayoutEngine`
- [ ] 2.3 `WIDOW`, `ORPHAN`, `FONT_FALLBACK`; tests per event

## 3. Report

- [ ] 3.1 Public `LayoutReport` model; `DocumentTemplate.LayoutAsync`; `RenderSettings.IncludeLayoutReport`
- [ ] 3.2 JSON writer (fixed order, two-decimal points, `reportVersion: 1`); determinism test
- [ ] 3.3 Test: report text per page equals PdfPig's text per page for every example; no example has `OVERFLOW`

## 4. CLI and docs

- [ ] 4.1 `template render --report` (file or directory, `--force` rule); `template layout`
- [ ] 4.2 Docs: `layout-report.md` (format, events), `CLI.md`, `library-usage.md`, `docs/site.json`, release notes
