## MODIFIED Requirements

### Requirement: Explicit, embedded fonts
A template SHALL be able to declare font families with font files for regular, bold, italic and bold italic
(paths relative to the template; missing styles fall back to the regular file): TrueType, OpenType with CFF outlines,
WOFF or WOFF2, recognised by their content. Declared fonts SHALL be embedded in the PDF. A font name that is not
declared SHALL resolve to the matching PDF standard font (Helvetica, Times, Courier, with Arial as an alias of
Helvetica), and any other name SHALL fail validation. The renderer SHALL NOT read fonts from the operating system.
Where the runtime can't decode WOFF2 (the browser), such a font SHALL fail validation with a message to convert it.

#### Scenario: Accented text with a declared font
- **WHEN** a template declares a font family from a TrueType file and renders "Factuur € 1.234,50 café garçon"
- **THEN** the PDF embeds that font and the extracted text equals the input

#### Scenario: Unknown font name
- **WHEN** `theme.fontName` is "Brand Sans" and no font family with that name is declared
- **THEN** validation fails with an error naming the font

#### Scenario: OpenType CFF font
- **WHEN** a template declares a `.otf` font with CFF outlines and renders "café"
- **THEN** the PDF embeds it as a CIDFontType0 font and the extracted text equals the input

#### Scenario: WOFF2 font
- **WHEN** a template declares a `.woff2` font and renders outside the browser
- **THEN** the text renders as with the same font as `.ttf`

### Requirement: Links
A link SHALL be drawn in the accent colour and SHALL be clickable: each line a link covers SHALL get a link
annotation over its text, with the print flag and no border: a URI action for `http`, `https` and `mailto`, a
destination on the target's page and position for an internal link (`#id`). Links SHALL be allowed in PDF/A-2b and
PDF/A-3b output.

#### Scenario: Link across a line break
- **WHEN** a link's text wraps over two lines
- **THEN** the page has two link annotations with the same URI, one over each line's part

#### Scenario: Link in an archival PDF
- **WHEN** a template with links renders as PDF/A-2b
- **THEN** veraPDF reports the file as compliant

#### Scenario: Internal link
- **WHEN** a link on page 1 names a heading on page 3
- **THEN** its annotation's destination is page 3, at the heading's top

## ADDED Requirements

### Requirement: Page sizes
Every page SHALL have the size of `page.size` or of `page.widthCm` and `page.heightCm`; margins, bands and positioned
blocks SHALL keep their meaning on it.

#### Scenario: A5
- **WHEN** `page.size: A5`
- **THEN** every MediaBox is 419.53 × 595.28 points

### Requirement: Footnote layout
A footnote reference SHALL be drawn at 0.65 times the text size with its baseline raised by 0.35 times the size, and
SHALL be a link to its note. A note SHALL start with its number, its text hanging under the number.

#### Scenario: Superscript marker
- **WHEN** a 10 pt paragraph has a reference to note 1
- **THEN** the "1" is a 6.5 pt run 3.5 pt above the line's baseline, linked to the note's page

### Requirement: Existing documents unchanged
A template that uses none of heading links, footnotes, `:::toc` or `outline` SHALL render to the same bytes as
before.

#### Scenario: Example unchanged
- **WHEN** the invoice example renders
- **THEN** its bytes equal those of the previous version
