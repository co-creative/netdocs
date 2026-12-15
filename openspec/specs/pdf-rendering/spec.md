# pdf-rendering Specification

## Purpose
How the layout engine turns blocks into pages: text flow, pagination, tables, header and footer, fonts, images, deterministic and extractable output.
## Requirements
### Requirement: Flowing text layout
The renderer SHALL wrap heading and paragraph text to the available width at word boundaries, honour hard line
breaks, and apply the block's alignment (left, center, right, justify). A line SHALL be able to mix styles: regular,
italic, bold, bold italic, code (the code font) and links (the accent colour). Each piece SHALL be measured in its
own face, and a word SHALL stay whole across a change of style. A word wider than the line SHALL be broken at the
character that no longer fits. Justified paragraphs SHALL leave their last line, and every line that ends in a hard
line break, unstretched.

#### Scenario: Long paragraph wraps within the margins
- **WHEN** a paragraph is longer than one line at the page's content width
- **THEN** every line of the rendered text lies within the left and right margins, and no words are lost

#### Scenario: Justified paragraph
- **WHEN** a paragraph with alignment justify spans three lines
- **THEN** the first two lines end at the right margin and the last line starts at the left margin without extra
  word spacing

#### Scenario: Mixed styles in one line
- **WHEN** a paragraph reads ``Total **due** in *30* days, see `ref` `` (with `ref` as a code span)
- **THEN** one line holds runs in regular, bold, italic and the code font, and the extracted text is
  "Total due in 30 days, see ref"

#### Scenario: Hard line break
- **WHEN** a paragraph line ends with a backslash or two spaces and is followed by another line
- **THEN** the text after it starts on a new line

### Requirement: Pagination
Blocks SHALL flow from page to page: when a block does not fit in the remaining space it SHALL continue on (or
move to) the next page, and a page-break block SHALL start a new page. Positioned blocks SHALL be drawn at their
absolute position on the current page and SHALL NOT affect the flow.

#### Scenario: Paragraphs continue on the next page
- **WHEN** the paragraphs of a document need more than one page
- **THEN** the PDF has as many pages as needed and the text continues in order

#### Scenario: Positioned block does not move the flow
- **WHEN** a paragraph positioned at left 2 cm, top 3 cm precedes a flowing heading
- **THEN** the heading starts at the top margin of the page as if the positioned block were absent

### Requirement: Tables across pages
Tables SHALL lay out columns with the declared widths (remaining width shared by columns without a width, scaled
down when the total exceeds the content width), wrap cell text (with inline styles), align cells per column as the
pipe table's delimiter row says, shade alternate rows when zebra is on, and repeat the header row at the top of
every page the table continues on. A row SHALL NOT be split across pages; a single row taller than a page SHALL be
a rendering error naming the table and row.

#### Scenario: Header row repeats
- **WHEN** a table with 120 rows spans three pages
- **THEN** each of the three pages starts the table part with the header row

#### Scenario: Right-aligned amounts
- **WHEN** a column's delimiter is `---:`
- **THEN** the right edge of every value in that column lies at the column's right padding edge

### Requirement: Page header and footer
The renderer SHALL draw the theme's header text at the top and the footer text plus "page X / Y" at the bottom
of every page, where Y is the final page count.

#### Scenario: Page count on every page
- **WHEN** a document renders to 3 pages
- **THEN** the footers read "1 / 3", "2 / 3" and "3 / 3"

### Requirement: Explicit, embedded fonts
A template SHALL be able to declare font families with TrueType files for regular, bold, italic and bold italic
(paths relative to the template; missing styles fall back to the regular file). Declared fonts SHALL be embedded
in the PDF. A font name that is not declared SHALL resolve to the matching PDF standard font (Helvetica, Times,
Courier, with Arial as an alias of Helvetica), and any other name SHALL fail validation. The renderer SHALL NOT
read fonts from the operating system.

#### Scenario: Accented text with a declared font
- **WHEN** a template declares a font family from a TrueType file and renders "Factuur € 1.234,50 café garçon"
- **THEN** the PDF embeds that font and the extracted text equals the input

#### Scenario: Unknown font name
- **WHEN** `theme.fontName` is "Brand Sans" and no font family with that name is declared
- **THEN** validation fails with an error naming the font

