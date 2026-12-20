## 1. Conditions and line breaks

- [ ] 1.1 `:::if` grammar: `==`/`!=` with a literal, strings tested for emptiness; checks' `when:` the same; data uses
- [ ] 1.2 `<br>` as a hard line break (inline parser), cells included

## 2. Data

- [ ] 2.1 `:::each from=path`: parser (container like `:::if`), binder with a scope chain, data shape and uses,
  validation of `from`
- [ ] 2.2 `rowsFrom`, conditions and placeholders inside `:::each` resolve item first, then enclosing items, then record

## 3. Look

- [ ] 3.1 `theme.headingFontName` (resources, validation, brand merge, effective look, PDF/A embedding check)
- [ ] 3.2 `theme.textColor`, `theme.headingColor`
- [ ] 3.3 `defaults.heading.alignment`
- [ ] 3.4 `pages=this|all|following` on positioned blocks; `theme.firstPageHeaderText`/`firstPageFooterText`

## 4. Editors, docs, examples

- [ ] 4.1 Language service: keys, attributes, `:::each`, snippet
- [ ] 4.2 `docs/templating/template-format.md`, release notes; an example using the new features, snapshots approved
