# Design

### One pass
A line, table row or image caption that holds the first reference to a note is placed only where the note fits below
it; otherwise it moves to the next page with its note. What is placed lowers the bottom of the page's body by the note's
height, so everything after it breaks there. The notes themselves are written at the end, up from the body's bottom.

A note that doesn't fit even below the first line of a page is split between lines: the rest starts the notes of the
next page. The same holds for notes of positioned text, which can't move. Notes keep their order: after a split, later
notes of that page follow it on the next.

A heading that moves with the first line of the next block counts the notes of both.

### Blocks
The notes stay in the bound document's block list, flagged, so validation, internal links and line numbers treat them as
before; the layout engine takes them out of the flow. Column width for the numbers is shared by all notes of the document.

### Structure
In a tagged PDF the notes are one numbered list after the body, as endnotes are. A note split over two pages is one
list item. The rule is page furniture.

### Rejected
- Two layout passes: not needed, a reference's page is known when its line is placed.
- Splitting a note whenever part of it fits: fewer gaps at the bottom of a page, but a reader then turns the page for
  most long notes.
- A `position` on `styles.footnote`: where notes go is about the page, not about their look.
