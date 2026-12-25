## ADDED Requirements

### Requirement: Page footnote layout
With `page.footnotes: true` a note SHALL print at the bottom of the page of its first reference, above the footer, in
order of number, below a short rule. A line or table row whose notes don't fit below it SHALL move to the next page. A
note that doesn't fit under the first line of a page SHALL continue at the bottom of the next page. Body content SHALL
NOT overlap the notes.

#### Scenario: Reference near the bottom
- **WHEN** a paragraph's last line on a page refers to a note and the note doesn't fit below that line
- **THEN** the line and the note are on the next page

#### Scenario: Note longer than a page
- **WHEN** a note is longer than a page
- **THEN** it starts on the page of its reference and continues on the next pages, every line printed once

#### Scenario: Second reference
- **WHEN** page 1 and page 3 refer to the same note
- **THEN** it prints on page 1 only, and the reference on page 3 links to it
