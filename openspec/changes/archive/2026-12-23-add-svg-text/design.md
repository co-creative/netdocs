# Design

### Measuring and writing
A text's position depends on its width (`text-anchor`) and its fonts, and a glyph has to be in the document's subset
of its font. So the SVG is converted twice when it has text: when it is read (`SvgImage.Create`, given the
document's fonts), the text is laid out into runs (face, characters, position, width) and checked; when the PDF
painter writes the image, the drawing is converted again with the runs, the text shown with the painter's fonts
(which records the glyphs for the subsets), and the forms get a `/Font` resource. An SVG without text keeps its one
conversion and its bytes. The validation pass, without fonts, checks the text's attributes but doesn't measure it;
a character no font has fails when the document is laid out, naming the image and the SVG line.

### Fonts
`font-family` is a list; the first name that is a declared family is used, else the body font (`theme.fontName`).
Generic names and names of fonts that aren't declared fall back to the body font rather than failing, because
charts name a CSS stack (`Inter, sans-serif`, `Arial`). A standard font is used only when it is the body font, which
PDF/A already rejects. Each character the face lacks goes through `theme.fallbackFonts` as in the body.

### Coordinates
The text is drawn in the element's user space, the y axis flipped back for the glyphs (`Tm 1 0 0 -1 x y`), so a
`rotate()` on the text or a group turns it as in a browser. `font-size` is in user units (px; `pt`, `em` and `%` of
the parent size too). XML whitespace is collapsed as SVG does by default: line breaks and tabs become spaces, runs of
spaces one, and the ends are trimmed.

### SVG pages
An SVG image on an SVG page is a `data:` URI, which can't use the page's `@font-face` rules; it gets its own, with a
subset of the characters it writes, and each run is a `<text>` with its computed position and width
(`textLength`), so the page shows what the PDF shows.

### Rejected
- `tspan`: multi-line labels are separate `<text>` elements in the charts we have; `tspan` positioning (inherited
  lists, `dy` chains) can follow.
- Converting text to outlines: no selectable text, and CFF outlines would need an interpreter.
