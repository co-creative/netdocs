# pdf-rendering Specification

## Purpose
How the layout engine turns blocks into pages: text flow, pagination, tables, header and footer, fonts, images, deterministic and extractable output.
## Requirements
### Requirement: Flowing text layout
The renderer SHALL wrap heading and paragraph text to the available width at word boundaries, honour explicit
line breaks, and apply the block's alignment (left, center, right, justify). A word wider than the line SHALL be
broken at the character that no longer fits. Justified paragraphs SHALL leave their last line left-aligned.

#### Scenario: Long paragraph wraps within the margins
- **WHEN** a paragraph is longer than one line at the page's content width
- **THEN** every line of the rendered text lies within the left and right margins, and no words are lost

#### Scenario: Justified paragraph
- **WHEN** a paragraph with alignment justify spans three lines
- **THEN** the first two lines end at the right margin and the last line starts at the left margin without extra
  word spacing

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
down when the total exceeds the content width), wrap cell text, align cells per column, shade alternate rows when
zebra is on, and repeat the header row at the top of every page the table continues on. A row SHALL NOT be split
across pages; a single row taller than a page SHALL be a rendering error naming the table and row.

#### Scenario: Header row repeats
- **WHEN** a table with 120 rows spans three pages
- **THEN** each of the three pages starts the table part with the header row

#### Scenario: Right-aligned amounts
- **WHEN** a column is declared with align right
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
Image blocks SHALL accept PNG and JPEG files, sized by width and/or height with the aspect ratio kept unless
disabled, either flowing (with alignment) or at an absolute position. Other formats SHALL fail validation.

#### Scenario: BMP rejected
- **WHEN** an image block refers to a .bmp file
- **THEN** validation fails with an error stating that only PNG and JPEG are supported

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

