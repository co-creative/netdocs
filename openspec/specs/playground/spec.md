# playground Specification

## Purpose
The playground at https://co-creative.github.io/netdocs/playground/: edit a template and JSON data and see the PDF that the library renders in the browser.

## Requirements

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
The playground SHALL let the user download the PDF of the current template and data, rendered when the user asks for it.

#### Scenario: Download the document
- **WHEN** the user clicks Download
- **THEN** the browser saves the PDF rendered from the template and data that the preview shows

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

### Requirement: Site header
The playground SHALL show the documentation site's header: the same brand, tabs, project links, search and theme
toggle as the documentation pages, with the Playground tab marked as current. The header SHALL come from the site's
navigation (`docs/site.json`), so a change to the site's tabs reaches the playground without a change to the
playground. The site build SHALL fail when a published playground has no place for the header.

#### Scenario: Same menu as the documentation
- **WHEN** the site is built with the playground published under `playground/`
- **THEN** the playground's header lists the tabs of `docs/site.json` in their order, links them to the same pages as a documentation page does, and marks the Playground tab as current
- **AND** it has the GitHub and NuGet links, the search and the theme toggle of a documentation page

#### Scenario: A new tab
- **WHEN** a tab is added to `docs/site.json` and the site is built again
- **THEN** the playground shows the new tab, with no change to the playground

#### Scenario: Search and theme in the playground
- **WHEN** the reader presses `/` or chooses the theme toggle in the playground
- **THEN** the site's search opens, or the theme switches and is remembered for the documentation pages too

#### Scenario: No place for the header
- **WHEN** the published playground's page has no header block
- **THEN** the site build fails naming `playground/index.html`
