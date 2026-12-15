## 1. Warnings in the library

- [ ] 1.1 `TemplateWarning` (code, line, message) and `DocumentTemplate.Warnings`; collected in the compiler walk
- [ ] 1.2 `IsSetext` on headings in the block parser; `SETEXT_HEADING`, `ORDERED_LIST_START`, `INDENTED_CODE` with tests (including inside quotes, items and `:::if`)
- [ ] 1.3 `UNDEFINED_REFERENCE` from the inline parser (not for brackets holding a placeholder); tests
- [ ] 1.4 `COLLAPSED_BLANK_LINES` (needs `markdown-line-layout`'s blank-line counts; skip it if that change isn't applied yet)
- [ ] 1.5 Every example, sample and docs snippet has no warning (test)

## 2. Suggestions

- [ ] 2.1 Edit-distance helper (case-insensitive match first, then a single candidate within distance 2); unit tests
- [ ] 2.2 Directive names and attributes, filters, front-matter keys, record fields (per record, from the object walked); tests per site

## 3. CLI

- [ ] 3.1 `template validate`: warnings after the result; `--warnings-as-errors` (exit 1)
- [ ] 3.2 `template render`: warnings on stderr once per run
- [ ] 3.3 `template explain --template <file>`: the outline and the warnings; exit 1 with the error when parsing fails
- [ ] 3.4 Docs: `CLI.md`, `template-format.md` (warnings), `library-usage.md` (`Warnings`), release notes
