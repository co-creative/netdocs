# Design

- **One pass.** The layout decides per page part how many lines of a paragraph go on the page: those that fit with their
  notes, then fewer to keep two lines on each side. A line is always placed on an empty page, so the layout ends.
- **Kept heights.** One function gives the room a block needs to start: two lines (or the whole paragraph up to three), a
  kept-together group, a table's header and first row. Headings, colon paragraphs, dividers and `keepWithNext` use it. When
  the kept blocks together don't fit on an empty page, the rule is dropped: moving wouldn't help.
- **The colon rule is automatic.** A lead-in line without its list is wrong in a letter as well as in a book, and a key would
  have to be set on every such paragraph.
- **The last word of a paragraph** moves whole to the last line; only a word wider than the line still breaks there. A soft
  hyphen the author wrote keeps working.
- **Repeated notes** are separate list items in a tagged PDF, and a reference links to the note on its own page. The rest of a
  note that continues on a page counts as that page's note.
- **Hyphenation minimum** is fixed, not a key: three letters is what the book's own script uses. A key can be added later.
