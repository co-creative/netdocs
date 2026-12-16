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

### Requirement: Completion in the template editor
The template editor SHALL offer completions, on request (Ctrl+Space) and while typing, for front-matter keys and
their known values, directive names after `:::`, the attributes of the directive on the current line and their
known values, field paths inside `{{ }}`, in `rowsFrom` and in `:::if` conditions, and filter names after `|` with
their arguments. Field paths SHALL come from the template's `data:` declaration when it has one, else from the
first record of the sample data, else from the shape inferred from the template; inside a data-driven table the
item's fields SHALL come first. A bare `:::` line inside an open directive closes it: while typing it SHALL offer
nothing, so Enter ends the line; on request it SHALL offer the directive names.

#### Scenario: Directive names
- **WHEN** the user types `:::` at the start of a line in the body
- **THEN** the editor offers `paragraph`, `image`, `table`, `if`, `spacer` and `pageBreak`

#### Scenario: Closing line while typing
- **WHEN** a `:::if` block is open and the user types `:::` at the start of a line
- **THEN** the editor offers nothing, and Enter ends the line

#### Scenario: Closing line on request
- **WHEN** a `:::if` block is open, a line reads `:::` and the user presses Ctrl+Space at its end
- **THEN** the editor offers `paragraph`, `image`, `table`, `if`, `spacer` and `pageBreak`

#### Scenario: Fields from the sample data
- **WHEN** the sample data's first record has `customer` with `name` and the user types `{{ customer.`
- **THEN** the editor offers `name`

#### Scenario: Row fields first
- **WHEN** the cursor is in the body row of a `:::table rowsFrom=lines` and the user types `{{ `
- **THEN** the fields of the items of `lines` are offered before the record's fields

#### Scenario: Filters
- **WHEN** the user types `{{ total | `
- **THEN** the editor offers `number`, `currency`, `percent`, `date` and `default`

### Requirement: Inline diagnostics
The editors SHALL mark errors and warnings at their line as the user types, with the message on hover and in a
list under the editors: template errors and warnings in the template editor; invalid JSON, and records that fail the
template's `data:` declaration, in the data editor. The preview SHALL keep rendering as before.

#### Scenario: Misspelt directive attribute
- **WHEN** the template has `:::table rowsfrom=lines`
- **THEN** that line is marked, and its message suggests `rowsFrom`

#### Scenario: Invalid JSON
- **WHEN** the data lacks a closing bracket
- **THEN** the data editor marks the line where the JSON stops being valid

### Requirement: Snippets
The playground SHALL offer an Insert menu, and matching snippet completions, that insert a data-driven table, a
static table, a `:::if` block, an image, a positioned paragraph, a spacer, a page break, a list, a code block, a link
and a `data:` declaration at the cursor, with the parts to fill in selected in turn by Tab.

#### Scenario: Insert a data-driven table
- **WHEN** the user picks "Table from data" in the Insert menu
- **THEN** a `:::table rowsFrom=...` block with a header row, a delimiter row and one row is inserted, and the
  array name is selected for typing

### Requirement: Editor bundle
The editor code SHALL be served from the site itself (no CDN), as a prebuilt bundle committed with the licence files
of the packages it contains, and the repository SHALL hold the pinned package list and the script that rebuilds it.

#### Scenario: Offline after load
- **WHEN** the playground is opened and the network then goes away
- **THEN** editing, completion and rendering keep working

