## 1. Public API

- [x] 1.1 Make CLI-oriented types and parser models internal; the batch layer throws `DocumentTemplateException`; docs and package README updated
- [x] 1.2 `RenderSettings` stores XMP immutably (clone on set and on read, or a string); test

## 2. Template semantics

- [x] 2.1 Arrays in `::: if` (non-empty true); missing field stays an error naming the field; tests
- [x] 2.2 `default` applies to empty strings; test
- [x] 2.3 `\{{` and `\}}` escapes; docs; tests
- [x] 2.4 Template-level validation once per template; test
- [x] 2.5 `\\` directly before `{{` or `}}` writes one backslash and the braces keep their meaning (a literal
  backslash before a placeholder); backslashes elsewhere stay literal; tests; docs
- [x] 2.6 Invalid block attributes that don't depend on the record (e.g. `alignment=sideways`) are validated once at
  parse time, without a record label, instead of once per record; test with a multi-record batch

## 3. Safety and CLI

- [x] 3.1 Data-driven image paths confined to the asset root; CLI `--assets`; docs; tests
- [x] 3.2 Document case-insensitive duplicate output detection (README, cli-examples)
- [x] 3.3 Merge: inputs after `--` may start with `-`; test
- [ ] 3.4 Ctrl+C: cancellation reaches every step (merge per page) and System.CommandLine waits for cleanup; test what can be tested

## 4. Layout and examples

- [ ] 4.1 Keep headings with the next block; LayoutEngineTests
- [ ] 4.2 Fiscal example: signature block no longer overlaps the paragraph below
- [ ] 4.3 Conformance sample with a no-subsetting font (fsType 0x0100 patched in memory in `render-pdfa.cs`), validated by veraPDF in CI
