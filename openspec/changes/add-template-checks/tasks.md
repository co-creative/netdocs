## 1. Format

- [ ] 1.1 `checks:` front-matter parser: kinds, `name`, `when` (condition forms and `count`); errors with line and suggestion
- [ ] 1.2 Field paths checked against `data:` when declared; event codes checked against the report's codes
- [ ] 1.3 Language service: completions and diagnostics for `checks:`; snippets for the common checks

## 2. Evaluation

- [ ] 2.1 Public `CheckReport`; `DocumentTemplate.CheckAsync` over `LayoutAsync`
- [ ] 2.2 Evaluators: `pages`, `onPage`, `shown`, `noEvents`, `allFieldsShown`; `when`; tests per kind (pass, fail, skip)

## 3. CLI

- [ ] 3.1 `template check` (text and JSON output, summary, exit codes)
- [ ] 3.2 `template render --check`
- [ ] 3.3 Checks in the invoice and letterhead examples; CI step running `template check` on every example

## 4. Docs

- [ ] 4.1 `template-format.md` (Checks), `CLI.md`, `library-usage.md`, release notes
