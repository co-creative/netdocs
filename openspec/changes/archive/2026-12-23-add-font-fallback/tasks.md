## 1. Implementation

- [x] 1.1 `theme.fallbackFonts`: parser, brand merge, effective look, validation
- [x] 1.2 Per-character fallback in `TextLayouter` and `DocumentResources`
- [x] 1.3 Bands, table of contents, list markers and code blocks through the fallback
- [x] 1.4 Standard body font with fallbacks: no WinAnsi rejection; missing-glyph error from standard metrics
- [x] 1.5 Language service, docs, release notes, `example/book`

## 2. Verification

- [x] 2.1 Tests, `tools/ci-extra.sh`, existing snapshots unchanged
- [x] 2.2 The hoe-economie-werkt book with a fallback font (copy, read only)
- [x] 2.3 veraPDF: the book as PDF/UA-1 + PDF/A-2b
