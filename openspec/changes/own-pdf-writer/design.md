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

## Implementation Notes

Sections 1 and 2 (writer core and fonts), not yet wired into rendering:

- **Writer API.** `Rendering/Pdf/`: `PdfObject` and its sealed kinds (`PdfName`, `PdfString.FromText`, `PdfHexString`,
  `PdfArray`, `PdfDictionary` with insertion-ordered keys, `PdfReference`, `PdfStream`), `PdfWriter`
  (`Allocate`, `Write`, `Add`, `Finish(root, info)`), `PdfContentBuilder`, `PdfType0Font` and `PdfStandardFont`
  (allocate the reference first, `Encode` text while painting, `Write` once at the end).
- **Synchronous.** `PdfWriter` writes synchronously to a `Stream` and never closes it, because rendering
  (`DocumentTemplateRenderer.RenderToBytes`) is synchronous and returns a `byte[]`. Offsets are counted from the
  bytes written, not from `Stream.Position`.
- **`/ID` (D2).** Both entries are the MD5 of every byte before `trailer` (the xref table included). Today's
  `DeterministicPdfId` takes a truncated SHA-256 over the file with the identifier zeroed. The rule is different but
  just as content-derived.
- **Numbers and compression.** Reals are rounded to 5 decimals, written without an exponent, and `-0` becomes `0`.
  Streams use `ZLibStream` at `CompressionLevel.Optimal`.
- **`TrueTypeFile`.**
  - The `cmap` lookup order is (3,10), (3,1), then (0,x) from the highest encoding down; formats 4 and 12 only.
  - `Parse(data, requireCharacterMap: false)` accepts a font without `cmap`, such as our own subsets. Metrics always
    require a Unicode `cmap`.
  - A damaged font throws `InvalidDataException`. `TrueTypeFontMetrics` wraps it in the existing
    `InvalidOperationException` ("is not a readable TrueType font").
  - A test compares ascent, descent, line gap, `CanRender` and the advance width with PdfPig's parser for every BMP
    code point of the four Lato faces.
- **Subset.**
  - Components are collected with a worklist, so a cyclic composite cannot loop.
  - Glyphs are 4-byte aligned. `loca` is written short when `glyf` fits in 0x1FFFE bytes, long otherwise.
  - The tag hashes (SHA-256) the sorted kept glyph ids, glyph 0 and components included.
  - The subset has no `cmap`, `name`, `OS/2` or `post` table. PdfPig 0.1.16 reads it without them.
- **Type 0 font.**
  - The descriptor has the Symbolic flag, plus FixedPitch and Italic where they apply.
  - `StemV` is estimated from the OS/2 weight class, because TrueType has no stem width.
  - `/W` holds unrounded widths in 1/1000 em, one run per stretch of consecutive glyph ids.
  - When several code points share a glyph, ToUnicode maps the glyph to the first code point encoded.
- **Code points.**
  - `IFontMetrics` takes `int` code points, and `TextLayouter` breaks words by code point.
  - Layout now accepts a non-BMP character the font has. `PdfPigPainter` rejects it with a clear message until the
    painter swap.
- **Standard-14.**
  - `tools/standard14/generate.cs` produces `Rendering/Fonts/Standard14/Standard14Metrics.g.cs` from the AFM files
    embedded in PdfPig 0.1.16, which are Adobe's unmodified Core14 files.
  - The widths are looked up by glyph name: WinAnsi code, then glyph name, then `WX`. Symbol and ZapfDingbats keep
    their built-in codes, and `PdfStandardFont` does not encode text for them.
  - `ADOBE-CORE14-NOTICE.txt` sits next to the generated file and is packed into the NuGet package.
  - An own `StandardFont` enum replaces PdfPig's `Standard14Font`, and `PdfPigPainter` maps it by name.
- **Deferred to the painter swap (task 2.4a).** `StandardFontMetrics` keeps today's metrics so the PdfPig output does
  not change: printable ASCII only, and `'` and `` ` `` measured as quoteright and quoteleft (PdfPig writes
  StandardEncoding). Validation (`FontRegistry.IsStandardFontCharacter`) also stays ASCII. With `PdfPainter`, both
  switch to `WinAnsiEncoding.TryEncode`.
