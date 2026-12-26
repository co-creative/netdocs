## MODIFIED Requirements

### Requirement: Every construct is rendered or rejected
Each CommonMark construct SHALL be rendered, or SHALL fail validation with a message naming the construct and the
template line. Raw HTML (blocks and inline) other than `<br>` and comments, an image inside running text, and a link whose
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

### Requirement: Hard line break tag
`<br>` (also `<br/>` and `<br />`) SHALL be a hard line break wherever inline Markdown is allowed, table cells
included. Every other HTML tag SHALL stay rejected; a comment isn't a tag.

#### Scenario: Two lines in a cell
- **WHEN** a pipe table cell reads `{{ street }}<br>{{ city }}`
- **THEN** the cell shows the street and the city on two lines and the row is two lines tall

## ADDED Requirements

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
