## Purpose

Lets callers produce archival PDFs (PDF/A-2b, PDF/A-3b) and embed arbitrary associated files, such as the
structured data a document was generated from, without the library knowing their format.

## ADDED Requirements

### Requirement: Conformance level
Rendering SHALL accept a conformance level of none (default), PDF/A-2b or PDF/A-3b. A conformant PDF SHALL embed all
fonts, include an sRGB output intent and XMP metadata declaring the level, and pass veraPDF validation for that
level. A document that can't conform SHALL fail validation before rendering, naming the cause.

#### Scenario: PDF/A-3b passes validation
- **WHEN** the invoice example with a declared TrueType font is rendered as PDF/A-3b
- **THEN** veraPDF reports it compliant with PDF/A-3b

#### Scenario: Standard font blocks conformance
- **WHEN** a template using the standard font Helvetica is rendered as PDF/A-2b
- **THEN** validation fails stating that every font must be embedded and naming Helvetica

### Requirement: File attachments
With PDF/A-3b, or without a conformance level, a caller SHALL be able to attach any number of files, each with a
file name, content, MIME type, relationship (`Source`, `Data`, `Alternative`, `Supplement`, `Unspecified`), optional
description and optional modification date. Each attachment SHALL appear in the document's attachment list,
SHALL be associated with the document, and SHALL be extractable byte-for-byte. Attachments with PDF/A-2b SHALL be
rejected (PDF/A-2 doesn't allow arbitrary embedded files). Two attachments with the same file name SHALL be
rejected.

#### Scenario: Structured data travels with the invoice
- **WHEN** a UBL `invoice.xml` is attached as `application/xml` with relationship `Alternative` to a PDF/A-3b render
- **THEN** a PDF reader lists `invoice.xml`, extracting it returns the original bytes, and veraPDF reports the file
  compliant

#### Scenario: Attachment with PDF/A-2b
- **WHEN** a caller attaches a file and requests PDF/A-2b
- **THEN** rendering fails stating that attachments require PDF/A-3b or no conformance level

### Requirement: Custom XMP metadata
A caller SHALL be able to supply XMP metadata (including extension schema descriptions) that is merged into the
document's XMP packet; the library's own entries (conformance, title, dates, producer) SHALL take precedence on
conflict.

#### Scenario: Profile metadata
- **WHEN** a caller supplies an XMP fragment with a custom namespace property `ex:DocumentType = INVOICE`
- **THEN** the PDF's XMP packet contains that property next to the PDF/A identification

### Requirement: Deterministic archival output
Rendering the same input with the same conformance level, attachments and metadata SHALL produce byte-identical
PDFs.

#### Scenario: Same archive twice
- **WHEN** a PDF/A-3b invoice with one attachment is rendered twice with identical input and creation date
- **THEN** both files are byte-identical

### Requirement: CLI conformance option
`template render` SHALL accept `--conformance pdfa-2b|pdfa-3b` and apply it to every rendered record.

#### Scenario: CLI renders PDF/A
- **WHEN** `netpdf template render ... --conformance pdfa-3b` runs on a template with embedded fonts
- **THEN** every output file declares PDF/A-3b and the command exits with 0
