## 1. Ranges

- [x] 1.1 Source offsets on Markdown nodes and front-matter keys; `SourceRange` (columns are read from the source
  lines at diagnostic creation, `SourceText`/`BodySource`, not kept per node: the parser works on the
  placeholder-protected, tab-expanded body, whose offsets differ from the source)
- [x] 1.2 Ranges on every error and warning; tests (tabs, CRLF, non-BMP)

## 2. Fixes

- [x] 2.1 `TemplateFix`, `TextEdit`; new members on `TemplateWarning`, `DocumentTemplateException.Diagnostic`
- [x] 2.2 Fixes at suggestion sites (safe when single) and for each warning code; tests per fix, safe fixes render the same text
- [x] 2.3 `TemplateFixer` (rounds, non-overlapping edits)

## 3. Surfaces

- [x] 3.1 `template validate --format json`; `template fix` (`--unsafe`, `--dry-run`)
- [x] 3.2 Language service and playground quick actions
- [x] 3.3 Docs: `CLI.md`, `template-format.md`, `library-usage.md`, release notes
