## ADDED Requirements

### Requirement: Margins of facing pages
With `page.facingPages: true` the page SHALL take `marginInner` and `marginOuter`, and `marginLeft`, `marginRight` or a list in
`page.margins` SHALL fail parsing with a safe fix, also when the brand file sets one of the two. Without facing pages
`marginInner` and `marginOuter` SHALL fail.

#### Scenario: Left margin with facing pages
- **WHEN** a template sets `facingPages: true` and `marginLeft: 3`
- **THEN** parsing fails at that line naming `page.marginInner`, and `template fix` writes it

### Requirement: Place of the notes
`page.footnotes` SHALL take `page` or `end` (the default). `true` and `false` SHALL fail with a safe fix that writes the place.

#### Scenario: Old value
- **WHEN** a template has `footnotes: true`
- **THEN** parsing fails, and `template fix` writes `footnotes: page`

### Requirement: Group directive
`:::group` SHALL take any blocks and keep them on one page when they fit on one. `keepTogether=false` SHALL let the blocks
inside split whatever their style says, and `keepWithNext` SHALL set whether the last block stays with the block after it.

#### Scenario: One quote that may split
- **WHEN** `styles.quote.keepTogether` is true and a quote stands in `:::group keepTogether=false`
- **THEN** that quote splits over two pages

### Requirement: Heading directive
`:::heading` SHALL make a heading of its `level` with its body as text, taking every property of a heading style over that
style. It SHALL count in tables of contents, running headers, links and bookmarks as a Markdown heading.

#### Scenario: Chapter on the same page
- **WHEN** `styles.h1.pageBreakBefore` is true and a chapter is written `:::heading level=1 pageBreakBefore=false`
- **THEN** it starts no page and is in the table of contents

### Requirement: Bands in heading styles
A heading style SHALL take `header`, `footer` and `pageNumber`; `false` SHALL leave that band out on the page of each such heading.

#### Scenario: Chapter openings
- **WHEN** `styles.h1` sets `header: false`
- **THEN** the pages with a level-1 heading have no header text, and the other pages have it
