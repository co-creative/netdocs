## Why

The templating library writes PDFs through the PdfPig 0.1.16 writer, and most of its limits now show up as
workarounds or open defects: TrueType fonts written as simple fonts (255 characters per copy, the whole font file
embedded again per copy, no characters outside the BMP); standard fonts limited to printable ASCII (no `é`, `€`);
a PNG decoder that fails on valid images and decodes everything else fully in memory; no embedded files or trailer
control, so attachments are an incremental update of our own and the `/ID` is patched afterwards; names with `#`
written wrongly; no say over the JPEG colour space. The layout engine, metrics interface, PNG normalising, XMP and
attachments are already ours; the writer calls left are about ten. A writer of our own removes the workarounds and
the library's only third-party PDF dependency.

## What Changes

- New `Rendering/Pdf/` writer in `Net.Code.Pdf.Templating`: objects, content streams, xref and trailer written in one
  pass, byte-deterministic, `/ID` derived from the content.
- TrueType fonts: own table reader (metrics, `cmap`), subsetting (`glyf`, `loca`, `hmtx` and required tables),
  embedded as Type 0 / CIDFontType2 with Identity-H and a ToUnicode CMap. No character limit; characters outside
  the BMP work.
- Standard fonts: our own width tables for the 14 fonts (from Adobe's Core14 AFM data, with its notice), written with
  WinAnsiEncoding: validation accepts WinAnsi instead of printable ASCII.
- Images: PNG data embedded as Flate with predictor parameters (no full decode for non-interlaced 8-bit images),
  alpha as an `/SMask`; JPEG as DCT with the colour space from its component count.
- PDF/A-2b/3b and attachments written in the same pass (output intent, XMP, `/AF`, `/EmbeddedFiles`).
- PdfPig is removed from `Net.Code.Pdf.Templating`. The CLI keeps it for split and merge; the tests keep it as an
  independent reader.

Not breaking for the template format or the CLI. Output bytes change (fonts become Type 0 subsets); text, positions
and PDF/A conformance stay. Validation becomes less strict for standard fonts (WinAnsi instead of ASCII).

## Non-goals

- Reading PDFs (split, merge): stays on PdfPig in the CLI.
- OpenType/CFF fonts, font fallback, text shaping (ligatures, complex scripts, bidi), tagged PDF (PDF/UA),
  encryption, compression of object streams.
