## MODIFIED Requirements

### Requirement: Tables across pages
Tables SHALL lay out columns with the declared widths (remaining width shared by columns without a width, scaled
down when the total exceeds the content width), wrap cell text (with inline styles), align cells per column as the
pipe table's delimiter row says, shade alternate rows when zebra is on, and repeat the header row at the top of
every page the table continues on. A row that fits on an empty page SHALL NOT be split, unless the table has `splitRows`. A row
that doesn't fit on an empty page SHALL be split between lines; a header row that doesn't fit SHALL be a rendering error.

#### Scenario: Header row repeats
- **WHEN** a table with 120 rows spans three pages
- **THEN** each of the three pages starts the table part with the header row

#### Scenario: Right-aligned amounts
- **WHEN** a column's delimiter is `---:`
- **THEN** the right edge of every value in that column lies at the column's right padding edge

## ADDED Requirements

### Requirement: Split table rows
A split row SHALL break all its cells at the same height, with at least two lines of the row on each page where there is room, no text
lost or repeated, and the row's fill, borders and padding on every part. In a tagged PDF the parts SHALL be one row element.

#### Scenario: A row taller than a page
- **WHEN** a cell has 100 lines and a page holds 40
- **THEN** the row is on three pages, each with the header row, and the text is complete and in order

#### Scenario: splitRows
- **WHEN** a table has `splitRows=true` and five of a row's ten lines fit on the page
- **THEN** five lines are on the page and five on the next

#### Scenario: Without splitRows
- **WHEN** a ten-line row doesn't fit in the room left but fits on a page
- **THEN** it starts the next page
