## 1. Implementation
- [ ] 1.1 Failing tests: a tagged PDF in which every link annotation must have a `Link` parent, for `pages=all`, `pages=following`, an image and a
      repeated table header
- [ ] 1.2 `PositionedPlacer` and `TablePlacer` keep the link elements of the original for its copies; `PageCanvas` adds the copies' areas to them
- [ ] 1.3 The description of a link whose text is only on artifacts (`pages=following`)

## 2. Verification and documentation
- [ ] 2.1 The four cases in `tools/conformance/typesetting.md`, which veraPDF checks in CI
- [ ] 2.2 `tools/compare-output` identical, except tagged documents with such links
- [ ] 2.3 One sample read in NVDA
- [ ] 2.4 Template format (Accessibility, Repeated on later pages), release notes, the roadmap item removed
