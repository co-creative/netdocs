## ADDED Requirements

### Requirement: Review mode with source navigation
The playground SHALL offer a review mode that shows the current record's pages drawn from the SVG pages, with each
text carrying its template line and data path. Clicking a text SHALL move the template editor to its line and show
its data path; placing the cursor on a template line SHALL highlight every text that line produced on the pages.

#### Scenario: Click a name in the table
- **WHEN** the user clicks the customer name on page 1 of the invoice sample
- **THEN** the template editor moves to the line with `{{ customer.name }}` and the view shows `customer.name`

#### Scenario: Highlight from the editor
- **WHEN** the cursor is on the line of the lines table
- **THEN** every row of that table is highlighted on every page

### Requirement: Layout events and checks panel
In review mode the playground SHALL list the layout events of the current record and, when the template has checks,
their results. Each item SHALL be clickable and SHALL highlight its region on its page and move the editor to its line.

#### Scenario: Overflow shown
- **WHEN** the data has a name that overflows its column
- **THEN** the panel lists an `OVERFLOW` event, and clicking it highlights the cell and moves the editor to the table

### Requirement: Pinned comments
The user SHALL be able to draw a box on a page and attach a comment to it. A comment SHALL record the page, the box in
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
