## MODIFIED Requirements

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

## ADDED Requirements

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
