## 1. Public API

- [ ] 1.1 `DocumentTemplate` with `Parse`, `Load`, `FromResource`; `TemplateOptions`; `RenderSettings` (culture, creation date)
- [ ] 1.2 `Render(record) -> byte[]` and `RenderAsync(record, Stream, CancellationToken)`; caller's stream stays open
- [ ] 1.3 Records as `JsonElement` or objects (System.Text.Json web defaults)
- [ ] 1.4 Errors carry template name, line and record index; tests per error kind
- [ ] 1.5 Concurrency test: one template, parallel renders

## 2. Assets

- [ ] 2.1 `IAssetProvider` with directory (no path escape), in-memory and embedded-resource providers
- [ ] 2.2 `data:` URI images (PNG/JPEG); route image and font loading through the provider
- [ ] 2.3 Tests: image from a record, fonts from embedded resources, missing asset error

## 3. Template format

- [ ] 3.1 Filter syntax and parse-time validation; `number`, `currency`, `percent`, `date`, `default`
- [ ] 3.2 Front-matter `culture`; settings override; invariant default keeps existing output
- [ ] 3.3 Table options `header=false`, `borders=grid|rows|none` in parser, model, validator and layout
- [ ] 3.4 `theme.pageNumberText` with `{page}` and `{pages}`
- [ ] 3.5 Tests for every scenario in `specs/template-formatting/spec.md` (nl-BE, fr-BE, en-GB)

## 4. CLI, packaging, docs

- [ ] 4.1 CLI `template render/validate` on top of `DocumentTemplate`; existing CLI tests unchanged and green
- [ ] 4.2 Package metadata, README, `-preview` version; `dotnet pack` artifact in CI
- [ ] 4.3 `docs/templating/library-usage.md`; update `template-format.md`; extend the invoice example with formatting, a totals table and Dutch page numbering
- [ ] 4.4 `openspec validate document-generation-api`; archive after merge
