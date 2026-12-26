## ADDED Requirements

### Requirement: Floating figures
An image with `float=true` that doesn't fit on the page SHALL go to the top of the next page with its caption, and the blocks
after it SHALL fill the current page. Floating images SHALL keep their order and SHALL be placed before a page break in
the template and before the end. In a list, a quote or a group kept together the attribute SHALL have no effect. In a
tagged PDF the figure SHALL be read where the template has it.

#### Scenario: Figure at the bottom of a page
- **WHEN** a floating image doesn't fit below five lines of text and a paragraph follows
- **THEN** the paragraph continues below the five lines, and the image is at the top of the next page

#### Scenario: Before a chapter
- **WHEN** an image is waiting and a heading with `pageBreakBefore` follows
- **THEN** the image is on a page before the chapter

### Requirement: Any block kept with the next
`keepWithNext` SHALL hold for paragraphs, quotes, list items, code blocks, tables and groups: the block, or the last lines or
the last row of a longer one, SHALL be on the page where the next block starts, with the space between them.

#### Scenario: Table before its source line
- **WHEN** a table with `keepWithNext=true` ends at the bottom of a page and a paragraph follows
- **THEN** its last row is on the next page with the paragraph, below the repeated header row
