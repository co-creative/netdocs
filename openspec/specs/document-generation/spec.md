# document-generation Specification

## Purpose
Lets applications generate PDFs in-process from a template and one record at a time, with assets from disk or
memory and output to a stream or byte array.

## Requirements

### Requirement: Parse once, render many
The library SHALL parse and validate a template once from a string, a file path or an embedded resource, and the
parsed template SHALL render any number of records. A parsed template SHALL be immutable and safe to render from
multiple threads concurrently.

#### Scenario: Concurrent renders
- **WHEN** one parsed template renders 50 different records on parallel threads
- **THEN** every PDF contains only its own record's values and no render fails

#### Scenario: Invalid template fails at parse time
- **WHEN** a template with an unsupported directive is parsed
- **THEN** parsing fails with an error naming the template and line, before any record is rendered

### Requirement: Record input
A record SHALL be accepted as a JSON object (`JsonElement`) or as any object, which is serialised with
System.Text.Json using camelCase property names. Placeholder lookup SHALL remain case-insensitive.

#### Scenario: Plain object as record
- **WHEN** a record of type `Quote { Number = "Q-1", Lines = [...] }` is rendered with a template using `{{ number }}`
- **THEN** the PDF contains "Q-1"

### Requirement: Output targets
Rendering SHALL be available as a method returning a `byte[]` and as an async method writing to a caller-provided
`Stream` that honours a `CancellationToken`. The library SHALL NOT close the caller's stream.

#### Scenario: Render to bytes
- **WHEN** a record is rendered to a byte array
- **THEN** the bytes form a valid PDF and nothing is written to disk

#### Scenario: Cancelled render
- **WHEN** the token is cancelled before rendering completes
- **THEN** the call ends with `OperationCanceledException` and the stream is left open

### Requirement: Asset providers
Images and fonts SHALL be loaded through an asset provider chosen at parse time: the template's directory by
default, an in-memory set of named assets, or the embedded resources of an assembly. An image path that is a `data:`
URI with a PNG or JPEG payload SHALL be decoded from the URI without the provider. A missing asset SHALL fail with
an error naming the path and the record.

#### Scenario: Image from the record
- **WHEN** a template has `:::image path="{{ qrImage }}"` and the record's `qrImage` is a PNG `data:` URI
- **THEN** the PDF contains that image

#### Scenario: Fonts from embedded resources
- **WHEN** a template declares a font family whose files are embedded resources of the calling assembly
- **THEN** rendering embeds that font without touching the file system

### Requirement: Render settings
Rendering SHALL accept settings that override the template's culture and set the document creation date; without
them the template's values and the deterministic defaults apply.

#### Scenario: Culture override
- **WHEN** a template with `culture: nl-BE` is rendered with settings culture `fr-BE`
- **THEN** formatted values use French (Belgium) conventions

### Requirement: Errors identify their source
Every binding, validation or asset error SHALL state the template name, the line where it applies, and the record
(index or caller-supplied identifier).

#### Scenario: Missing field
- **WHEN** a record lacks a field the template uses
- **THEN** the error message contains the template name, the line number and the field path

### Requirement: Rendering without data
`netpdf template render`, `check`, `snapshot` and `layout` SHALL accept a missing `--data`, and then render one empty
record, as with the data `[{}]`.

#### Scenario: A book
- **WHEN** `netpdf template render --template book.md --output book.pdf` runs without `--data`
- **THEN** it writes book.pdf from one empty record and exits with 0

### Requirement: Public API shape
Every public type SHALL be in the namespace `Net.Code.Pdf.Templating`. Types that only the library produces (reports, diagnostics,
warnings, fixes, validation results, rendered documents) SHALL have no public constructor, so that a property can be added
without breaking callers.

#### Scenario: One using line
- **WHEN** a program uses `DocumentTemplate`, `RenderSettings` and `DirectoryAssetProvider`
- **THEN** `using Net.Code.Pdf.Templating;` is enough

### Requirement: Validation diagnostics
`DocumentTemplate.Validate` SHALL give each error both as text and as a diagnostic with its code, message and template line.

#### Scenario: Missing field
- **WHEN** a sample record lacks a required field used on line 12
- **THEN** the result has a diagnostic with line 12 and the message

### Requirement: Images read once per run
Rendering one record with `DocumentTemplate` SHALL read each image from its asset provider at most once. A run, which is one `netpdf template render` command or one enumeration of
`DocumentTemplate.RenderAll`, SHALL read an image whose path is fixed in the template at most once for all its documents, and SHALL release it when
the run ends, also after an error or when the caller stops early. An image whose path has a placeholder SHALL NOT be kept after its document. The
PDFs SHALL have the same bytes as when each record is rendered alone.

#### Scenario: Logo in a merge
- **WHEN** a run renders 1,000 records with a template that has a logo
- **THEN** the logo is read once

#### Scenario: Logo replaced
- **WHEN** the logo's file is replaced after a run and another run starts with the same `DocumentTemplate`
- **THEN** the documents of the second run have the new logo

#### Scenario: Image from the record
- **WHEN** a run renders 1,000 records with `:::image path="{{ photo }}"`
- **THEN** no photo is kept for the next document

### Requirement: Render all records
`DocumentTemplate.RenderAll` SHALL render a sequence of records one by one, in order and only when the caller asks for the next document, with
optional settings per record. A record that fails SHALL end the run with a `DocumentTemplateException` that names the record.

#### Scenario: Settings per record
- **WHEN** the settings give each record its own attachment
- **THEN** each PDF has only the attachment of its record

#### Scenario: Stop early
- **WHEN** the caller stops after the second of ten records
- **THEN** the third record is not rendered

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
