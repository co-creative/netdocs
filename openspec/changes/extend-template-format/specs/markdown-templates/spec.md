## MODIFIED Requirements

### Requirement: Directives where Markdown has no equivalent
The directives `:::paragraph`, `:::image`, `:::spacer`, `:::pageBreak`, `:::if`, `:::each` and `:::table` SHALL be
recognised at the top level of the body and inside `:::if` and `:::each`. A `:::` line inside a list item or a block
quote SHALL fail parsing. `:::divider` SHALL fail parsing with a message to write a thematic break (`---`) instead.

#### Scenario: Directive interrupts a paragraph
- **WHEN** a paragraph line is directly followed by `:::spacer height=1`
- **THEN** the paragraph ends and the spacer follows it

#### Scenario: Directive in a list
- **WHEN** a list item contains a `:::paragraph` line
- **THEN** parsing fails stating that directives can't be nested in lists or quotes, with the line

#### Scenario: Removed divider
- **WHEN** a template contains `:::divider`
- **THEN** parsing fails with a message to use `---`

## ADDED Requirements

### Requirement: Blocks repeated from data
`:::each from=<path>` SHALL repeat its content once for every item of the array at `<path>`, in order; an empty
array, or an optional array that is missing or null, SHALL give nothing. Inside it a path SHALL resolve in the current item first, then in the
enclosing items (innermost first), then in the record. `rowsFrom`, `:::if` and nested `:::each` SHALL resolve the same
way. A `from` that isn't an array SHALL fail naming the field and the line.

#### Scenario: A list from data
- **WHEN** `:::each from=items` holds `- {{ name }}` and the record has three items
- **THEN** the document has a list of three items

#### Scenario: Nested data
- **WHEN** `:::each from=orders` holds a table with `rowsFrom=lines`
- **THEN** each order gets a table of its own lines

### Requirement: Hard line break tag
`<br>` (also `<br/>` and `<br />`) SHALL be a hard line break wherever inline Markdown is allowed, table cells
included. Every other HTML tag SHALL stay rejected.

#### Scenario: Two lines in a cell
- **WHEN** a pipe table cell reads `{{ street }}<br>{{ city }}`
- **THEN** the cell shows the street and the city on two lines and the row is two lines tall

### Requirement: Conditions compare and test strings
A `:::if` condition SHALL be `path`, `not path`, `!path`, `path == literal` or `path != literal`, where the literal is a
quoted string, a number, `true`, `false` or `null`. As a test, a string SHALL be true when it isn't empty, except
`"true"` and `"false"`, which keep their boolean meaning; an object SHALL be true. A comparison SHALL compare the value
with the literal (a missing field equals `null`). `when:` of checks SHALL take the same grammar.

#### Scenario: Compare a string
- **WHEN** `:::if condition="status == 'paid'"` and the record's `status` is `paid`
- **THEN** the content is rendered, and for `status` `open` it is not

#### Scenario: Test a string
- **WHEN** `:::if condition="note"` and `note` is `""`
- **THEN** the content is left out, without an error

### Requirement: Heading font, colours and alignment
`theme.headingFontName` SHALL set the font of headings (a declared family or a standard font; default the body font).
`theme.textColor` SHALL set the colour of body text and `theme.headingColor` that of headings (`#RRGGBB`; default
black and the text colour). `defaults.heading.alignment` SHALL align headings (`left`, `center`, `right`, `justify`).

#### Scenario: Branded headings
- **WHEN** a template sets `headingFontName: Fraunces`, `headingColor: "#2F5D3A"` and `defaults.heading.alignment: center`
- **THEN** its headings are set in Fraunces, in that colour, centred

### Requirement: Repeated page furniture
A positioned `:::paragraph` or `:::image` SHALL take `pages=this` (the page it is placed on; the default), `pages=all`
(that page and every later page) or `pages=following` (every later page only). `theme.firstPageHeaderText` and
`theme.firstPageFooterText` SHALL replace the header and footer text on page 1; `""` SHALL leave page 1 without it.

#### Scenario: Letterhead on every page
- **WHEN** a logo is placed with `pages=all` and the document has three pages
- **THEN** the logo is on all three pages

#### Scenario: A first page without the footer
- **WHEN** `theme.footerText` is `Northwind` and `theme.firstPageFooterText` is `""`
- **THEN** page 1 has no footer and the other pages show `Northwind`
