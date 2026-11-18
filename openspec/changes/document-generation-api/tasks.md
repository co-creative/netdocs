## 1. Public API

- [x] 1.1 `DocumentTemplate` with `Parse`, `Load`, `FromResource`; `TemplateOptions`; `RenderSettings` (culture, creation date)
- [x] 1.2 `Render(record) -> byte[]` and `RenderAsync(record, Stream, CancellationToken)`; caller's stream stays open
- [x] 1.3 Records as `JsonElement` or objects (System.Text.Json web defaults)
- [x] 1.4 Errors carry template name, line and record index; tests per error kind
- [x] 1.5 Concurrency test: one template, parallel renders

## 2. Assets

- [x] 2.1 `IAssetProvider` with directory (no path escape), in-memory and embedded-resource providers
- [x] 2.2 `data:` URI images (PNG/JPEG); route image and font loading through the provider
- [x] 2.3 Tests: image from a record, fonts from embedded resources, missing asset error

## 3. Template format

- [x] 3.1 Filter syntax and parse-time validation; `number`, `currency`, `percent`, `date`, `default`
- [x] 3.2 Front-matter `culture`; settings override; invariant default keeps existing output
- [x] 3.3 Table options `header=false`, `borders=grid|rows|none` in parser, model, validator and layout
- [x] 3.4 `theme.pageNumberText` with `{page}` and `{pages}`
- [x] 3.5 Tests for every scenario in `specs/template-formatting/spec.md` (nl-BE, fr-BE, en-GB)

## 4. CLI, packaging, docs

- [x] 4.1 CLI `template render/validate` on top of `DocumentTemplate`; existing CLI tests unchanged and green
- [x] 4.2 Package metadata, README, `-preview` version; `dotnet pack` artifact in CI
- [x] 4.3 `docs/templating/library-usage.md`; update `template-format.md`; extend the invoice example with formatting, a totals table and Dutch page numbering
- [ ] 4.4 `openspec validate document-generation-api`; archive after merge

## Notes

- Tests: `DocumentTemplateTests` (API, records, output, cancellation, concurrency, errors), `AssetProviderTests`
  (providers, `data:` URIs, missing assets), `TemplateFormattingTests` (every scenario of
  `specs/template-formatting/spec.md` in nl-BE, fr-BE and en-GB) and `TemplateRenderingIntegrationTests` (the
  invoice example, and the library API rendering the same bytes as the CLI).
- 4.1: `CommandLineTests` are unchanged and green; `TemplateRenderService` binds and renders through
  `DocumentTemplate`.
- 4.2: `0.1.0-preview.1`; no licence expression (no licence file in the repository) and no publish step: owner
  decisions (see design.md, Implementation Notes).
- 4.4: `openspec validate document-generation-api --strict` passes; archiving waits for the merge.
- Review fix: the `currency` filter's process-wide cache is keyed on the culture's name, so it no longer stores
  anything read from the culture's `NumberFormat` (symbol and decimals of the culture's own currency are read at
  format time). A customised culture passed in `RenderSettings.Culture` no longer leaks into later renders with
  the stock culture of the same name (`TemplateFormattingTests.Currency_WithACustomisedCulture_...`).
