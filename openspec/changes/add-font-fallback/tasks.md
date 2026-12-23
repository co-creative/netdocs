## 1. Implementation

- [ ] 1.1 `theme.fallbackFonts`: parser, brand merge, effective look, validation
- [ ] 1.2 Per-character fallback in `TextLayouter` and `DocumentResources`
- [ ] 1.3 Bands, table of contents, list markers and code blocks through the fallback
- [ ] 1.4 Standard body font with fallbacks: no WinAnsi rejection; missing-glyph error from standard metrics
- [ ] 1.5 Language service, docs, release notes, `example/book`

## 2. Verification

- [ ] 2.1 Tests, `tools/ci-extra.sh`, existing snapshots unchanged
- [ ] 2.2 The hoe-economie-werkt book with a fallback font (copy, read only)
- [ ] 2.3 veraPDF: the book as PDF/UA-1 + PDF/A-2b
