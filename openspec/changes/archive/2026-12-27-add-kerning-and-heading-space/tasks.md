## 1. Implementation

- [x] 1.1 `PairKerning`: GPOS pair adjustment (formats 1 and 2, extensions) and the `kern` table; a damaged table gives none
- [x] 1.2 Measuring and line breaking, `TJ` in the PDF, a `kern` table in the SVG pages' fonts
- [x] 1.3 Default space before headings
- [x] 1.4 Template format, release notes

## 2. Verification

- [x] 2.1 Compared with HarfBuzz on 20 faces, about 5,200 to 6,100 pairs each: no difference
- [x] 2.2 The examples' pages reviewed and approved; four examples tuned to keep their page count
