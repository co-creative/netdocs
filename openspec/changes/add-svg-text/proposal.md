# Text in SVG images

## Why
Issue #4, slice 6 (item 11), moved ahead by request. Charts made in a browser, with D3 or by a script contain
`<text>`; today an SVG with text fails ("convert the text to paths"), so such charts are turned into PNG first. The
hoe-economie-werkt book makes its figures as SVG with `font-family="Inter, sans-serif"` and one `<text>` per line, and
screenshots them to PNG only because of this.

## What Changes
- `<text>` is drawn with the template's fonts: `x`, `y`, `dx`, `dy` (also in `em`), `font-family`, `font-size`,
  `font-weight`, `font-style`, `text-anchor`, `dominant-baseline` (`auto`, `alphabetic`, `middle`, `central`,
  `hanging`), `fill`, `fill-opacity`, `opacity` and `transform`, as attributes or in `style`, inherited from `g` and
  `svg` as SVG specifies.
- `font-family` names a declared family (the first in the list that is one); any other name (`sans-serif`, `Arial`)
  uses the body font. Bold is `font-weight` 600 and up or `bold`. `theme.fallbackFonts` applies.
- In the PDF the text is real text in the document's embedded fonts: it can be selected, searched and read aloud.
  The SVG pages (snapshots, playground) write it with the same fonts.
- Still unsupported, with a message: `tspan` and `textPath` ("one `<text>` per line"), several values in `x` or `y`,
  a stroke or a gradient on text, `letter-spacing`, `word-spacing`, `text-decoration`, `textLength` and vertical
  writing modes.

## Impact
- Specs: `svg-images` (text drawn; text no longer an unsupported element).
- Code: SVG parser (text content), style (font properties), converter (text at write time), `SvgImage.Write` with the
  painter's fonts, `DocumentResources` (fonts for SVG text), `SvgImageWriter` (text and fonts in the SVG pages), docs,
  `example/book` (a labelled figure).
- SVGs without text render to the same bytes.
