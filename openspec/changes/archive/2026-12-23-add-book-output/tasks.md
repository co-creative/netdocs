## 1. Implementation

- [x] 1.1 Page sizes: named sizes, `page.widthCm`/`page.heightCm`, brand files, completion
- [x] 1.2 Heading ids, `{#id}`, internal links (`#id`) with destinations; unknown anchors fail
- [x] 1.3 Outline (`outline`), `/PageMode /UseOutlines`
- [x] 1.4 `:::toc levels=n`
- [x] 1.5 Footnotes: parser extension, superscript references, `:::footnotes`, notes at the end
- [x] 1.6 Fonts: CFF embedding, WOFF, WOFF2 (not in the browser)
- [x] 1.7 Language service (snippets, completion), layout report (`tableOfContents`), review page (CFF faces whole); `template explain` lists the new directives. There is no formatter.
- [x] 1.8 Docs, release notes, `example/book` with checks and snapshots

## 2. Verification

- [x] 2.1 Tests, `tools/ci-extra.sh`, existing snapshots unchanged
- [x] 2.2 The book of hoe-economie-werkt renders with the local build: converted from a copy of its epub, B5, Inter from the site's WOFF2 files, 106 pages, 84 bookmarks, 415 internal links, byte-identical on a second render. Its Latin subset of Inter has no `₂` (CO₂): the book needs the latin-ext file for that.
- [x] 2.3 PDF/A-2b with links, toc and outline passes veraPDF: `conformance.yml` renders `example/book` as PDF/UA-1 + PDF/A-2b and a CFF font sample as PDF/A-2b
