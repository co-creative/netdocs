## MODIFIED Requirements

### Requirement: Live rendering in the browser
The site SHALL offer a playground at `/playground/` that renders a template and JSON data in the browser, with the
library built from the same commit, and shows the record's pages next to the editors as SVG drawn from the same layout
as the PDF. It SHALL render again shortly after the user stops typing, update only the pages that changed, keep the
scroll position, and show template and data errors with the library's message instead of the preview. Declared fonts
SHALL be embedded once for all pages. When the document uses a standard font, the preview SHALL show a note that
standard-font glyphs are approximate in the preview. A "PDF" tab SHALL render the PDF on demand and show it; the PDF
SHALL NOT be rendered on every edit.

#### Scenario: Edit and see the pages
- **WHEN** the user changes the template text
- **THEN** the preview shows the SVG pages rendered from the new text, at the same scroll position

#### Scenario: Invalid template
- **WHEN** the template has an error
- **THEN** the playground shows the error message, naming the line, and keeps the page usable

#### Scenario: Same text as the PDF
- **WHEN** a sample is shown in the preview and in the PDF tab
- **THEN** both have the same number of pages and the same text on each page

#### Scenario: Standard-font note
- **WHEN** the template uses Helvetica
- **THEN** the preview shows the note about approximate glyphs, and a template with only declared fonts shows no note

### Requirement: Download
The playground SHALL let the user download the PDF of the current template and data, rendered when the user asks for it.

#### Scenario: Download the document
- **WHEN** the user clicks Download
- **THEN** the browser saves the PDF rendered from the template and data that the preview shows

## ADDED Requirements

### Requirement: Source navigation in the preview
In the SVG preview each text SHALL carry its template line and data path. Clicking a text SHALL move the template editor to its line and show
its data path; placing the cursor on a template line SHALL highlight every text that line produced on the pages.

#### Scenario: Click a name in the table
- **WHEN** the user clicks the customer name on page 1 of the invoice sample
- **THEN** the template editor moves to the line with `{{ customer.name }}` and the view shows `customer.name`

#### Scenario: Highlight from the editor
- **WHEN** the cursor is on the line of the lines table
- **THEN** every row of that table is highlighted on every page

### Requirement: Layout events and checks panel
Next to the preview the playground SHALL list the layout events of the current record and, when the template has checks,
their results. Each item SHALL be clickable and SHALL highlight its region on its page and move the editor to its line.

#### Scenario: Overflow shown
- **WHEN** the data has a name that overflows its column
- **THEN** the panel lists an `OVERFLOW` event, and clicking it highlights the cell and moves the editor to the table

### Requirement: Pinned comments
The user SHALL be able to select a box on a page by clicking its two corners or dragging, cancel the selection with Escape,
and attach a comment to it. A comment SHALL record the page, the box in
points, the template lines and data paths of the texts inside the box, and the text the user wrote. Comments SHALL be
kept in the share link with the template and data, and SHALL be restored when the link is opened.

#### Scenario: Comment survives a share link
- **WHEN** the user pins a comment on page 2 and copies the link
- **THEN** opening the link shows the comment on page 2 with its box

### Requirement: Hand-off to an agent
The playground SHALL offer "Copy for agent", which copies the comments as a Markdown list with, per comment, the page,
the template lines, the data paths and the comment text, and "Download review.json", which saves the comments as JSON
with the same fields and a `reviewVersion` of 1.

#### Scenario: Copy comments
- **WHEN** there are two comments and the user clicks "Copy for agent"
- **THEN** the clipboard holds a two-item Markdown list, each naming its page, lines, data paths and text
