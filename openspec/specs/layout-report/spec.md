# layout-report Specification

## Purpose
TBD - created by archiving change add-layout-report. Update Purpose after archive.

## Requirements

### Requirement: Source of laid-out content
Every laid-out item SHALL carry the template line of the block it came from. Every text run SHALL carry source
segments: the character ranges of the run produced by a placeholder, each with the data path it was bound from, with
array indexes resolved for the record (`lines[3].description`). Fixed text SHALL be outside every segment. Tracking
SHALL NOT split runs or otherwise change the PDF bytes.

#### Scenario: Placeholder text in a table row
- **WHEN** a template's line 40 is a `:::table rowsFrom=lines` with a column `{{description}}` and the record has
  three lines
- **THEN** the report's text for the third row's description has line 40 and data path `lines[2].description`

#### Scenario: Placeholder inside a sentence
- **WHEN** line 12 reads `Dear {{ customer.name }},` and the name is `Alice`
- **THEN** the report has one text `Dear Alice,` on line 12 with one segment covering `Alice` (offset 5, length 5)
  and data path `customer.name`

#### Scenario: PDF unchanged
- **WHEN** an example renders before and after this change
- **THEN** the PDF bytes are identical

#### Scenario: Fixed heading
- **WHEN** line 3 of the body is `# Invoice`
- **THEN** the report's heading block has line 3, the text `Invoice` and no data path

### Requirement: Layout report
The library SHALL produce, for one record, a layout report holding the page size and, per page, the blocks in
reading order with their kind (heading, paragraph, list item, quote, code, table, table row, image, divider, header,
footer), box in points from the top-left corner, template line, data paths and text. The report SHALL be built from
the same layout that is painted, so its pages and boxes match the PDF.

#### Scenario: Report matches the PDF
- **WHEN** a record renders to two pages
- **THEN** the report has two pages, and every text it lists is found on the same page of the PDF (read with
  PdfPig)

#### Scenario: Layout without a PDF
- **WHEN** a caller calls `LayoutAsync` for a record
- **THEN** it gets the report and no PDF is written

### Requirement: Layout events
The report SHALL list layout events with their page, box, template line and data path: `OVERFLOW` (content wider or
taller than its box, or a word broken because it didn't fit the line), `PAGE_BREAK` (with the cause: content, an
explicit break, or keeping a heading with its next block), `HEADER_REPEATED`, `WIDOW` and `ORPHAN` (a single line of
a paragraph alone at the top or bottom of a page).

#### Scenario: Long name in a narrow column
- **WHEN** a table column 60 points wide gets a word 90 points wide from `customer.name`
- **THEN** the report has an `OVERFLOW` event on that page with the column's box, the table's line and data path
  `customer.name`

#### Scenario: No events for a clean document
- **WHEN** every example in `example/` is laid out with its sample data
- **THEN** no example has an `OVERFLOW` event

### Requirement: Stable JSON form
The report SHALL be written as JSON with a `reportVersion` field (1 for this change), property names in camelCase,
numbers in points rounded to two decimals, and a fixed order of properties and items, so that the same template,
data and assets give the same JSON on every OS and in the browser.

#### Scenario: Deterministic report
- **WHEN** the same record is laid out twice, on Windows and on Linux
- **THEN** the two JSON reports are byte-identical

### Requirement: Layout report in the CLI
`template render --report <path>` SHALL write one report per output file, named after the PDF with `.layout.json`
(a file path for one record, a directory for several), under the same `--force` rule as the PDFs.
`template layout --template <t> --data <d> [--record <n>]` SHALL print the report of one record (the first by
default, `--record` counting from 1) to stdout and write no file. Both return exit code 1 with the message on stderr when rendering fails.

#### Scenario: Report next to the PDF
- **WHEN** `template render --template invoice.md --data one.json --output invoice.pdf --report invoice.layout.json`
  runs
- **THEN** both files are written and the command returns 0

#### Scenario: Existing report without force
- **WHEN** the report file already exists and `--force` is not given
- **THEN** the command writes nothing and returns 1

#### Scenario: Second record
- **WHEN** `template layout --template invoice.md --data invoices.json --record 2` runs
- **THEN** it prints the report of the second record

#### Scenario: Record outside the data
- **WHEN** `--record 0`, or a number above the number of records, is given
- **THEN** it returns 1 and names the number of records, counted from 1

### Requirement: Caption kind
An image's caption SHALL be a block of kind `caption` in the layout report.

#### Scenario: Captioned image
- **WHEN** a template has a `:::image` with a body
- **THEN** the report lists an `image` and a `caption`
