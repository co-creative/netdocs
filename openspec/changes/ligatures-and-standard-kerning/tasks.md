## 1. Kerning of the standard fonts
- [ ] 1.1 `tools/standard14/generate.cs` writes the pairs; the notice says so
- [ ] 1.2 `StandardFontMetrics.Shape`, `TJ` for the standard fonts, SVG pages; `kernStandardFonts`
- [ ] 1.3 Tests: every pair against the AFM files

## 2. Ligatures
- [ ] 2.1 Read `GSUB` `liga` (formats 1 and extensions); a damaged table gives none
- [ ] 2.2 `Shape`, subset, `ToUnicode`, SVG subsets; `ligatures`
- [ ] 2.3 Compared with HarfBuzz on the fonts used for kerning

## 3. Verification and documentation
- [ ] 3.1 `tools/compare-output` identical without the settings; both added to `stress.md`; veraPDF on a sample with ligatures
- [ ] 3.2 Template format, agent guide, release notes, roadmap
