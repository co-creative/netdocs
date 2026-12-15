# markdown-templates Specification

## Purpose
The template body: CommonMark 0.31.2 with GitHub pipe tables, placeholders read before the Markdown, and `:::`
directives only for what Markdown can't say. Every construct is rendered or rejected with its line.
## Requirements
### Requirement: CommonMark body
The template body (everything after the front matter) SHALL be parsed as CommonMark 0.31.2. Every example of that
specification SHALL give the specified structure, apart from the placeholder layer, which CommonMark doesn't have.

#### Scenario: Conformance suite
- **WHEN** the 652 examples of CommonMark 0.31.2 are parsed and serialized to HTML by the test serializer
- **THEN** every example matches its expected HTML after the specification's normalisation

#### Scenario: Emphasis
- **WHEN** a paragraph reads `Pay *before* the **due date**`
- **THEN** "before" is set in italic, "due date" in bold, and the extracted text is "Pay before the due date"

#### Scenario: Literal asterisk
- **WHEN** a paragraph reads `5 \* 3` or `a * b`
- **THEN** the text prints with the asterisk and in the regular style

### Requirement: Line breaks and blank lines as typed
By default a newline inside a paragraph, heading, `:::paragraph` body, list item or block quote SHALL render as a
line break, and each blank line beyond the first between two blocks SHALL add vertical space of one body line
(the regular face at `theme.fontSize`). The front matter SHALL accept `markdown.breaks` (`true` by default, `false`
renders a newline as a space) and `markdown.blankLines` (`space` by default, `collapse` makes any number of blank
lines one gap). Only empty or whitespace-only source lines SHALL count as blank lines: a link reference definition
between two blocks adds no space. With `markdown.breaks: true`, a source line that holds only placeholders and binds
to empty text SHALL be left out together with its line break, so an empty optional field leaves no gap. Any other
value of the settings SHALL fail parsing naming the line. Parsing SHALL remain CommonMark 0.31.2: the
settings change only rendering. Extra space SHALL NOT be added at the top of a page, nor before the first block or
after the last.

#### Scenario: Two placeholders on two lines
- **WHEN** a paragraph reads `{{ invoice.number }}` on one line and `{{ invoice.date }}` on the next
- **THEN** the number and the date print on two lines

#### Scenario: CommonMark line breaks
- **WHEN** the front matter sets `markdown.breaks: false` and a paragraph has two source lines
- **THEN** the lines print joined by a space, wrapped to the width

#### Scenario: Three blank lines
- **WHEN** two paragraphs are separated by three blank lines
- **THEN** the gap between them is the paragraph gap plus two body lines

#### Scenario: Link reference definitions aren't blank lines
- **WHEN** two paragraphs are separated by a blank line, a link reference definition and a blank line
- **THEN** the gap between them is the paragraph gap

#### Scenario: Empty address line
- **WHEN** an address paragraph has the lines `{{ street }}`, `{{ street2 }}` and `{{ city }}`, and `street2` is empty
- **THEN** the street and the city print on two consecutive lines

#### Scenario: Collapsed blank lines
- **WHEN** the front matter sets `markdown.blankLines: collapse` and two paragraphs are separated by three blank lines
- **THEN** the gap between them is the paragraph gap

#### Scenario: Space at a page break
- **WHEN** the extra space of blank lines falls where a new page starts
- **THEN** the next block starts at the top margin of the new page

#### Scenario: Justified lines before a break
- **WHEN** a justified paragraph has a newline in its source
- **THEN** the line before the newline is not stretched

#### Scenario: Unknown setting
- **WHEN** the front matter sets `markdown.breaks: sometimes`
- **THEN** parsing fails naming `markdown.breaks` and its line

#### Scenario: Conformance unchanged
- **WHEN** the CommonMark 0.31.2 examples are parsed
- **THEN** every example still gives the specified structure

### Requirement: Every construct is rendered or rejected
Each CommonMark construct SHALL be rendered, or SHALL fail validation with a message naming the construct and the
template line. Raw HTML (blocks and inline), an image inside running text, and a link whose destination isn't
`http:`, `https:` or `mailto:` SHALL fail validation.

#### Scenario: Raw HTML
- **WHEN** a template contains `<div class="note">` or `Line<br>break`
- **THEN** validation fails stating that HTML isn't supported, with the line

#### Scenario: Anchor link
- **WHEN** a paragraph contains `[see totals](#totals)`
- **THEN** validation fails stating that only http, https and mailto links are supported

#### Scenario: Image alone in a paragraph
- **WHEN** a paragraph consists only of `![Logo](../assets/logo.png)`
- **THEN** the image is drawn at its natural size in the flow, left-aligned

