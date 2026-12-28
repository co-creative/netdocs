## MODIFIED Requirements

### Requirement: Page notes beside endnotes
With `page.footnotes: marked` a note whose label starts with `*` SHALL print at the bottom of the page, and every other note SHALL be a
numbered endnote, which `:::footnotes` prints. Page notes SHALL be marked `*`, `**`, `***` and so on in their order on the page, starting
again on every page, and SHALL NOT count in the numbers of the endnotes. With the other values a label that starts with `*` SHALL have no
meaning of its own.

#### Scenario: Both kinds
- **WHEN** a text refers to `[^a]`, `[^*b]` and `[^c]`
- **THEN** the references are `1`, `*` and `2`, the note `*` is at the bottom of the page and the notes 1 and 2 are at the end

#### Scenario: Two pages
- **WHEN** a page has two page notes and the next page has one
- **THEN** they are marked `*` and `**` on the first page and `*` on the next

#### Scenario: A new chapter
- **WHEN** `styles.h2.pageBreakBefore` is `right` and each of two chapters refers to one page note
- **THEN** both are marked `*`

## ADDED Requirements

### Requirement: Endnotes in page notes
With `page.footnotes: marked` a page note SHALL be able to refer to an endnote, which SHALL be numbered at the first reference to the page
note. Any other reference from a note to a note SHALL fail, naming the line of the note.

#### Scenario: A remark with a source
- **WHEN** a text refers to `[^*a]` and then to `[^c]`, and the note `[^*a]` refers to `[^b]`
- **THEN** the note at the bottom of the page shows the reference `1`, and the text shows `2` for `[^c]`

#### Scenario: An endnote that refers to an endnote
- **WHEN** the note `[^b]` refers to `[^c]`
- **THEN** parsing fails at the line of `[^b]`
