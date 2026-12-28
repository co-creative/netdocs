## MODIFIED Requirements

### Requirement: Place of the notes
`page.footnotes` SHALL take `page`, `marked` or `end` (the default). `true` and `false` SHALL fail with a safe fix that writes the place.

#### Scenario: Old value
- **WHEN** a template has `footnotes: true`
- **THEN** parsing fails, and `template fix` writes `footnotes: page`

## ADDED Requirements

### Requirement: Page notes beside endnotes
With `page.footnotes: marked` a note whose label starts with `*` SHALL print at the bottom of the page, and every other note SHALL be a
numbered endnote, which `:::footnotes` prints. Page notes SHALL be marked `*`, `**`, `***` and so on in the order of their first reference,
SHALL NOT count in the numbers of the endnotes, and their marks SHALL start again at every heading that starts a page by `pageBreakBefore`.
With the other values a label that starts with `*` SHALL have no meaning of its own.

#### Scenario: Both kinds
- **WHEN** a text refers to `[^a]`, `[^*b]` and `[^c]`
- **THEN** the references are `1`, `*` and `2`, the note `*` is at the bottom of the page and the notes 1 and 2 are at the end

#### Scenario: A new chapter
- **WHEN** `styles.h2.pageBreakBefore` is `right` and each of two chapters refers to one page note
- **THEN** both are marked `*`
