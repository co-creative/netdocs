## 1. Implementation

- [ ] 1.1 Parser: text content of `<text>`; `tspan`/`textPath` rejected with the new hint
- [ ] 1.2 Style: inherited `font-family`, `font-size`, `font-weight`, `font-style`, `text-anchor`, `dominant-baseline`
- [ ] 1.3 Text runs at read time with the document's fonts (family mapping, fallback, anchor, baseline, `dx`/`dy`)
- [ ] 1.4 PDF: text in the form with the painter's fonts and a `/Font` resource; bytes of text-free SVGs unchanged
- [ ] 1.5 SVG pages: text runs and an embedded subset in the image
- [ ] 1.6 Docs, release notes, `example/book` figure with labels

## 2. Verification

- [ ] 2.1 Tests, `tools/ci-extra.sh`, other snapshots unchanged
- [ ] 2.2 A hoe-economie-werkt figure as SVG (copy, read only)
- [ ] 2.3 veraPDF: the book as PDF/UA-1 + PDF/A-2b
