## 1. Implementation

- [ ] 1.1 `--data` optional for render, check, snapshot and layout (one empty record)
- [ ] 1.2 Line height: `theme.lineHeight`, `lineHeight` per text style, brand files, completion
- [ ] 1.3 `styles.paragraph.firstLineIndent`
- [ ] 1.4 Captions from the image title, `caption` style, kept with the image, tagged
- [ ] 1.5 Boxed quotes: `background`, `border`, `borderColor`, `padding`
- [ ] 1.6 Docs, release notes, `example/book` uses them (new snapshots approved), AGENTS rule on data input

## 2. Verification

- [ ] 2.1 Tests, `tools/ci-extra.sh`, existing snapshots unchanged
- [ ] 2.2 The hoe-economie-werkt book renders with the new keys (copy, read only)
- [ ] 2.3 veraPDF: the book as PDF/UA-1 + PDF/A-2b with captions and boxes
