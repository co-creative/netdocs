# playground Specification

## Purpose
The playground at https://jhgbrt.github.io/netpdf/playground/: edit a template and JSON data and see the PDF that the library renders in the browser.
## Requirements
### Requirement: Live rendering in the browser
The site SHALL offer a playground at `/playground/` that renders a template and JSON data to a PDF in the browser,
with the library built from the same commit, and shows the PDF next to the editors. It SHALL render again shortly after the user
stops typing and show template and data errors with the library's message instead of the preview.

#### Scenario: Edit and see the PDF
- **WHEN** the user changes the template text
- **THEN** the preview shows the PDF rendered from the new text

#### Scenario: Invalid template
- **WHEN** the template has an error
- **THEN** the playground shows the error message, naming the line, and keeps the page usable

### Requirement: Samples and assets
The playground SHALL offer samples taken from the repository's examples (at least the quick-start quote, the
invoice and the typography sample), and SHALL resolve the fonts and images they reference. Every sample SHALL
render without errors.

#### Scenario: Pick the invoice sample
- **WHEN** the user picks the invoice sample
- **THEN** the template, the data and the preview show the invoice with the Lato font and the logo

### Requirement: Share links
The playground SHALL keep its state in the address: a sample name, or the template and data text compressed into
the query string, and the conformance level. Opening such an address SHALL restore that state.

#### Scenario: Copy a link
- **WHEN** the user edits a sample and copies the link
- **THEN** opening the link shows the edited template and data

### Requirement: Download
The playground SHALL let the user download the rendered PDF.

#### Scenario: Download the preview
- **WHEN** the user clicks Download
- **THEN** the browser saves the PDF that the preview shows

