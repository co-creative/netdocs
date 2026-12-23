# Font fallback: characters the font lacks from other declared fonts

## Why
Issue #4, slice 3 (item 4). A character missing from the body font fails rendering, so `CO₂`, `≈` or `→` has to be
replaced in the source or the whole text set in another font. A book font such as Fraunces has no subscript digits
and no arrows; a sans such as IBM Plex Sans has them.

## What Changes
- **`theme.fallbackFonts: [IBM Plex Sans, ...]`:** declared font families, searched in order for each character the
  face of the text has no glyph for. The character is set in the first fallback family that has it, in the same
  bold and italic; the rest of the text keeps its face.
- It holds for every face: the body font, the code font, a style's `fontName`, and all text: paragraphs, headings,
  tables, list markers, code blocks, the table of contents, headers, footers and page numbers.
- A brand file can set it; the template's list replaces the brand's.
- With a standard font (Helvetica, Times, Courier) as body font and fallbacks, a character outside WinAnsi no longer
  fails validation; it is set in a fallback font, and rendering fails with the line and data path only when no
  fallback has it either.

## Impact
- Specs: `markdown-templates` (the key), `pdf-rendering` (per-character fallback).
- Code: parser, brand merge and effective look, validation (declared families only), `FontStyle` (a fallback
  index), `DocumentResources`, `TextLayouter` (spans split by face), `LayoutEngine` (bands, table of contents, code
  blocks, list markers), language service, docs, `example/book`.
- No change to the output of templates without `theme.fallbackFonts`: the split is skipped.