### Requirement: Images
Image blocks SHALL accept PNG, JPEG and SVG files, sized by width and/or height with the aspect ratio kept unless
disabled, either flowing (with alignment) or at an absolute position. Other formats SHALL fail validation.

#### Scenario: BMP rejected
- **WHEN** an image block refers to a .bmp file
- **THEN** validation fails with an error stating that only PNG, JPEG and SVG are supported

#### Scenario: SVG logo
- **WHEN** an image block refers to an SVG file with a `viewBox` and a width of 3 cm is given
- **THEN** the image is drawn 3 cm wide with the height following the `viewBox` aspect ratio

### Requirement: Platform independence
Rendering the same template and data SHALL produce the same layout on Windows, Linux and macOS, and in the browser
(Blazor WebAssembly), without native libraries. The library SHALL use no API that the browser doesn't support.

#### Scenario: Linux CI renders the examples
- **WHEN** the test suite runs on a Linux runner
- **THEN** the shipped examples render and their text reads back correctly

#### Scenario: Browser renders the same bytes
- **WHEN** the invoice example is rendered in Blazor WebAssembly with the same template, data and assets
- **THEN** the PDF is byte-identical to the one rendered on the desktop

#### Scenario: Browser-unsupported API
- **WHEN** library code calls an API that is unsupported on the browser platform
- **THEN** the build fails

### Requirement: Deterministic output
Rendering the same template, data, assets and options twice SHALL produce byte-identical PDFs. The creation date
SHALL be a fixed value unless the caller supplies one, and the document ID SHALL be derived from the content.

#### Scenario: Two renders, same bytes
- **WHEN** the invoice example is rendered twice with the same input
- **THEN** both PDF files are byte-identical

### Requirement: Extractable text
Text SHALL be written so that standard text extraction returns it in reading order with spaces between words.

#### Scenario: Read back with spaces
- **WHEN** a paragraph "Thank you for your trust." is rendered and the page text is extracted
- **THEN** the extracted text contains "Thank you for your trust."

### Requirement: Lists and block quotes
Bullet and ordered lists SHALL be rendered with a marker (`•` at the first level, `–` at the second, then
alternating; ordered lists with their start number and delimiter) and the item content indented, continuation
lines hanging under the text. Nested lists SHALL indent further. Loose lists SHALL separate items by the paragraph
gap; tight lists SHALL NOT. Block quotes SHALL be indented with a rule in the accent colour along their left side.
Lists and quotes SHALL split across pages between lines, and a marker SHALL stay with its item's first line.

#### Scenario: Nested list
- **WHEN** a bullet list has an item with a nested bullet list
- **THEN** the nested items start further right with `–` markers, and every item's text extracts in order

#### Scenario: Ordered list with a start number
- **WHEN** an ordered list starts with `3.`
- **THEN** its items are numbered 3, 4 and 5, right-aligned in one column

#### Scenario: Quote across a page break
- **WHEN** a block quote starts near the bottom of a page and continues on the next
- **THEN** both parts are indented and both have the left rule

### Requirement: Code blocks
Fenced and indented code blocks SHALL be set in the code font (`theme.codeFontName`, default Courier) on a light grey
background, with spaces kept and no justification. A line too long for the width SHALL break at the character that
no longer fits.

#### Scenario: Code in an archival PDF without a declared code font
- **WHEN** a template with a code span renders as PDF/A-2b and `theme.codeFontName` is a standard font
- **THEN** validation fails stating that PDF/A needs an embedded (declared) font

#### Scenario: Spaces kept
- **WHEN** a fenced code block contains `a   b` with three spaces
- **THEN** the PDF shows the three spaces, in the code font

### Requirement: Links
A link SHALL be drawn in the accent colour and SHALL be clickable: each line a link covers SHALL get a link
annotation over its text, with a URI action and the print flag, and no border. Links SHALL be allowed in PDF/A-2b
and PDF/A-3b output.

#### Scenario: Link across a line break
- **WHEN** a link's text wraps over two lines
- **THEN** the page has two link annotations with the same URI, one over each line's part

#### Scenario: Link in an archival PDF
- **WHEN** a template with links renders as PDF/A-2b
- **THEN** veraPDF reports the file as compliant
