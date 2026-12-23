## 1. Implementation

- [ ] 1.1 Page sizes: named sizes, `page.widthCm`/`page.heightCm`, brand files, completion
- [ ] 1.2 Heading ids, `{#id}`, internal links (`#id`) with destinations; unknown anchors fail
- [ ] 1.3 Outline (`outline`), `/PageMode /UseOutlines`
- [ ] 1.4 `:::toc levels=n`
- [ ] 1.5 Footnotes: parser extension, superscript references, `:::footnotes`, notes at the end
- [ ] 1.6 Fonts: CFF embedding, WOFF, WOFF2 (not in the browser)
- [ ] 1.7 Formatter, language service (snippets, completion), layout report, review page
- [ ] 1.8 Docs, release notes, `example/book` with checks and snapshots

## 2. Verification

- [ ] 2.1 Tests, `tools/ci-extra.sh`, existing snapshots unchanged
- [ ] 2.2 The book of hoe-economie-werkt renders with the local build
- [ ] 2.3 PDF/A-2b with links, toc and outline passes veraPDF
