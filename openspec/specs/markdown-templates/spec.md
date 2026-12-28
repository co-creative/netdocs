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
template line. Raw HTML (blocks and inline) other than `<br>` and comments, an image inside running text (one alone in a link that is alone in
its paragraph isn't), and a link whose
destination isn't `http:`, `https:`, `mailto:` or `#id` SHALL fail validation.

#### Scenario: Raw HTML
- **WHEN** a template contains `<div class="note">`
- **THEN** validation fails stating that HTML isn't supported, with the line

#### Scenario: Anchor link
- **WHEN** a paragraph contains `[see totals](totals.md#totals)`
- **THEN** validation fails naming the links that are supported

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
included. Every other HTML tag SHALL stay rejected; a comment isn't a tag.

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

### Requirement: Text colour
`theme.textColor` SHALL set the colour of all text (`#RRGGBB`; default black), except links, the header and footer
bands and the table header. The heading font, colour and alignment are element styles (change `add-element-styles`).

#### Scenario: Coloured text
- **WHEN** a template sets `theme.textColor: "#1F2937"`
- **THEN** its headings, paragraphs, lists, code and table cells are set in that colour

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

### Requirement: Image captions
An image written `![alt](path "Caption")` SHALL print its title as a caption under it, in the `caption` style (by
default 0.85 times the body size), on the same page as the image. The `styles` section SHALL accept `caption` with the
properties of `paragraph`. An image without a title SHALL print as before.

#### Scenario: Caption
- **WHEN** a template has `![Growth](growth.png "Figure 1. Growth since 1990")`
- **THEN** the PDF shows "Figure 1. Growth since 1990" directly under the image, smaller than the body text

#### Scenario: Caption keeps with its image
- **WHEN** an image with a caption fits at the bottom of a page but its caption doesn't
- **THEN** the image and the caption both start the next page

### Requirement: Running header tokens
A header or footer text SHALL replace `{h1}` and `{h2}` with the title of the page's level-1 and level-2 heading,
and `{page}` and `{pages}` with the page number and the page count. This holds for `theme.headerText`,
`theme.footerText`, `theme.firstPageHeaderText` and `theme.firstPageFooterText`.

#### Scenario: Chapter title in the header
- **WHEN** `theme.headerText` is `"{h1}"` and the chapter "Paper" starts on page 4 and runs to page 6
- **THEN** pages 4, 5 and 6 show "Paper" in the header

#### Scenario: Page number in the header
- **WHEN** `theme.headerText` is `"{h1} · {page}"` and `theme.pageNumberText` is `""`
- **THEN** each page shows its chapter and number in the header and no page number in the footer

### Requirement: Page directive
A `:::page` directive SHALL take `header`, `footer` and `pageNumber` (`true` or `false`) and no body, and SHALL apply
them to the page the layout is on when it reaches the directive.

#### Scenario: Title page without page number
- **WHEN** the template starts with `:::page footer=false` followed by the title
- **THEN** page 1 has no footer text and no page number, and page 2 is numbered 2

### Requirement: Facing pages
`page.facingPages: true` SHALL mirror the margins on even pages, with page 1 a
right-hand page; `:::pageBreak` SHALL take `side` (`right` or `left`).

#### Scenario: Chapter on a right-hand page
- **WHEN** page 3 ends with `:::pageBreak side=right`
- **THEN** page 4 is blank, without header, footer or page number, and the next content starts on page 5

### Requirement: Fallback fonts
`theme.fallbackFonts` SHALL take a list of declared font families (`[Name, "Other Name"]`, or one name). A name that
is not a declared family SHALL fail validation with its index. A brand file MAY set it; the template's list SHALL
replace the brand's.

#### Scenario: Unknown fallback
- **WHEN** `theme.fallbackFonts` is `[Missing]` and no family `Missing` is declared
- **THEN** validation fails with a message naming `theme.fallbackFonts[0]` and `Missing`

#### Scenario: Standard font as fallback
- **WHEN** `theme.fallbackFonts` is `[Times]`
- **THEN** validation fails: a fallback must be a declared family

### Requirement: Hyphenation settings
`theme.hyphenate` and `hyphenate` in every text style SHALL take `true` (the language of the culture), `false` or a
language with patterns: `nl`, `fr`, `de` or `en`, with or without a region. A style SHALL win over the theme, and
`true` in a style SHALL use the theme's language when the theme names one. The theme's value SHALL NOT apply to headings.
A brand file MAY set both keys. Another value, or `true` with a culture that has no patterns or without a culture, SHALL
fail with a message naming the key and the languages.

#### Scenario: Language of the culture
- **WHEN** `culture` is `nl-BE` and `theme.hyphenate` is `true`
- **THEN** paragraphs are hyphenated with the Dutch patterns

#### Scenario: Language without patterns
- **WHEN** `theme.hyphenate` is `es`
- **THEN** parsing fails with a message naming `theme.hyphenate`, its line and the languages

#### Scenario: No culture
- **WHEN** `theme.hyphenate` is `true` and neither the template nor the render settings set a culture
- **THEN** rendering fails with a message that asks for a culture or a language

#### Scenario: A style turns it off
- **WHEN** `theme.hyphenate` is `nl` and `styles.quote.hyphenate` is `false`
- **THEN** paragraphs are hyphenated and quotes are not

### Requirement: Footnotes at the bottom of the page
With `page.footnotes: page` every note SHALL print at the bottom of the page instead of as an endnote, and a
`:::footnotes` directive SHALL fail with its line. A brand file MAY set the key.

#### Scenario: Directive without purpose
- **WHEN** `page.footnotes` is `page` and the body has `:::footnotes`
- **THEN** parsing fails with a message naming `page.footnotes` and the directive's line

### Requirement: Footnote style
`styles.footnote` SHALL take the text properties and set the look of every note and its number. Without it a note at the
bottom of the page SHALL be 0.85 times the paragraph size, and endnotes SHALL keep the `list` style.

#### Scenario: Smaller endnotes
- **WHEN** `styles.footnote.fontSize` is 8 and `page.footnotes` is not set
- **THEN** the endnotes and their numbers print at 8 pt

### Requirement: Page break settings
The styles `paragraph`, `list`, `quote` and `code` and the directives `:::paragraph` and `:::table` SHALL accept `keepTogether`
(`true` or `false`), and `:::paragraph` and `:::image` SHALL accept `keepWithNext`; neither directive attribute SHALL be accepted with a fixed
position. The styles `heading` and `h1` to `h6` SHALL accept `pageBreakBefore`: `true` starts a new page, `right` a right-hand (odd)
page and `left` a left-hand (even) one, with a blank page without bands in between where needed, and `false`, the default,
nothing. A heading at the top of an empty page on the right side SHALL NOT start another one; a page with only spacers is empty,
and their height SHALL stay above the heading, and `spaceBefore` SHALL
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

### Requirement: Margins of facing pages
With `page.facingPages: true` the page SHALL take `marginInner` and `marginOuter`, and `marginLeft`, `marginRight` or a list in
`page.margins` SHALL fail parsing with a safe fix, also when the brand file sets one of the two. Without facing pages
`marginInner` and `marginOuter` SHALL fail.

#### Scenario: Left margin with facing pages
- **WHEN** a template sets `facingPages: true` and `marginLeft: 3`
- **THEN** parsing fails at that line naming `page.marginInner`, and `template fix` writes it

### Requirement: Place of the notes
`page.footnotes` SHALL take `page`, `marked` or `end` (the default). `true` and `false` SHALL fail with a safe fix that writes the place.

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

### Requirement: Comments
An HTML comment SHALL print nothing and SHALL leave no space, between blocks and inside text. A comment without `-->`, and text
after `-->` on the last line of a comment between blocks, SHALL fail with the line.

#### Scenario: Comment inside a sentence
- **WHEN** a paragraph reads `One <!-- note --> two.`
- **THEN** it prints "One two."

#### Scenario: Commented-out blocks
- **WHEN** a comment between two paragraphs holds a `:::pageBreak`
- **THEN** the paragraphs print as if the comment weren't there

### Requirement: Columns
`:::columns` SHALL place its `:::column` blocks next to each other, from left to right, with `gap` cm between them (0.5 by
default). A column SHALL have its `width`, or an equal share of what the others leave. `alignment` SHALL place a shorter column at
the `top`, in the `middle` or at the `bottom` of the row. The row SHALL stay on one page; when no page has room for it, its columns
SHALL follow each other in their own widths, with an overflow event. Columns that don't fit the text width SHALL fail with the widths.

#### Scenario: Image beside text
- **WHEN** a row with `alignment=middle` has an image in a 5 cm column and a longer paragraph in the other
- **THEN** the image is halfway the paragraph's height, and the text after the row is below both

#### Scenario: Not enough room on the page
- **WHEN** a heading and a row of columns don't fit below the text on a page
- **THEN** both go to the next page

#### Scenario: Columns from the data
- **WHEN** `:::columns` holds `:::each from=items` around a `:::column` and the record has three items
- **THEN** the row has three columns of equal width

### Requirement: Divider style
`styles.divider` SHALL set a divider's `color`, `thickness`, `width`, `alignment`, `spaceBefore` and `spaceAfter`, and with `text`
SHALL print that text instead of the line. With `atPageTop: false` a divider that would start a page the text runs on to SHALL be
left out.

#### Scenario: Ornament
- **WHEN** the style is `divider: { text: "* * *" }`
- **THEN** `---` prints "* * *", centred

#### Scenario: Closing divider at a page end
- **WHEN** the style has `atPageTop: false` and the text before a divider fills its page
- **THEN** the next page starts with the block after the divider

### Requirement: Attributes on a heading are reported
A `#` heading that ends in `{key=value}` SHALL print it as text and SHALL give a `HEADING_ATTRIBUTES` warning with the line.

#### Scenario: Page break on one heading
- **WHEN** a heading reads `# Afterword {pageBreakBefore=false}`
- **THEN** validation warns and names `:::heading`

### Requirement: Figures in their section
`:::image float=section` SHALL float as `float=true` does, but SHALL be placed before the next heading of the level of the section it
is in, or of a higher level; a deeper heading SHALL NOT wait for it. `float` on an image that a `:::group` or `:::column` keeps with
other blocks SHALL give a `FLOAT_IGNORED` warning.

#### Scenario: Next section
- **WHEN** a figure under `## One` doesn't fit on the page and `## Two` follows
- **THEN** the figure is at the top of the next page and "Two" is below it

#### Scenario: Subsection
- **WHEN** `### Detail` follows the figure first
- **THEN** "Detail" fills the page before the figure

### Requirement: Image style
`styles.image` SHALL set the `alignment`, `spaceBefore` and `spaceAfter` of images in the flow, and `:::image` SHALL take the same
properties over it. The space after a figure with a caption SHALL be below the caption.

#### Scenario: Figure without a caption
- **WHEN** the style is `image: { spaceAfter: 0.6 }` and an image has no caption
- **THEN** the block after it starts 0.6 cm below the image

### Requirement: One block that differs from its style
`:::divider` SHALL draw a divider with the properties of `styles.divider` it sets over that style. `:::paragraph` SHALL take
`firstLineIndent` over the paragraph style's.

#### Scenario: No indent
- **WHEN** the paragraph style has `firstLineIndent: 0.5` and a `:::paragraph firstLineIndent=0` follows a paragraph
- **THEN** its first line starts at the margin

### Requirement: A page with a positioned block isn't empty
A heading with `pageBreakBefore` SHALL start a new page when the current page holds a block at a fixed position, unless that block
repeats on every page.

#### Scenario: Title page
- **WHEN** a page holds only a title in a positioned `:::paragraph`, and `# Contents` has `pageBreakBefore: true`
- **THEN** "Contents" is on the next page

### Requirement: Default space before headings
Without `spaceBefore` in its styles a heading SHALL have 0.5 cm before it for `h1`, 0.4 cm for `h2`, 0.3 cm for `h3` and 0.2 cm for `h4`
to `h6`, left out at the top of a page, also when the heading starts the page with `pageBreakBefore`.

#### Scenario: A heading below a paragraph
- **WHEN** a `##` heading follows a paragraph and no style sets its space
- **THEN** 0.4 cm is added to the space after the paragraph

#### Scenario: The old look
- **WHEN** `styles.heading.spaceBefore` is 0
- **THEN** no space is added

### Requirement: Space around a quote
`styles.quote` SHALL accept `boxSpaceBefore` and `boxSpaceAfter` (cm, zero or more): space above the first and below the
last block of every quote, whatever those blocks are, outside its background, border and padding, and added to the
blocks' own space. The space before SHALL be left out at the top of a page and SHALL stay when a floating figure before the
quote moves to a later page. Where a quote starts or ends together with the quote around it, only the outer one's space
SHALL count. Setting only these properties SHALL NOT turn the quote's rule into a box. Without them the output SHALL be
unchanged.

#### Scenario: A quote that starts with a heading
- **WHEN** `styles.quote` is `{ background: "#EEEEEE", padding: 0.2, boxSpaceBefore: 0.5 }` and a quote holds a heading and two paragraphs
- **THEN** the box starts 0.5 cm lower than without the property, and the blocks in it stand as close together as without it

#### Scenario: After a figure that floats away
- **WHEN** a floating figure between a paragraph and such a quote moves to the next page
- **THEN** 0.5 cm stays between the paragraph and the box

#### Scenario: Negative space
- **WHEN** `styles.quote.boxSpaceBefore` is `-1`
- **THEN** parsing fails with a message naming `styles.quote.boxSpaceBefore` and its line

### Requirement: The splitRows attribute
`:::table` SHALL take `splitRows` with `true` or `false` (the default). Another value SHALL fail parsing with its line.

#### Scenario: Wrong value
- **WHEN** a template has `:::table splitRows=maybe`
- **THEN** parsing fails and names the line

### Requirement: The evenSpacing property
`theme.evenSpacing` and `evenSpacing` in the styles of headings, paragraphs, quotes, lists, captions and notes SHALL take `true` or `false`;
the style SHALL win over the theme. The default SHALL be `false`.

#### Scenario: A style without it
- **WHEN** the theme sets `evenSpacing: true` and `styles.quote` sets it to `false`
- **THEN** quotes are filled line by line

### Requirement: Settings for ligatures and kerning
`theme.ligatures` and `theme.kernStandardFonts` SHALL take `true` or `false`, with `false` as the default. A brand file SHALL be able to set
them.

#### Scenario: Default
- **WHEN** a template sets neither
- **THEN** its PDF has the same bytes as before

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

### Requirement: Endnotes in page notes
With `page.footnotes: marked` a page note SHALL be able to refer to an endnote, which SHALL be numbered at the first reference to the page
note. Any other reference from a note to a note SHALL fail, naming the line of the note.

#### Scenario: A remark with a source
- **WHEN** a text refers to `[^*a]` and then to `[^c]`, and the note `[^*a]` refers to `[^b]`
- **THEN** the note at the bottom of the page shows the reference `1`, and the text shows `2` for `[^c]`

#### Scenario: An endnote that refers to an endnote
- **WHEN** the note `[^b]` refers to `[^c]`
- **THEN** parsing fails at the line of `[^b]`

### Requirement: Image links
`:::image` SHALL accept `link`, and an image alone in a link that is alone in its paragraph SHALL be an image with that link. The
destination SHALL follow the rules of a link in the text: `http`, `https`, `mailto` or `#id`, placeholders bound per record, and the same errors.

#### Scenario: Link on the directive
- **WHEN** a `:::image` has `link="{{ url }}"` and the record's url is `https://shop.example`
- **THEN** the image links to `https://shop.example`

#### Scenario: Markdown form
- **WHEN** a paragraph consists only of `[![Shop](shop.png)](https://shop.example)`
- **THEN** the image is drawn as `![Shop](shop.png)` is, and links to `https://shop.example`

#### Scenario: Unsafe image link
- **WHEN** a `:::image` has `link="javascript:alert(1)"`
- **THEN** validation fails naming the links that are supported
