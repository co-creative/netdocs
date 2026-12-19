## 1. Format

- [x] 1.1 `checks:` front-matter parser: kinds, `name`, `when` (condition forms and `count`); errors with line and suggestion
- [x] 1.2 Field paths checked against `data:` when declared; event codes checked against the report's codes
- [x] 1.3 Language service: completions and diagnostics for `checks:`; snippets for the common checks

## 2. Evaluation

- [x] 2.1 Public `CheckReport`; `DocumentTemplate.CheckAsync` over `LayoutAsync`
- [x] 2.2 Evaluators: `pages`, `onPage`, `shown`, `noEvents`, `allFieldsShown`; `when`; tests per kind (pass, fail, skip)

## 3. CLI

- [x] 3.1 `template check` (text and JSON output, summary, exit codes)
- [x] 3.2 `template render --check`
- [x] 3.3 Checks in the invoice and letterhead examples; CI step running `template check` on every example

## 4. Docs

- [x] 4.1 `template-format.md` (Checks), `CLI.md`, `library-usage.md`, release notes
