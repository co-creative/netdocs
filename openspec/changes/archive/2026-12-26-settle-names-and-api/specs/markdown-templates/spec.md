## ADDED Requirements

### Requirement: One name per setting
Every length in a template SHALL be in centimetres, without a unit in its name, and font sizes in points. The front matter SHALL
accept `page.width`, `page.height`, `page.marginTop`, `page.marginRight`, `page.marginBottom`, `page.marginLeft` and
`page.margins`: one number, or four in the order top, right, bottom, left. A directive attribute SHALL have one spelling. A
name from before (`page.marginsCm`, `leftCm`, `imagePath`, `spacingCm`) SHALL fail parsing with its line and the new name, and
its diagnostic SHALL have a safe fix that writes the new name and, for `marginsCm`, the values in the new order.

#### Scenario: Old margins
- **WHEN** a template has `marginsCm: [1, 2, 3, 4]` (top, left, bottom, right)
- **THEN** parsing fails naming `page.margins` and its order, and `template fix` writes `margins: [1, 4, 3, 2]`

#### Scenario: One margin
- **WHEN** a template has `margins: 2`
- **THEN** the four margins are 2 cm

#### Scenario: Old spacer
- **WHEN** a template has `:::spacer spacingCm=1`
- **THEN** parsing fails stating that the attribute is now `height`

### Requirement: Text properties on a paragraph directive
`:::paragraph` SHALL accept `fontName`, `fontSize`, `bold`, `italic`, `color`, `alignment`, `spaceBefore`, `spaceAfter`, `lineHeight` and
`hyphenate`, with the values the styles take, over every style. `spaceBefore` and `spaceAfter` SHALL NOT be accepted with a fixed
position.

#### Scenario: A coloured line
- **WHEN** a template has `:::paragraph color=#B3264A fontName="Times"`
- **THEN** its text is red and set in Times, and the other paragraphs are unchanged

### Requirement: Image directive caption
The body of a `:::image` SHALL be its caption: inline Markdown in the `caption` style, kept with the image. With a fixed position a
body SHALL fail parsing.

#### Scenario: Caption with a note
- **WHEN** a `:::image` has the body `*Figure 1.* Growth[^1]`
- **THEN** the caption prints under the image with emphasis and the note's reference

### Requirement: Errors that name the right key
An unknown front matter key SHALL fail with the keys its section takes. Where a common guess has one meaning (`title`, `language`,
`theme.font`, `theme.hyphenation`, `theme.footnotes`, `src` on an image, `depth` on a table of contents), the error SHALL name it.
An error in a directive's attributes SHALL be a parse error.

#### Scenario: Guessed title
- **WHEN** a template has `title: Report`
- **THEN** parsing fails and suggests `documentTitle`

## MODIFIED Requirements

### Requirement: Element styles
The front matter SHALL accept a `styles` section with the entries `heading`, `h1`, `h2`, `h3`, `h4`, `h5`, `h6`,
`paragraph`, `list`, `quote`, `code`, `table.header` and `table.body`. Each entry SHALL accept `fontName` (a declared
family or a standard font), `fontSize` (points, greater than zero), `bold`, `italic`, `color` (`#RRGGBB`), `alignment`
(`left`, `center`, `right`, `justify`), `spaceBefore` and `spaceAfter` (cm, zero or more), except that `code` SHALL
NOT accept `bold`, `italic` or `alignment`, `table.header` and `table.body` SHALL NOT accept `alignment`,
`spaceBefore` or `spaceAfter`, and only `table.header` SHALL accept `background` (`#RRGGBB`). An unknown entry or
property, or a value of the wrong kind, SHALL fail parsing with its line. An entry MAY be written inline
(`h1: { fontSize: 24 }`).

A heading of level N SHALL take the built-in heading style, then `heading`, then `hN`, key by key. A paragraph SHALL
take the built-in paragraph style, then `paragraph`, then the `quote` or `list` style of each container it is in, from
the outermost to the innermost. Attributes of a `:::paragraph` SHALL override every style. Without `styles` the
output SHALL be unchanged.

#### Scenario: A larger title
- **WHEN** a template sets `styles.h1.fontSize: 26` and `styles.heading.color: "#312E81"`
- **THEN** `#` headings are set at 26 pt and every heading is indigo, and they stay headings in a tagged PDF

