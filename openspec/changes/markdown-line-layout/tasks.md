## 1. Settings

- [ ] 1.1 Parse `markdown.breaks` and `markdown.blankLines` in the front matter (template-level errors naming the line); carry them on `DocumentTemplateSpec`
- [ ] 1.2 Docs: the `markdown:` section in `template-format.md` (front matter and Markdown sections)

## 2. Line breaks

- [ ] 2.1 Soft break as a `LineBreak` span when `breaks` is on (paragraphs, headings, `:::paragraph`, items, quotes); tests for each, justification and a link across the break
- [ ] 2.2 Drop placeholder-only lines that bind to empty text, with their break (only with `breaks: true`); tests (address, a line with literal text kept)
- [ ] 2.3 The CommonMark conformance suite unchanged (parser untouched)

## 3. Blank lines

- [ ] 3.1 Count real blank lines (empty or whitespace only) between sibling blocks in the compiler (document, quote, item, `:::if`); link reference definitions add nothing; `ExtraSpaceLines` on the block spec
- [ ] 3.2 Layout: extra space before a block, dropped at a page top and before the first block, never moving a block alone; layout tests without a PDF
- [ ] 3.3 Positioned blocks ignore it; a loose list with extra blank lines; determinism kept

## 4. Defaults and migration

- [ ] 4.1 Flip the defaults to `breaks: true` and `blankLines: space`
- [ ] 4.2 Migrate templates in tests, examples, playground samples and docs (join wrapped prose, or `breaks: false` where CommonMark behaviour is the point); `DocsSnippetTests` still pass
- [ ] 4.3 Render every example before and after and compare line by line; review each change
- [ ] 4.4 Release notes (breaking), `template-format.md` rendering table
