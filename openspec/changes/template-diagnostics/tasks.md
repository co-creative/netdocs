## 1. Warnings in the library

- [x] 1.1 `TemplateWarning` (code, line, message) and `DocumentTemplate.Warnings`; collected in the compiler walk
- [x] 1.2 `IsSetext` on headings in the block parser; `SETEXT_HEADING`, `ORDERED_LIST_START`, `INDENTED_CODE` with tests (including inside quotes, items and `:::if`)
- [x] 1.3 `UNDEFINED_REFERENCE` from the inline parser (not for brackets holding a placeholder); tests
- [x] 1.4 `COLLAPSED_BLANK_LINES` from `markdown-line-layout`'s blank-line counts (apply that change first)
- [x] 1.5 Every example, sample and docs snippet has no warning (test)

## 2. Suggestions

- [x] 2.1 Edit-distance helper (case-insensitive match first, then a single candidate within distance 2); unit tests
- [x] 2.2 Directive names and attributes, filters, front-matter keys, record fields (per record, from the object walked); tests per site

## 3. CLI

- [x] 3.1 `template validate`: warnings after the result; `--warnings-as-errors` (exit 1)
- [x] 3.2 `template render`: warnings on stderr once per run
- [x] 3.3 `template explain --template <file>`: the outline and the warnings; exit 1 with the error when parsing fails
- [x] 3.4 Docs: `CLI.md`, `template-format.md` (warnings), `library-usage.md` (`Warnings`), release notes
