## ADDED Requirements
### Requirement: Images read once per run
A render SHALL read each image from its asset provider at most once. A run, which is one `netpdf template render` command or one enumeration of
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
- **THEN** the photo is read once per document, and no photo is kept after its document

### Requirement: Render all records
`DocumentTemplate.RenderAll` SHALL render a sequence of records one by one, in order and only when the caller asks for the next document, with
optional settings per record. A record that fails SHALL end the run with a `DocumentTemplateException` that names the record.

#### Scenario: Settings per record
- **WHEN** the settings give each record its own attachment
- **THEN** each PDF has only the attachment of its record

#### Scenario: Stop early
- **WHEN** the caller stops after the second of ten records
- **THEN** the third record is not rendered
