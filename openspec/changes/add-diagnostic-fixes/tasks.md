## 1. Ranges

- [ ] 1.1 Source offsets on Markdown nodes and front-matter keys; `SourceRange`
- [ ] 1.2 Ranges on every error and warning; tests (tabs, CRLF, non-BMP)

## 2. Fixes

- [ ] 2.1 `TemplateFix`, `TextEdit`; new members on `TemplateWarning`, `DocumentTemplateException.Diagnostic`
- [ ] 2.2 Fixes at suggestion sites (safe when single) and for each warning code; tests per fix, safe fixes render the same text
- [ ] 2.3 `TemplateFixer` (rounds, non-overlapping edits)

## 3. Surfaces

- [ ] 3.1 `template validate --format json`; `template fix` (`--unsafe`, `--dry-run`)
- [ ] 3.2 Language service and playground quick actions
- [ ] 3.3 Docs: `CLI.md`, `template-format.md`, `library-usage.md`, release notes
