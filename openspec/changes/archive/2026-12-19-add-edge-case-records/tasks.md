## 1. Generator

- [x] 1.1 Base record from sample or minimal values; `$case` naming
- [x] 1.2 Variations per type (strings, arrays, optional, numbers, integers, dates); skip rules; deterministic order
- [x] 1.3 Public `GenerateEdgeCases`, `EdgeCaseOptions`; tests per variation and determinism

## 2. CLI

- [x] 2.1 `template cases` (`--sample`, `--many`, `--force`)
- [x] 2.2 `--cases` on `template check` and `template snapshot`; validation failures per case; tests

## 3. Examples, CI, docs

- [x] 3.1 CI runs `template check --cases` on the examples with checks; fix or record what it finds
- [x] 3.2 Docs: `CLI.md`, `template-format.md`, `reviewing.md`, release notes
