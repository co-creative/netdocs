## 1. Generator

- [ ] 1.1 Base record from sample or minimal values; `$case` naming
- [ ] 1.2 Variations per type (strings, arrays, optional, numbers, integers, dates); skip rules; deterministic order
- [ ] 1.3 Public `GenerateEdgeCases`, `EdgeCaseOptions`; tests per variation and determinism

## 2. CLI

- [ ] 2.1 `template cases` (`--sample`, `--many`, `--force`)
- [ ] 2.2 `--cases` on `template check` and `template snapshot`; validation failures per case; tests

## 3. Examples, CI, docs

- [ ] 3.1 CI runs `template check --cases` on the examples with checks; fix or record what it finds
- [ ] 3.2 Docs: `CLI.md`, `template-format.md`, `reviewing.md`, release notes
