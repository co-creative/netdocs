## 1. Writer core

- [x] 1.1 `PdfWriter`: objects, names (full `#xx` escaping), strings, numbers (invariant), streams with Flate, xref, trailer, content-derived `/ID`
- [x] 1.2 Content stream builder: text (Identity-H and WinAnsi), lines, rectangles, colours, images
- [x] 1.3 Structural tests: xref offsets match, PdfPig opens the file, determinism

## 2. Fonts

- [x] 2.1 `TrueTypeFile` reader (head, hhea, hmtx, maxp, cmap 4/12, loca, glyf, name, OS/2, post); `TrueTypeFontMetrics` on top of it
- [x] 2.2 Subsetter (used glyphs + composite components, empty outlines elsewhere, checksums, subset tag)
- [x] 2.3 Type 0 / CIDFontType2 with Identity-H, `/W`, ToUnicode (surrogate pairs); text layout and metrics by code point
- [x] 2.4 Standard-14 width tables generated from Adobe Core14 AFM (notice file next to them); WinAnsi encoding; `PdfStandardFont` with `/WinAnsiEncoding`
- [x] 2.4a Validation and `StandardFontMetrics` accept WinAnsi instead of printable ASCII (with the painter swap in 5.1: `PdfPigPainter` still writes StandardEncoding)
- [x] 2.5 Tests: 600 distinct characters, non-BMP character, WinAnsi in Helvetica, subset parses back

## 3. Images

- [x] 3.1 JPEG: SOF component count, colour space, APP14 inversion; CMYK rejected under conformance
- [x] 3.2 PNG: IDAT pass-through with predictor parameters; decode + `/SMask` for alpha, 16-bit, interlaced, low bit depth, palette transparency
- [x] 3.3 Tests per PNG and JPEG variant (read back with PdfPig)

## 4. PDF/A and attachments

- [x] 4.1 Output intent, XMP, `/AF`, `/EmbeddedFiles` in the single pass; remove `AttachmentWriter` and `DeterministicPdfId`
- [ ] 4.2 `PdfArchivingTests` pass unchanged in intent; veraPDF job green in CI
  (local part done: `PdfArchivingTests` green, adapted to one trailer and the new producer; veraPDF not run locally, no Docker: waits for CI)

## 5. Swap and clean-up

- [x] 5.1 `PdfPainter` replaces `PdfPigPainter`; remove PdfPig from `Net.Code.Pdf.Templating.csproj`
- [x] 5.2 Docs: AGENTS.md source (`.apm`/rules) and README/docs updated (standard fonts WinAnsi, PdfPig only in the CLI and tests); `openspec/config.yaml`
  (open: `apm compile` with APM 0.34.0 to regenerate AGENTS.md, CLAUDE.md, `.claude/rules/` and `.github/instructions/`; only APM 0.30.0 was available)
- [ ] 5.3 Examples render; CI green including conformance
  (local part done: all examples render, byte-identical over two runs, letters and images at the PdfPig positions; waits for CI)
