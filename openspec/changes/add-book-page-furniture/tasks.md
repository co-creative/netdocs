## 1. Implementation

- [x] 1.1 `{h1}`, `{h2}`, `{page}`, `{pages}` in the header and footer texts; the band reserves the widest value
- [x] 1.2 `:::page header=false footer=false pageNumber=false`
- [x] 1.3 `page.facingPages: true`: mirrored margins on even pages
- [x] 1.4 `:::pageBreak side=right|left`: a blank page when needed
- [x] 1.5 Language service (directive, attributes, values, front matter key), docs, release notes, `example/book`

## 2. Verification

- [x] 2.1 Tests, `tools/ci-extra.sh`, existing snapshots unchanged
- [ ] 2.2 The hoe-economie-werkt book with a running header and a bare title page (copy, read only)
- [ ] 2.3 veraPDF: the book as PDF/UA-1 + PDF/A-2b
