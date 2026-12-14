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
recomputed checksums. The subset tag (six letters) is derived from a hash of the subset program (see 6.4). Text is written as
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
  - The `cmap` lookup order is (3,10), (3,1), then (0,x) from the highest encoding down, then (3,0) (added in
    6.10); formats 4 and 12 only.
  - `Parse(data, requireCharacterMap: false)` accepts a font without `cmap`, such as our own subsets. Metrics always
    require a Unicode (or, since 6.10, Windows Symbol) `cmap`.
  - A damaged font throws `InvalidDataException`. `TrueTypeFontMetrics` wraps it in the existing
    `InvalidOperationException` ("is not a readable TrueType font").
  - A test compares ascent, descent, line gap, `CanRender` and the advance width with PdfPig's parser for every BMP
    code point of the four Lato faces.
- **Subset.**
  - Components are collected with a worklist, so a cyclic composite cannot loop.
  - Glyphs are 4-byte aligned. `loca` is written short when `glyf` fits in 0x1FFFE bytes, long otherwise.
  - The tag hashes (SHA-256) the sorted kept glyph ids, glyph 0 and components included (replaced in 6.4 by a
    hash of the subset program).
  - The subset has no `cmap`, `name`, `OS/2` or `post` table. PdfPig 0.1.16 reads it without them.
  - `hmtx` keeps the metrics of kept glyphs only (the others are zero, except the last long metric, which the
    glyphs after it share), so `loca` and `hmtx` of a large font compress to little. With this the example invoice
    is 20 KB instead of 28 KB with PdfPig's subset.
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
- **Standard fonts on WinAnsi (task 2.4a, done with the painter swap).** `StandardFontMetrics` and validation
  (`FontRegistry.IsStandardFontCharacter`) use `WinAnsiEncoding.TryEncode`; every WinAnsi code has a width in the 12
  Latin fonts (a test checks it), so validation, metrics and `PdfStandardFont.Encode` agree. `'` and `` ` `` are now
  measured as quotesingle and grave. Formatted values keep plain spaces instead of no-break spaces with standard
  fonts (`_asciiSpaces`), as before, so extraction doesn't change.

Sections 3 to 5 (images, PDF/A, painter swap):

- **Images.** `Rendering/Images/PdfImage` (the XObject and its soft mask), `JpegImage`, `PngImage` (replaces
  `PngNormalizer`). `DocumentResources` prepares the image when it loads it, so image errors still surface during
  layout.
  - The PNG pass-through inflates the IDAT data once without keeping it, to check it holds every row (a truncated
    image is still an error).
  - Decoded palette images stay `/Indexed` with 8-bit indices (not expanded to RGB); palette `tRNS` gives the soft
    mask. A soft mask is written only when some pixel is not fully opaque.
  - JPEG: precision other than 8 and component counts other than 1, 3 and 4 are rejected with the image's label.
    A 4-component JPEG gets the inverted `/Decode` whenever it has an APP14 "Adobe" segment (whatever its transform
    flag), as pdf.js and PDFBox do.
  - The painter keys images by the SHA-256 of the file, so the same image under two paths is embedded once.
- **PDF/A and attachments (D6).** `Rendering/Archiving/PdfArchiveObjects` writes the information dictionary, output
  intent, metadata stream and attachments in the same pass; `AttachmentWriter` and `DeterministicPdfId` are gone and
  every PDF has one trailer.
  - The output intent profile is the ICC's `sRGB2014.icc` (3024 bytes), the same bytes PdfPig embedded, now an
    embedded resource with `sRGB2014-LICENSE.txt` (the ICC's profile licence: copy, distribute, embed without
    restriction) packed next to it.
  - `XmpMetadataWriter.BuildPacket` writes the whole packet that PdfPig used to generate: `dc:format`,
    `pdf:Producer`, `pdf:PDFVersion` and the `pdfaid` description, `\n` line ends on every OS. The producer is
    `Net.Code.Pdf.Templating` in XMP and in the information dictionary (it was `PdfPig`).
  - `/Params /CheckSum` (MD5) is kept, as before. No `/Lang`: the rendered document doesn't carry a language
    (the template culture isn't passed to the painter); PDF/A-2b and 3b don't require it.
  - No page `/Group`: soft-masked images are allowed in PDF/A-2 and 3, and the output intent makes the blending
    colour space defined.
- **Painter (D7).** `PdfPainter` replaces `PdfPigPainter`.
  - Resources are per page (fonts `F1`… and images `Im1`… numbered in first-use order for the document).
  - Text is one `BT … Tm … Tj ET` per run; empty runs are skipped.
  - A font whose glyph data is damaged in a way only subsetting reads fails as `InvalidOperationException` ("is
    not a readable TrueType font"), so it becomes the usual template error.
  - ToUnicode now maps a glyph several code points share to the lowest of them (e.g. space before no-break
    space), instead of the first encoded, so extraction doesn't depend on the order of the text.
  - Checked against the PdfPig output of all examples: every letter's position and size, every image's bounds and
    `page.Text` are identical (letters within 0.01 pt); only the MediaBox is now rounded to 5 decimals.
- **Package.** `Net.Code.Pdf.Templating` has no package references; the tests reference PdfPig directly as a
  reader. A test checks the assembly references and the project; CI checks the packed `.nuspec`.

## Review fixes

Section 6, from a review of the finished writer:

- **JPEG coding process (6.1).** Only SOF0, SOF1 and SOF2 (baseline, extended and progressive Huffman) are embedded.
  Lossless, arithmetic-coded and hierarchical JPEGs (other SOFn, or a DHP marker) are rejected naming the image and
  the process, because `/DCTDecode` readers don't decode them. `JpegImage.ReadHeader` is the one frame-header reader;
  `ImageInfo.Read` uses it.
- **Validation checks what rendering checks (6.3).** `ImageInfo.Read`, which `Validate` and rendering both call,
  now runs `JpegImage.ReadHeader` (coding process, 8-bit precision, 1, 3 or 4 components) and `PngImage.ReadHeader`
  (IHDR colour type and bit depth combination, compression, filter, interlace method). Both need only the header, so
  validation still doesn't walk the chunks or inflate. Data errors (truncated or corrupt image data) still surface
  only when the image is prepared for layout.
- **PNG pass-through checks (6.2).** The pass-through inflates the IDAT data a row at a time (at most two rows
  held) and rejects an undefined filter type; for a palette with fewer than 256 entries it unfilters the rows to
  check every index against `PLTE`. The original IDAT bytes are still embedded unchanged: unfiltering is only for
  checking, so the output bytes don't change and stay deterministic. The two rows of a palette check are
  allocated only after a count-only inflate has shown that the data holds every row, so a small file claiming a
  very wide image is rejected without allocating its rows.
- **No Flate on top of another filter (6.8).** `PdfFilterWithFlate` prepended Flate to an existing `/Filter` but
  left a single `/DecodeParms`, and no caller used it. It is removed: a `PdfStream` to be compressed may not carry
  its own `/Filter` or `/DecodeParms` (`ArgumentException`); encoded data is written with `compress: false`.
- **XMP `rdf:about` (6.9).** A caller's `rdf:Description` keeps its properties but gets `rdf:about=""` (written
  first), because XMP requires every description in a packet to share the same `rdf:about`, and the library's own
  descriptions use `""`.
- **Flate bytes and the runtime (6.7).** Determinism across operating systems rests on `ZLibStream` producing the
  same bytes. Microsoft's .NET builds bundle zlib-ng on every OS, so the bytes match there; a distribution-built
  runtime linked to the system zlib may compress differently (valid PDF, different bytes and `/ID`). No code change:
  an own deflate encoder would remove the dependency but isn't worth it now. The assumption is in
  `docs/templating/library-usage.md`, and the determinism tests and CI (Linux, Microsoft build) guard it.
- **PDF/A limits (6.6).** Names are at most 127 bytes and strings at most 32767 bytes.
  - `PdfType0Font` shortens the cleaned PostScript name to 120 characters, so `ABCDEF+name` fits; the Type 0 font,
    the CIDFont and `/FontName` share the one name.
  - `PdfString.TruncateText` gives the longest prefix whose `FromText` encoding fits: 32767 characters when the
    whole text is printable ASCII, otherwise 16382 UTF-16 code units (after the BOM), one fewer when the cut would
    split a surrogate pair. A text with non-ASCII characters only past the cut is still cut at 16382: simpler, and
    just as deterministic.
  - `PdfPainter` shortens the title once, before the XMP packet and the information dictionary are written, so
    `dc:title` and `/Title` stay equal (PDF/A requires them to match). Attachment `/Desc` is shortened the same way;
    file names are not (they are names in the name tree, and a real file name is far below the limit).
- **Subset tag (6.4).** The tag hashed only the glyph ids, so Lato-Regular and Lato-Bold with the same glyph set
  got the same tag. It is now the SHA-256 of the subset program, which depends on the font data and the glyph set:
  faces differ, the same font and glyphs keep the same tag, and the output stays deterministic. The example PDFs'
  bytes change (the tags), nothing else.
- **Embedding permissions (6.5).** `FontRegistry.CheckEmbeddingPermission` reads OS/2 `fsType` from the table
  directory (`TrueTypeFile.ReadFsType`, no full parse) when the template loads its fonts, so the error is a
  template error naming the `fonts.<family>.<face>` key, line and file, from `Parse` and therefore from `Validate`
  and the CLI's `template validate`.
  - Restricted licence: bit 0x0002 set and neither 0x0004 (preview & print) nor 0x0008 (editable). Since OS/2
    version 3 the bits are exclusive; older fonts may set several, and the least restrictive applies (OpenType spec).
  - Bitmap embedding only (0x0200): an error, because a PDF needs the outlines.
  - No subsetting (0x0100): `PdfType0Font` embeds the complete font file, still as Type 0 / Identity-H with `/W` and
    ToUnicode, and the `/BaseFont` has no subset tag (the name may then use all 127 bytes).
  - The example fonts (Lato, OFL) have fsType 0. Table checksums aren't verified by `TrueTypeFile`, so the tests
    patch Lato's `fsType` in memory.
- **Symbol fonts (6.10).** A font whose only usable `cmap` is (3,0) (Windows Symbol) is accepted; (3,0) is the last
  choice, after every Unicode subtable. Its codes U+F020-U+F0FF map directly, and U+0020-U+00FF map to the glyph
  of U+F000 plus the code when the subtable doesn't map them itself, as Windows and other PDF writers do.
  ToUnicode maps such a glyph to the lowest code point that used it (so `A` and U+F041 extract as `A`). The test
  builds a synthetic font with only a (3,0) subtable.
- **Soft hyphen (6.11).** `TextLayouter` is the only place text is measured and broken (paragraphs, headings,
  table cells, header, footer and page number), so U+00AD is handled there: it is removed from every emitted run and
  never measured, so neither font kind needs a glyph for it. A word that doesn't fit breaks at its last soft hyphen
  whose visible part plus the width of `-` fits; that line ends with `-`. Soft hyphens with nothing visible on one
  side are not break points, a word of soft hyphens only is dropped, and a font without a `-` glyph gets no soft
  hyphen breaks. The examples have no soft hyphens and render byte-identically.
