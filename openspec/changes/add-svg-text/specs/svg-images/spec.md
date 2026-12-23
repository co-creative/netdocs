## ADDED Requirements

### Requirement: Text in SVG images
The library SHALL draw an SVG `text` element as text in the template's fonts, with `x`, `y`, `dx`, `dy`,
`font-family`, `font-size`, `font-weight`, `font-style`, `text-anchor`, `dominant-baseline`, `fill`, `fill-opacity`,
`opacity` and `transform`, inherited as SVG specifies. `font-family` SHALL use the first declared family it names,
else the body font. `theme.fallbackFonts` SHALL apply. `tspan`, `textPath`, several `x` or `y` values, a stroke or a
gradient on text, `letter-spacing`, `word-spacing`, `text-decoration`, `textLength` and vertical writing modes SHALL
fail validation naming the element and its line.

#### Scenario: Chart label
- **WHEN** an SVG with `font-family="Inter, sans-serif"` has `<text x="100" y="20" text-anchor="middle" font-weight="600">2025</text>` and the template declares Inter with a bold face
- **THEN** the PDF shows the text "2025" in Inter's bold face, centred on x = 100 of the SVG

#### Scenario: Undeclared family
- **WHEN** a `text` element has `font-family="Arial"` and Arial isn't declared
- **THEN** the text is drawn in the body font

#### Scenario: tspan
- **WHEN** a `text` element contains a `tspan`
- **THEN** validation fails naming `tspan` and its line, and suggesting one `text` element per line

## MODIFIED Requirements

### Requirement: Unsupported SVG content fails validation
An SVG with an element or property outside the supported subset SHALL fail validation with an error naming the
image, the element or property and its line in the SVG. Metadata elements (`title`, `desc`, `metadata`) and
content in foreign namespaces SHALL be ignored.

#### Scenario: Clipping in an SVG
- **WHEN** an SVG contains a `clipPath` element
- **THEN** validation fails naming `clipPath` and its line

#### Scenario: Inkscape metadata
- **WHEN** an SVG saved by Inkscape contains `sodipodi:namedview` and `inkscape:` attributes
- **THEN** they are ignored and the drawing renders