#### Scenario: Smaller tables
- **WHEN** a template sets `styles.table.body.fontSize: 8` and `styles.table.header.background: "#EEEEEE"`
- **THEN** table cells are set at 8 pt and the header row is filled light grey

#### Scenario: List inside a quote
- **WHEN** `styles.quote.italic` is true and `styles.list.color` is `#555555`
- **THEN** a list item inside a quote is italic and grey

#### Scenario: Old key
- **WHEN** a template sets `theme.headingColor`
- **THEN** parsing fails stating that the key moved to `styles.heading.color`

### Requirement: Heading levels
`#` to `######` SHALL render as headings of levels 1 to 6 (built-in 18, 14, 12, 11, 10 and 10 pt, bold), tagged `H1` to
`H6` in a tagged PDF.

#### Scenario: Level 4
- **WHEN** a template has `#### Notes`
- **THEN** it renders as a bold 11 pt heading kept with the next block

#### Scenario: Level 6
- **WHEN** a template has `###### Detail` and `styles.h6.italic: true`
- **THEN** it renders as a bold italic 10 pt heading

### Requirement: Table of contents directive
`:::toc` with an optional `levels` (1 to 6, default 3) SHALL list the headings that follow it, up to that level, each
with its page number right-aligned and linked to the heading.

#### Scenario: Toc with page numbers
- **WHEN** a template has `:::toc levels=1`, a page break, `# One`, a page break and `# Two`
- **THEN** the first page lists "One" with 2 and "Two" with 3, each linked to its page

### Requirement: Outline setting
The front matter key `outline` SHALL take `true` (all heading levels), `false` (the default) or a number of levels
1 to 6; with it the PDF SHALL have bookmarks from the headings.

#### Scenario: Two-level outline
- **WHEN** `outline: 2` and the headings are `#`, `##`, `###`
- **THEN** the outline holds the first two, the second nested in the first

### Requirement: Typesetting styles
The front matter SHALL accept `theme.lineHeight`, a multiple of the font size from 1 to 3, as the line height of
every heading, paragraph, list item, quote, caption, table of contents entry and note, and `lineHeight` on the styles
`heading`, `h1` to `h6`, `paragraph`, `list`, `quote` and `caption`, which wins over the theme's. `styles.paragraph`
SHALL accept `firstLineIndent` (cm, zero or more). `styles.quote` SHALL accept `background` and `borderColor`
(`#RRGGBB`), `border` (`left`, `box` or `none`) and `padding` (cm, zero or more). A value out of range SHALL fail
parsing with its line. Without these keys the output SHALL be unchanged.

#### Scenario: Book leading
- **WHEN** a template sets `theme.fontSize: 10` and `theme.lineHeight: 1.4`
- **THEN** consecutive lines of a paragraph are 14 pt apart

#### Scenario: Out of range
- **WHEN** a template sets `theme.lineHeight: 5`
- **THEN** parsing fails stating that lineHeight takes a number from 1 to 3

### Requirement: Page break settings
The styles `paragraph`, `list`, `quote` and `code` and the directives `:::paragraph` and `:::table` SHALL accept `keepTogether`
(`true` or `false`), and `:::paragraph` and `:::image` SHALL accept `keepWithNext`; neither directive attribute SHALL be accepted with a fixed
position. The styles `heading` and `h1` to `h6` SHALL accept `pageBreakBefore`: `true` starts a new page, `right` a right-hand (odd)
page and `left` a left-hand (even) one, with a blank page without bands in between where needed, and `false`, the default,
nothing. A heading at the top of an empty page on the right side SHALL NOT start another one, and `spaceBefore` SHALL
count at the top of the page such a heading starts.

#### Scenario: Chapters
- **WHEN** `styles.h1` sets `pageBreakBefore: right` and `spaceBefore: 4` and the chapter before ends on page 3
- **THEN** page 4 is blank and the heading is on page 5, 4 cm below the top margin

#### Scenario: First chapter
- **WHEN** the document starts with such a heading
- **THEN** it is on page 1

#### Scenario: Unknown side
- **WHEN** a template sets `styles.h1.pageBreakBefore: odd`
- **THEN** parsing fails, naming the key and the values

