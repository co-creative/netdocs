## 1. Public API

- [ ] 1.1 Make CLI-oriented types and parser models internal; the batch layer throws `DocumentTemplateException`; docs and package README updated
- [ ] 1.2 `RenderSettings` stores XMP immutably (clone on set and on read, or a string); test

## 2. Template semantics

- [ ] 2.1 Arrays in `::: if` (non-empty true); missing field stays an error naming the field; tests
- [ ] 2.2 `default` applies to empty strings; test
- [ ] 2.3 `\{{` and `\}}` escapes; docs; tests
- [ ] 2.4 Template-level validation once per template; test

## 3. Safety and CLI

- [ ] 3.1 Data-driven image paths confined to the asset root; CLI `--assets`; docs; tests
- [ ] 3.2 Document case-insensitive duplicate output detection (README, cli-examples)
- [ ] 3.3 Merge: inputs after `--` may start with `-`; test
- [ ] 3.4 Ctrl+C: cancellation reaches every step (merge per page) and System.CommandLine waits for cleanup; test what can be tested

## 4. Layout and examples

- [ ] 4.1 Keep headings with the next block; LayoutEngineTests
- [ ] 4.2 Fiscal example: signature block no longer overlaps the paragraph below
- [ ] 4.3 Conformance sample with a no-subsetting font (fsType 0x0100 patched in memory in `render-pdfa.cs`), validated by veraPDF in CI
