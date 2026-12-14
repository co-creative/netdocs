## Context

See proposal.md. `LayoutEngine` produces a `LaidOutDocument` (pages of `TextRun`, `ImageItem`, `LineItem`,
`RectangleItem`, coordinates from the top-left). `PdfPigPainter` writes it with PdfPig; `AttachmentWriter` appends
attachments as an incremental update and `DeterministicPdfId` patches every trailer. Layout depends only on
`IFontMetrics`. The earlier estimate for an own writer (5–8k lines, `pdfpig-layout-engine` D1) included layout,
metrics, PNG handling and PDF/A, which are now done; what is left is about 3–4k lines.

## Decisions

### D1. One-pass object writer
`PdfWriter` assigns object numbers in a fixed order, writes each object once, records its offset and ends with a
classic xref table and trailer (PDF 1.7 header with a binary comment). No object streams, no cross-reference streams:
simpler and accepted by every reader and by veraPDF. Streams are Flate-compressed with `ZLibStream` at a fixed level;
the bytes are deterministic for a given .NET runtime, and the determinism tests guard it.

### D2. Deterministic `/ID`
Both `/ID` entries are the MD5 of the file bytes written before the trailer (same rule as today's
`DeterministicPdfId`), so no patching is needed afterwards. Creation and modification dates come from
`RenderSettings` (fixed default) as today.

### D3. TrueType: own reader and subsetter
`TrueTypeFile` reads `head`, `hhea`, `hmtx`, `maxp`, `cmap` (formats 4 and 12), `loca`, `glyf`, `name`, `OS/2`,
`post`. Metrics for layout come from it (replacing PdfPig's parser behind `IFontMetrics`). The subsetter keeps glyph 0
and every used glyph plus composite components, keeps glyph ids (empty outlines for unused glyphs, so no CIDToGIDMap
remapping beyond Identity), and writes `head`, `hhea`, `hmtx`, `maxp`, `loca`, `glyf`, `cvt `, `fpgm`, `prep` with
recomputed checksums. The subset tag (six letters) is derived from a hash of the used glyph ids. Text is written as
two-byte glyph ids with Identity-H; `/W` holds the widths of the used glyphs; ToUnicode maps each glyph id to the
code points that produced it (surrogate pairs included).
- *Alternative:* remap glyph ids densely. Smaller file, more code; the empty-outline approach already drops the
  outline bytes, which dominate.

### D4. Standard fonts with WinAnsi
Width tables for the 14 fonts are generated once from Adobe's Core14 AFM files into a C# source file, with Adobe's
notice kept in a licence file next to it. Text is encoded to WinAnsi; validation accepts any character WinAnsi
holds and names the first one it doesn't. Standard fonts stay forbidden under a conformance level (not embedded).

### D5. Images
JPEG: dimensions and component count from the SOF marker; 1 → DeviceGray, 3 → DeviceRGB, 4 → DeviceCMYK (with a
`/Decode` inversion for Adobe APP14 inverted data); under a conformance level a 4-component JPEG is a validation
error (sRGB output intent). PNG: non-interlaced 8-bit gray, RGB and palette images embed their IDAT data unchanged as
Flate with `/DecodeParms` (Predictor 15). Images with alpha, 16-bit, interlaced or low-bit-depth images are decoded
(with the pixel and inflate limits of `review-hardening`) and re-encoded as 8-bit colour plus an 8-bit `/SMask`.
Palette transparency becomes an `/SMask` as well.

### D6. PDF/A and attachments in the same pass
The catalog gets `/OutputIntents` (sRGB ICC profile already used today), `/Metadata` (our `XmpMetadataWriter`), and
with attachments `/Names /EmbeddedFiles` and `/AF`; file specifications with `/AFRelationship`, `/Params`
(`/Size`, `/ModDate`) and the MIME type as `/Subtype`. Names are written with full `#xx` escaping. `AttachmentWriter`
and `DeterministicPdfId` are removed.

### D7. Painter swap and verification
A new `PdfPainter` writes the `LaidOutDocument` through `PdfWriter`; `PdfPigPainter` is deleted in the same change.
The tests that read PDFs back with PdfPig, the determinism tests and veraPDF in CI are the gate. New tests: subset
fonts parse back (glyph count, widths), ToUnicode round-trips including a non-BMP character, more than 255 distinct
characters in one face, WinAnsi text in Helvetica extracts correctly, CMYK JPEG, PNG with alpha.

## Risks / Trade-offs

- [PDF spec details are ours now] → veraPDF in CI on every push, PdfPig as an independent reader in tests, qpdf-style
  structural checks in tests (xref offsets match object positions).
- [TrueType edge cases (composite glyphs, long `loca`, `cmap` format 12)] → tests with the fonts in `example/` (Lato)
  and a synthetic font; unsupported tables are dropped, not copied blindly.
- [Flate bytes could differ between .NET versions] → the SDK is pinned in `global.json`; determinism is promised for
  the same runtime, which the spec already implies.
