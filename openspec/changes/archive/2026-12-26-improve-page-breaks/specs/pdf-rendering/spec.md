## ADDED Requirements

### Requirement: Lines kept together at page breaks
A paragraph split over pages SHALL leave at least two of its lines on each page, and a paragraph of three lines or fewer
SHALL NOT be split, unless a page has no room for that. A block with `keepTogether: true` SHALL be on one page when it fits
on an empty one: a paragraph, a code block, a table, a whole quote or a whole list item.

#### Scenario: Last line
- **WHEN** all lines of a five-line paragraph but the last fit on the page
- **THEN** three lines are on the page and two on the next

#### Scenario: Short paragraph
- **WHEN** two lines of a three-line paragraph fit on the page
- **THEN** the paragraph starts the next page

#### Scenario: Kept quote
- **WHEN** `styles.quote.keepTogether` is true and half of a quote fits on the page
- **THEN** the whole quote is on the next page

### Requirement: Blocks kept with the next block
A heading, a divider, a paragraph that ends in a colon and a `:::paragraph` with `keepWithNext=true` SHALL be on the same page as
the start of the block after it: two lines of a paragraph (all of one of three lines or fewer), a kept-together block, a
table's header and first row, or an image with its caption. A longer paragraph SHALL take at least its last two lines
along. When that doesn't fit on an empty page the rule SHALL NOT apply.

#### Scenario: Lead-in line
- **WHEN** "You need:" is the last line that fits on a page and a list follows
- **THEN** "You need:" is on the next page with the list

#### Scenario: Divider
- **WHEN** a divider fits at the bottom of a page and the heading after it doesn't
- **THEN** both are on the next page

### Requirement: Spacers at the top of a page
A `:::spacer` that would be the first content of a page the layout started SHALL take no room. On the first page and after a
page break in the template it SHALL.

#### Scenario: Spacer after a full page
- **WHEN** a page is full and a spacer and a paragraph follow
- **THEN** the paragraph starts at the top margin of the next page

## MODIFIED Requirements

### Requirement: Automatic hyphenation
In hyphenated text, a word that doesn't fit on its line SHALL break, with a hyphen, at the last point the language's
patterns allow that fits, with at least three letters before and three after it. The last word of a paragraph, or of a line
that ends in a line break, SHALL NOT break unless it is wider than its line. A word with a soft hyphen SHALL break only
there. Words with characters other than letters, apostrophes and hyphens between their first and last letter, parts with
a capital after the first letter, and words with a code span SHALL NOT be hyphenated. No more than three lines in a row
SHALL end in an automatic hyphen, unless a word is wider than its line. Table cells, code blocks, the table of contents,
headers and footers SHALL NOT be hyphenated. Without the setting the output SHALL be unchanged.

#### Scenario: Dutch compound
- **WHEN** Dutch text is hyphenated and `verantwoordelijkheid` doesn't fit on the line
- **THEN** the line ends in a part such as `verantwoorde-` and the next line starts with the rest

#### Scenario: Typed soft hyphen
- **WHEN** a word has one soft hyphen and its text is hyphenated
- **THEN** the word breaks at that soft hyphen or not at all

#### Scenario: Address
- **WHEN** `www.voorbeeldwebsite.be` doesn't fit on the line
- **THEN** it moves to the next line whole

#### Scenario: Value from the data
- **WHEN** a value bound from a placeholder is hyphenated
- **THEN** the layout report gives each part its data path, without the added hyphen

#### Scenario: Last word
- **WHEN** the last word of a paragraph doesn't fit on its line
- **THEN** it is on the last line whole

### Requirement: Page footnote layout
With `page.footnotes: true` a note SHALL print at the bottom of every page that refers to it, above the footer, in order of
their first reference on the page, below a short rule, and a reference SHALL link to the note on its page. A line or table row
whose notes don't fit below it SHALL move to the next page. A note that doesn't fit under the first line of a page SHALL
continue at the bottom of the next page, where it counts as that page's note. Body content SHALL NOT overlap the notes.

#### Scenario: Reference near the bottom
- **WHEN** a paragraph's last line on a page refers to a note and the note doesn't fit below that line
- **THEN** the line and the note are on the next page

#### Scenario: Note longer than a page
- **WHEN** a note is longer than a page
- **THEN** it starts on the page of its reference and continues on the next pages, every line printed once

#### Scenario: Second reference
- **WHEN** page 1 and page 3 refer to the same note
- **THEN** it prints on both pages with the same number, and each reference links to the note on its page
