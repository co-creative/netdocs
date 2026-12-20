## ADDED Requirements

### Requirement: Element styles
The front matter SHALL accept a `styles` section with the entries `heading`, `h1`, `h2`, `h3`, `h4`, `h5`,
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
`#` to `#####` SHALL render as headings of levels 1 to 5 (built-in 18, 14, 12, 11 and 10 pt, bold), tagged `H1` to
`H5` in a tagged PDF. A level-6 heading SHALL fail validation with its line.

#### Scenario: Level 4
- **WHEN** a template has `#### Notes`
- **THEN** it renders as a bold 11 pt heading kept with the next block
