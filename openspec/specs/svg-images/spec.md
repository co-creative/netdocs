# svg-images Specification

## Purpose
SVG images drawn as PDF vector graphics: a static subset of SVG (shapes, paths, paint, gradients, transforms),
parsed safely, with everything outside the subset rejected naming the element and its line.

## Requirements

### Requirement: SVG drawn as vectors
An SVG image SHALL be written as vector content (a PDF form XObject), not as pixels, and embedded once however
often it is used. Rendering the same SVG SHALL give the same bytes on every platform, the browser included.

#### Scenario: Zoomed logo stays sharp
- **WHEN** a template places an SVG logo and the PDF is read back
- **THEN** the page uses a form XObject with path operators and contains no image XObject for the logo

#### Scenario: Same SVG twice
- **WHEN** the same SVG file is used on two pages
- **THEN** the PDF contains one form XObject referenced from both pages

### Requirement: Supported SVG subset
The library SHALL draw the elements `svg`, `g`, `defs`, `use` (same-file references), `path`, `rect`, `circle`,
`ellipse`, `line`, `polyline` and `polygon`, with transforms, `viewBox` and `preserveAspectRatio`, and the
properties `fill`, `stroke`, `stroke-width`, `stroke-linecap`, `stroke-linejoin`, `stroke-miterlimit`,
`stroke-dasharray`, `stroke-dashoffset`, `fill-rule`, `opacity`, `fill-opacity`, `stroke-opacity`, `color`,
`display` and `visibility`, given as attributes or in a `style` attribute, inherited as SVG specifies.

#### Scenario: Path with arcs and a transform
- **WHEN** an SVG has a `path` with arc commands inside a `g` with `transform="rotate(30)"`
- **THEN** the PDF draws the rotated path with the arcs approximated by Bézier curves

#### Scenario: Semi-transparent fill
- **WHEN** a shape has `fill-opacity="0.5"`
- **THEN** the shape is filled through a graphics state with a fill alpha of 0.5

### Requirement: SVG gradients
The library SHALL paint `fill` and `stroke` values that reference a `linearGradient` or `radialGradient` (`url(#id)`,
with an optional fallback colour) as PDF axial or radial shadings, honouring the stops (`offset`, `stop-color`,
`stop-opacity`), `gradientUnits`, `gradientTransform`, `x1`/`y1`/`x2`/`y2`, `cx`/`cy`/`r`/`fx`/`fy`/`fr` and `href`
inheritance between gradients, with `spreadMethod="pad"`. A gradient with `spreadMethod` `repeat` or `reflect`, or
with stop opacity that differs between stops, SHALL fail validation naming the gradient.

#### Scenario: Linear gradient fill
- **WHEN** a rectangle is filled with a linear gradient from red to blue
- **THEN** the PDF fills it through a shading pattern with an axial shading whose function runs from red to blue

#### Scenario: Radial gradient in user space
- **WHEN** a circle is filled with a radial gradient with `gradientUnits="userSpaceOnUse"` and a `gradientTransform`
- **THEN** the PDF uses a radial shading whose pattern matrix combines the element and gradient transforms

#### Scenario: Repeating gradient
- **WHEN** a gradient has `spreadMethod="repeat"`
- **THEN** validation fails naming the gradient and `spreadMethod`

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

### Requirement: Safe SVG parsing
SVG parsing SHALL skip a document type declaration without processing it, SHALL refuse entity references and
external references, and SHALL fail validation when the file exceeds the size, element, path-command, nesting or
`use`-depth limits (counted after `use` expansion), or when `use` references form a cycle.

#### Scenario: Plain DOCTYPE
- **WHEN** an SVG starts with the usual `<!DOCTYPE svg PUBLIC ...>` line that editors write
- **THEN** the declaration is ignored, nothing is fetched, and the drawing renders

#### Scenario: Entity expansion
- **WHEN** an SVG declares entities in its DTD and uses them
- **THEN** validation fails without expanding the entities or reading external files

#### Scenario: Expansion through use
- **WHEN** nested `use` elements would instantiate more elements than the limit
- **THEN** validation fails naming the limit

#### Scenario: External reference
- **WHEN** a `use` element refers to another file or a URL
- **THEN** validation fails naming the reference

### Requirement: SVG in archival PDFs
An SVG image SHALL be allowed in PDF/A-2b and PDF/A-3b output, and the result SHALL pass veraPDF validation.

#### Scenario: PDF/A-3b with an SVG logo
- **WHEN** a template with an SVG logo is rendered with conformance PDF/A-3b
- **THEN** veraPDF reports the file compliant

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
