## ADDED Requirements

### Requirement: Heading ids and internal links
Every heading SHALL have an id: the `{#id}` written at its end (removed from the text), or else one derived from its
bound text as GitHub does (lower case, punctuation removed, spaces as `-`), made unique with `-1`, `-2`, ... A link
destination `#id` SHALL link to that heading in the PDF. A link to an id no heading has SHALL fail, naming the line
and the record; two headings with the same explicit id SHALL fail parsing, naming the line.

#### Scenario: Cross-reference to a chapter
- **WHEN** a template has `## Geld en krediet` and a paragraph `See [chapter 2](#geld-en-krediet)`
- **THEN** the link annotation goes to the heading's page

#### Scenario: Explicit id
- **WHEN** a heading is `## Money {#money}`
- **THEN** its text is "Money" and `[x](#money)` links to it

#### Scenario: Unknown anchor
- **WHEN** a link is `[x](#nowhere)` and no heading has the id `nowhere`
- **THEN** rendering fails with an error naming the link's line

### Requirement: Footnotes
`text[^label]` SHALL be a reference to the note defined by `[^label]: text` (continuation lines indented); without a
definition it SHALL stay text. A reference SHALL print as a superscript number, notes numbered in the order of their
first reference, linked to its note. Notes SHALL print as a numbered list in the `list` style, after a divider, where a
`:::footnotes` directive stands (the notes referenced since the previous one) and the remaining notes at the end of the
document. A note referenced twice SHALL keep its number and print once.

#### Scenario: Notes per chapter
- **WHEN** chapter 1 references notes `a` and `b`, ends with `:::footnotes`, and chapter 2 references note `c`
- **THEN** notes 1 and 2 print after chapter 1, and note 3 at the end of the document

#### Scenario: Reference without definition
- **WHEN** a paragraph has `[^x]` and there is no `[^x]:` definition
- **THEN** it prints `[^x]` as text

### Requirement: Table of contents directive
`:::toc` with an optional `levels` (1 to 5, default 3) SHALL list the headings that follow it, up to that level, each
with its page number right-aligned and linked to the heading.

#### Scenario: Toc with page numbers
- **WHEN** a template has `:::toc levels=1`, a page break, `# One`, a page break and `# Two`
- **THEN** the first page lists "One" with 2 and "Two" with 3, each linked to its page

### Requirement: Outline setting
The front matter key `outline` SHALL take `true` (all heading levels), `false` (the default) or a number of levels
1 to 5; with it the PDF SHALL have bookmarks from the headings.

#### Scenario: Two-level outline
- **WHEN** `outline: 2` and the headings are `#`, `##`, `###`
- **THEN** the outline holds the first two, the second nested in the first

### Requirement: Page size settings
`page.size` SHALL take `A3`, `A4`, `A5`, `A6`, `B5`, `Letter`, `Legal` and `Executive` (case-insensitive);
`page.widthCm` and `page.heightCm`, given together, SHALL set any size from 5 to 200 cm and win over `page.size`.
Other values SHALL fail parsing, naming the line.

#### Scenario: Trim size
- **WHEN** `page.widthCm: 15.24` and `page.heightCm: 22.86`
- **THEN** every page's MediaBox is 432 × 648 points

#### Scenario: Only one dimension
- **WHEN** `page.widthCm` is set without `page.heightCm`
- **THEN** parsing fails naming the line
