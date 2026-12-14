## 1. Output safety

- [x] 1.1 Commit moves without overwrite unless `--force`; test with a file created between check and commit
- [x] 1.2 Commit rolls back replaced outputs (backup then restore) and removes directories it created; test a failing move
- [x] 1.3 Cancellation: CLI actions take the token, render and split honour it, temp files removed; test
- [x] 1.4 OS-independent output-name sanitising (Windows-invalid characters, reserved names, trailing dots/spaces) in batch names and split suffixes
- [x] 1.5 README: describe the commit guarantees exactly

## 2. Templating

- [x] 2.1 `record.` resolves against the record only; test inside a `rowsFrom` table
- [x] 2.2 Date filter: offset specifiers (`z`, `K`) need a value with an offset, else an error; test
- [x] 2.3 Every public error is a `DocumentTemplateException` (non-object record, empty template, record serialisation, renderer exceptions); tests
- [x] 2.4 Malformed placeholders (a leftover `{{` or `}}`) are parse errors with the line; test
- [x] 2.5 Nesting depth limit for blocks; test

## 3. Rendering

- [x] 3.1 PNG: pixel-count limit, inflate stops at the expected size, data length checked before allocating; tests with hostile headers
- [x] 3.2 Validation rejects 4-component (CMYK) JPEGs under a conformance level; test
- [x] 3.3 Page number reserves the height of all its lines; test
- [x] 3.4 A text line taller than the content area is an error, like images and rows; test
- [x] 3.5 XMP text drops unpaired surrogates; test

## 4. Hygiene

- [x] 4.1 Tests: no `C:\` paths (`PathValidatorTests`)
- [x] 4.2 `PageRangeParser` parses with the invariant culture; tests for `1-2-3`, `+3`, non-numbers; split `--suffixes` CLI tests
- [x] 4.3 CI: actions pinned by commit SHA, veraPDF image by digest
- [x] 4.4 `openspec/config.yaml`: current stack; archive `document-generation-api`
- [x] 4.5 Docs: split/merge options (`--ranges` syntax, `--suffixes`, default names)

## Owner decisions (not done here)

- Make CLI-oriented public types internal (`TemplateRenderService`, `RenderOptions`, `ITemplateFileSystem`, `Document*Spec`): breaking.
- `::: if` on a missing path or an empty array evaluating to false; `default` applying to empty strings.
- Case-sensitive duplicate output detection on Linux.
- Confine image paths that come from record data to an asset root in the CLI.
- Keep-with-next for headings.

## Notes

- 2.3: left unwrapped on purpose: `ArgumentNullException` for null arguments, `OperationCanceledException`, and
  the file errors of reading the template itself (`Load`/`LoadAsync`/`FromResource`). `TemplateRenderService`
  (CLI batch layer) still turns template errors into `InvalidOperationException` and throws `ArgumentException`
  for a non-array payload or a non-object record; it is one of the CLI-oriented public types under owner decisions.
- 3.5: tested on `XmpMetadataWriter` directly. A render with an anonymous-object record whose value held lone
  surrogates didn't reproduce it: the record's JSON serialisation had already replaced them with U+FFFD. A title
  from the template text itself (a string passed to `Parse`) can still hold one.