#### Scenario: Image inside text
- **WHEN** a paragraph reads `Signed ![](sig.png) by us`
- **THEN** validation fails stating that images must be alone in their paragraph

### Requirement: Placeholders before Markdown
Placeholders (`{{ … }}`) and their escapes (`\{{`, `\}}`, `\\` before braces) SHALL be read before Markdown
parsing, in every part of the body, code spans and code blocks included. A placeholder SHALL take part in Markdown
parsing as ordinary text. The value bound to a placeholder SHALL never be parsed as Markdown.

#### Scenario: Bold placeholder
- **WHEN** a paragraph reads `**{{ name }}**` and the record's name is "Robin"
- **THEN** "Robin" is set in bold

#### Scenario: Markdown characters in a value
- **WHEN** a paragraph reads `Note: {{ note }}` and the note is `*urgent* <b>`
- **THEN** the text prints `Note: *urgent* <b>` in the regular style, and validation doesn't report HTML

#### Scenario: Placeholder inside a word
- **WHEN** a paragraph reads `a**{{ x }}**b` and x is "Z"
- **THEN** "Z" is set in bold between "a" and "b"

#### Scenario: Filter with a pipe in a table cell
- **WHEN** a pipe-table row reads `| Total | {{ amount | currency:EUR }} |`
- **THEN** the row has two cells, and the second shows the formatted amount

#### Scenario: Front matter text isn't Markdown
- **WHEN** `theme.footerText` is `*Confidential*`
- **THEN** the footer prints `*Confidential*` with its asterisks

#### Scenario: Placeholder as a link destination
- **WHEN** a paragraph reads `[Pay online]({{ paymentUrl }})` and the URL is `https://pay.example/123`
- **THEN** "Pay online" links to `https://pay.example/123`

#### Scenario: Unsafe link from the data
- **WHEN** the bound URL of a link is `javascript:alert(1)`
- **THEN** rendering that record fails, naming the record, the line and the scheme

### Requirement: Directives where Markdown has no equivalent
The directives `:::paragraph`, `:::image`, `:::spacer`, `:::pageBreak`, `:::if` and `:::table` SHALL be recognised
at the top level of the body and inside `:::if`. A `:::` line inside a list item or a block quote SHALL fail
parsing. `:::divider` SHALL fail parsing with a message to write a thematic break (`---`) instead.

#### Scenario: Directive interrupts a paragraph
- **WHEN** a paragraph line is directly followed by `:::spacer height=1`
- **THEN** the paragraph ends and the spacer follows it

#### Scenario: Directive in a list
- **WHEN** a list item contains a `:::paragraph` line
- **THEN** parsing fails stating that directives can't be nested in lists or quotes, with the line

#### Scenario: Removed divider
- **WHEN** a template contains `:::divider`
- **THEN** parsing fails with a message to use `---`

### Requirement: Pipe tables
A GitHub pipe table (a header row, a delimiter row, then body rows) SHALL be a table. Its cells SHALL accept inline
Markdown and placeholders, and its delimiter row SHALL set each column's alignment. Outside `:::table` it SHALL
be a static table. A YAML table body (`columns:` and `cells:`) SHALL fail parsing with a message to write a pipe
table.

#### Scenario: Static table
- **WHEN** a template contains a pipe table with three body rows, and the second column's delimiter is `---:`
- **THEN** the PDF shows a table with a header row and three rows, and the second column is right-aligned

#### Scenario: Escaped pipe
- **WHEN** a cell contains `a \| b`
- **THEN** the cell prints `a | b`

#### Scenario: Old table syntax
- **WHEN** a `:::table` body starts with `columns:`
- **THEN** parsing fails with a message to rewrite the table as a pipe table

### Requirement: Data-driven tables
`:::table rowsFrom=<field>` around a pipe table SHALL repeat the table's single body row for each item of the
array, resolving the row's placeholders against the item first, then the record. With `rowsFrom`, a table with
more or fewer than one body row SHALL fail parsing. The directive SHALL also accept `zebra`, `borders`,
`header=false` and `widths` (column widths in cm, `*` for a share of the remaining width).

#### Scenario: Rows from the data
- **WHEN** a `:::table rowsFrom=lines` wraps a pipe table whose body row is `| {{ qty }} | {{ description }} |`
  and the record has three lines
- **THEN** the table has a header row and three rows with the lines' values

#### Scenario: Two template rows
- **WHEN** a `:::table rowsFrom=lines` wraps a pipe table with two body rows
- **THEN** parsing fails stating that a data-driven table has exactly one body row
