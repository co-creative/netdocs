## ADDED Requirements
### Requirement: One merged document
`DocumentTemplate.RenderMerged` and `netpdf template render --merged` SHALL render all records, in order, into one PDF in which every document starts on a
new page, keeps its own page numbers, and has the same visible pages as when its record is rendered alone. Each font file and each distinct image SHALL
be embedded at most once. The same input SHALL give the same bytes.

#### Scenario: Merge of invoices
- **WHEN** 500 one-page invoices with two fonts and a logo are rendered into one document
- **THEN** the PDF has 500 pages, two embedded fonts and one image, and every page says "Page 1 of 1"

#### Scenario: A record fails
- **WHEN** the third of ten records misses a value
- **THEN** the call fails with an error that names the third record, and no file is written

#### Scenario: No records
- **WHEN** there are no records
- **THEN** the call fails with an error that says so

### Requirement: Double-sided printing
With `MergeSettings.DoubleSided` or `--double-sided`, a merged document SHALL have an empty page after every document with an odd number of pages, except the
last.

#### Scenario: Odd number of pages
- **WHEN** documents of 1, 2 and 3 pages are merged for double-sided printing
- **THEN** they start on pages 1, 3 and 5, and the PDF has 7 pages

### Requirement: A merged document is for printing
A merged document SHALL have no PDF/A or PDF/UA identification, tags, outline, link annotations or attachments, also when the template declares them. Record
settings or command options that ask for one of them SHALL be an error.

#### Scenario: Template with PDF/A
- **WHEN** records are merged with a template that has `conformance: pdfa-3b`
- **THEN** the PDF is written without PDF/A identification

#### Scenario: Attachment in the settings
- **WHEN** the settings of a record have an attachment
- **THEN** the call fails with an error that says that a merged document can't have attachments
