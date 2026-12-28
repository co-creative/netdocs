## 1. Kerning of the standard fonts
- [x] 1.1 `tools/standard14/generate.cs` writes the pairs; the notice says so
- [x] 1.2 `StandardFontMetrics.Shape`, `TJ` for the standard fonts, SVG pages; `kernStandardFonts`
- [x] 1.3 Tests: every pair against the AFM files

## 2. Ligatures
- [x] 2.1 Read `GSUB` `liga` (formats 1 and extensions); a damaged table gives none
- [x] 2.2 `Shape`, subset, `ToUnicode`, SVG subsets; `ligatures`
- [x] 2.3 Compared with HarfBuzz on the fonts used for kerning

## 3. Verification and documentation
- [x] 3.1 `tools/compare-output` identical without the settings; all new settings in `stress-new.md`; veraPDF on a sample with ligatures
- [x] 3.2 Template format, agent guide, release notes, roadmap
