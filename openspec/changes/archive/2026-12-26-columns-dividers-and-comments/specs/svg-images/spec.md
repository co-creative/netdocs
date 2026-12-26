## MODIFIED Requirements

### Requirement: Text in SVG images
The library SHALL draw an SVG `text` element and its `tspan` elements as text in the template's fonts, with `x`, `y`, `dx`, `dy`,
`font-family`, `font-size`, `font-weight`, `font-style`, `text-anchor`, `dominant-baseline`, `fill`, `fill-opacity`,
`opacity` and `transform`, inherited as SVG specifies. `font-family` SHALL use the first declared family it names,
else the body font. `theme.fallbackFonts` SHALL apply. Whitespace SHALL be collapsed over the whole text, and `text-anchor` SHALL
place each part from one `x` or `y` to the next by itself. `textPath`, several `x` or `y` values, a
gradient on text, `letter-spacing`, `word-spacing`, `text-decoration`, `baseline-shift`, `textLength`, `opacity` on a `tspan` and
vertical writing modes SHALL fail validation naming the element and its line.

#### Scenario: Chart label
- **WHEN** an SVG with `font-family="Inter, sans-serif"` has `<text x="100" y="20" text-anchor="middle" font-weight="600">2025</text>` and the template declares Inter with a bold face
- **THEN** the PDF shows the text "2025" in Inter's bold face, centred on x = 100 of the SVG

#### Scenario: Undeclared family
- **WHEN** a `text` element has `font-family="Arial"` and Arial isn't declared
- **THEN** the text is drawn in the body font

#### Scenario: tspan
- **WHEN** a `text` with `text-anchor="middle"` holds two `tspan` elements with the same `x`, the second with `dy="1.2em"`
- **THEN** the second is a line below the first, and each is centred on `x`

#### Scenario: A word in another colour
- **WHEN** a `text` holds `A <tspan fill="red">red</tspan> word`
- **THEN** the three words are on one line with their spaces, the second in red
