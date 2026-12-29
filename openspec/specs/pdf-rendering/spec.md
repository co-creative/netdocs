# pdf-rendering Specification

## Purpose
How the layout engine turns blocks into pages: text flow, pagination, tables, header and footer, fonts, images, deterministic and extractable output.

## Requirements

### Requirement: Flowing text layout
The renderer SHALL wrap heading and paragraph text to the available width at word boundaries, honour hard line
breaks, and apply the block's alignment (left, center, right, justify). A line SHALL be able to mix styles: regular,
italic, bold, bold italic, code (the code font) and links (the accent colour). Each piece SHALL be measured in its
own face, and a word SHALL stay whole across a change of style. A word wider than the line SHALL be broken at the
character that no longer fits. Justified paragraphs SHALL leave their last line, and every line that ends in a hard
line break, unstretched.

#### Scenario: Long paragraph wraps within the margins
- **WHEN** a paragraph is longer than one line at the page's content width
- **THEN** every line of the rendered text lies within the left and right margins, and no words are lost

#### Scenario: Justified paragraph
- **WHEN** a paragraph with alignment justify spans three lines
- **THEN** the first two lines end at the right margin and the last line starts at the left margin without extra
  word spacing

#### Scenario: Mixed styles in one line
- **WHEN** a paragraph reads ``Total **due** in *30* days, see `ref` `` (with `ref` as a code span)
- **THEN** one line holds runs in regular, bold, italic and the code font, and the extracted text is
  "Total due in 30 days, see ref"

#### Scenario: Hard line break
- **WHEN** a paragraph line ends with a backslash or two spaces and is followed by another line
- **THEN** the text after it starts on a new line

### Requirement: Pagination
Blocks SHALL flow from page to page: when a block does not fit in the remaining space it SHALL continue on (or
move to) the next page, and a page-break block SHALL start a new page. Positioned blocks SHALL be drawn at their
absolute position on the current page and SHALL NOT affect the flow.

#### Scenario: Paragraphs continue on the next page
- **WHEN** the paragraphs of a document need more than one page
- **THEN** the PDF has as many pages as needed and the text continues in order

#### Scenario: Positioned block does not move the flow
- **WHEN** a paragraph positioned at left 2 cm, top 3 cm precedes a flowing heading
- **THEN** the heading starts at the top margin of the page as if the positioned block were absent

### Requirement: Tables across pages
Tables SHALL lay out columns with the declared widths (remaining width shared by columns without a width, scaled
down when the total exceeds the content width), wrap cell text (with inline styles), align cells per column as the
pipe table's delimiter row says, shade alternate rows when zebra is on, and repeat the header row at the top of
every page the table continues on. A row that fits on an empty page SHALL NOT be split, unless the table has `splitRows`. A row
that doesn't fit on an empty page SHALL be split between lines; a header row that doesn't fit SHALL be a rendering error.

#### Scenario: Header row repeats
- **WHEN** a table with 120 rows spans three pages
- **THEN** each of the three pages starts the table part with the header row

#### Scenario: Right-aligned amounts
- **WHEN** a column's delimiter is `---:`
- **THEN** the right edge of every value in that column lies at the column's right padding edge

### Requirement: Page header and footer
The renderer SHALL draw the theme's header text at the top and the footer text plus "page X / Y" at the bottom
of every page, where Y is the final page count.

#### Scenario: Page count on every page
- **WHEN** a document renders to 3 pages
- **THEN** the footers read "1 / 3", "2 / 3" and "3 / 3"

### Requirement: Explicit, embedded fonts
A template SHALL be able to declare font families with font files for regular, bold, italic and bold italic
(paths relative to the template; missing styles fall back to the regular file): TrueType, OpenType with CFF outlines,
WOFF or WOFF2, recognised by their content. Declared fonts SHALL be embedded in the PDF. A font name that is not
declared SHALL resolve to the matching PDF standard font (Helvetica, Times, Courier, with Arial as an alias of
Helvetica), and any other name SHALL fail validation. The renderer SHALL NOT read fonts from the operating system.
Where the runtime can't decode WOFF2 (the browser), such a font SHALL fail validation with a message to convert it.

#### Scenario: Accented text with a declared font
- **WHEN** a template declares a font family from a TrueType file and renders "Factuur € 1.234,50 café garçon"
- **THEN** the PDF embeds that font and the extracted text equals the input

#### Scenario: Unknown font name
- **WHEN** `theme.fontName` is "Brand Sans" and no font family with that name is declared
- **THEN** validation fails with an error naming the font

#### Scenario: OpenType CFF font
- **WHEN** a template declares a `.otf` font with CFF outlines and renders "café"
- **THEN** the PDF embeds it as a CIDFontType0 font and the extracted text equals the input

#### Scenario: WOFF2 font
- **WHEN** a template declares a `.woff2` font and renders outside the browser
- **THEN** the text renders as with the same font as `.ttf`

### Requirement: Images
Image blocks SHALL accept PNG, JPEG and SVG files, sized by width and/or height with the aspect ratio kept unless
disabled, either flowing (with alignment) or at an absolute position. Other formats SHALL fail validation.

#### Scenario: BMP rejected
- **WHEN** an image block refers to a .bmp file
- **THEN** validation fails with an error stating that only PNG, JPEG and SVG are supported

#### Scenario: SVG logo
- **WHEN** an image block refers to an SVG file with a `viewBox` and a width of 3 cm is given
- **THEN** the image is drawn 3 cm wide with the height following the `viewBox` aspect ratio

### Requirement: Platform independence
Rendering the same template and data SHALL produce the same layout on Windows, Linux and macOS, and in the browser
(Blazor WebAssembly), without native libraries. The library SHALL use no API that the browser doesn't support.

#### Scenario: Linux CI renders the examples
- **WHEN** the test suite runs on a Linux runner
- **THEN** the shipped examples render and their text reads back correctly

#### Scenario: Browser renders the same bytes
- **WHEN** the invoice example is rendered in Blazor WebAssembly with the same template, data and assets
- **THEN** the PDF is byte-identical to the one rendered on the desktop

#### Scenario: Browser-unsupported API
- **WHEN** library code calls an API that is unsupported on the browser platform
- **THEN** the build fails

### Requirement: Deterministic output
Rendering the same template, data, assets and options twice SHALL produce byte-identical PDFs. The creation date
SHALL be a fixed value unless the caller supplies one, and the document ID SHALL be derived from the content.

#### Scenario: Two renders, same bytes
- **WHEN** the invoice example is rendered twice with the same input
- **THEN** both PDF files are byte-identical

### Requirement: Extractable text
Text SHALL be written so that standard text extraction returns it in reading order with spaces between words.

#### Scenario: Read back with spaces
- **WHEN** a paragraph "Thank you for your trust." is rendered and the page text is extracted
- **THEN** the extracted text contains "Thank you for your trust."

### Requirement: Lists and block quotes
Bullet and ordered lists SHALL be rendered with a marker (`•` at the first level, `–` at the second, then
alternating; ordered lists with their start number and delimiter) and the item content indented, continuation
lines hanging under the text. Nested lists SHALL indent further. Loose lists SHALL separate items by the paragraph
gap; tight lists SHALL NOT. Block quotes SHALL be indented with a rule in the accent colour along their left side.
Lists and quotes SHALL split across pages between lines, and a marker SHALL stay with its item's first line.

#### Scenario: Nested list
- **WHEN** a bullet list has an item with a nested bullet list
- **THEN** the nested items start further right with `–` markers, and every item's text extracts in order

#### Scenario: Ordered list with a start number
- **WHEN** an ordered list starts with `3.`
- **THEN** its items are numbered 3, 4 and 5, right-aligned in one column

#### Scenario: Quote across a page break
- **WHEN** a block quote starts near the bottom of a page and continues on the next
- **THEN** both parts are indented and both have the left rule

### Requirement: Code blocks
Fenced and indented code blocks SHALL be set in the code font (`theme.codeFontName`, default Courier) on a light grey
background, with spaces kept and no justification. A line too long for the width SHALL break at the character that
no longer fits.

#### Scenario: Code in an archival PDF without a declared code font
- **WHEN** a template with a code span renders as PDF/A-2b and `theme.codeFontName` is a standard font
- **THEN** validation fails stating that PDF/A needs an embedded (declared) font

#### Scenario: Spaces kept
- **WHEN** a fenced code block contains `a   b` with three spaces
- **THEN** the PDF shows the three spaces, in the code font

### Requirement: Links
A link SHALL be drawn in the accent colour and SHALL be clickable: each line a link covers SHALL get a link
annotation over its text, with the print flag and no border: a URI action for `http`, `https` and `mailto`, a
destination on the target's page and position for an internal link (`#id`). Links SHALL be allowed in PDF/A-2b and
PDF/A-3b output.

#### Scenario: Link across a line break
- **WHEN** a link's text wraps over two lines
- **THEN** the page has two link annotations with the same URI, one over each line's part

#### Scenario: Link in an archival PDF
- **WHEN** a template with links renders as PDF/A-2b
- **THEN** veraPDF reports the file as compliant

#### Scenario: Internal link
- **WHEN** a link on page 1 names a heading on page 3
- **THEN** its annotation's destination is page 3, at the heading's top

### Requirement: Page sizes
Every page SHALL have the size of `page.size` or of `page.widthCm` and `page.heightCm`; margins, bands and positioned
blocks SHALL keep their meaning on it.

#### Scenario: A5
- **WHEN** `page.size: A5`
- **THEN** every MediaBox is 419.53 × 595.28 points

### Requirement: Footnote layout
A footnote reference SHALL be drawn at 0.65 times the text size with its baseline raised by 0.35 times the size, and
SHALL be a link to its note. A note SHALL start with its number, its text hanging under the number.

#### Scenario: Superscript marker
- **WHEN** a 10 pt paragraph has a reference to note 1
- **THEN** the "1" is a 6.5 pt run 3.5 pt above the line's baseline, linked to the note's page

### Requirement: Existing documents unchanged
A template that uses none of heading links, footnotes, `:::toc` or `outline` SHALL render to the same bytes as
before.

#### Scenario: Example unchanged
- **WHEN** the invoice example renders
- **THEN** its bytes equal those of the previous version

### Requirement: First-line indent
A paragraph SHALL indent its first line by `styles.paragraph.firstLineIndent` when it directly follows another
paragraph in the same containers; the first paragraph after a heading, list, quote, image, table, code block, divider
or directive SHALL NOT be indented.

#### Scenario: Book paragraphs
- **WHEN** `styles.paragraph.firstLineIndent` is 0.5 and a heading is followed by two paragraphs
- **THEN** the first paragraph starts at the margin and the second paragraph's first line starts 0.5 cm in

### Requirement: Boxed quotes
A block quote SHALL be drawn with the left rule by default. With `styles.quote.background` it SHALL be filled behind
its text; with `border: box` framed on four sides, with `border: none` drawn without a rule; `borderColor` SHALL set
the colour of the rule or frame (the accent colour by default) and `padding` the space between the text and the box.
A quote split over pages SHALL get its box on each page.

#### Scenario: Side note
- **WHEN** `styles.quote` sets `background: "#F4EEF6"`, `border: none` and `padding: 0.3`
- **THEN** each block quote prints on a filled box with 0.3 cm between the box's edges and the text

### Requirement: Running headers
A heading token in a band SHALL print the first heading of that level that starts on the page, else the last one
before it; a level-1 heading SHALL clear `{h2}`. The band SHALL keep the lines its text needs with one-letter titles,
and a longer title SHALL be shortened to fit them, ending in an ellipsis, so the body has the same top on every page.

#### Scenario: Long chapter title
- **WHEN** `theme.headerText` is `"{h1}"` and a chapter title is wider than the text block
- **THEN** the header shows the start of the title ending in `…` on one line, and the body starts where it does with a
  one-line header

#### Scenario: Section cleared by a new chapter
- **WHEN** `theme.headerText` is `"{h2}"` and page 7 starts chapter 2 before any of its sections
- **THEN** page 7's header is empty

### Requirement: Mirrored margins
With facing pages, the flow content and the bands of every even page SHALL be shifted right by the difference
between the outer and the inner margin; positioned blocks SHALL keep their page coordinates.

#### Scenario: Inner margin
- **WHEN** `page.facingPages` is true, `marginInner` is 2.5 and `marginOuter` is 1.5
- **THEN** body text starts 2.5 cm from the left edge on page 1 and 1.5 cm from it on page 2

### Requirement: Per-character font fallback
A character the face of its text has no glyph for SHALL be set in the first family of `theme.fallbackFonts` that
has it, in the same bold and italic; the other characters SHALL keep their face. This SHALL hold for all text,
including headers, footers, page numbers, the table of contents, list markers and code blocks. Spaces, tabs, line
breaks and soft hyphens SHALL stay in the text's face. The line height SHALL NOT change because of a fallback glyph.

#### Scenario: Subscript from a fallback font
- **WHEN** the body font lacks `₂`, `theme.fallbackFonts` is `[IBM Plex Sans]`, and a paragraph contains `CO₂`
- **THEN** `CO` is written in the body font and `₂` in IBM Plex Sans, and the text reads `CO₂`

#### Scenario: No font has the character
- **WHEN** neither the body font nor any fallback has a character of a data value
- **THEN** rendering fails with the template line and the data path of the value

#### Scenario: Standard body font
- **WHEN** the body font is Helvetica, `theme.fallbackFonts` is `[IBM Plex Sans]`, and the text contains `≈`
- **THEN** validation passes and `≈` is written in IBM Plex Sans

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

### Requirement: Pair kerning
Text in a declared font SHALL be kerned with the pairs of the font's `GPOS` `kern` feature, or without one of its `kern` table. With
`theme.kernStandardFonts` Helvetica and Times SHALL be kerned with the pairs of Adobe's font metrics; without it the standard fonts SHALL
NOT be kerned. Measuring, line breaking, the PDF and the SVG pages SHALL use the same values. A pair with a space, a fixed-pitch font and a
pair over two faces SHALL NOT be kerned. A damaged table SHALL give no kerning and no error.

#### Scenario: A kerned word
- **WHEN** "AVATAR" is set in Lato
- **THEN** the `V` starts closer to the `A` than the `A`'s advance width, by the value in the font, and the extracted text is "AVATAR"

#### Scenario: Line breaking
- **WHEN** a word fits the line only with its kerning
- **THEN** it isn't broken

#### Scenario: A standard font
- **WHEN** "AVATAR" is set in Helvetica with `kernStandardFonts: true`
- **THEN** its width is smaller by the pairs in Adobe's metrics, and the extracted text is "AVATAR"

### Requirement: Scripts the layout can't set
Text in a script that runs from right to left or needs shaping (Hebrew, Arabic, Syriac, Thaana, N'Ko, the Indic scripts, Thai,
Lao, Tibetan, Myanmar, Khmer, Mongolian and the like) SHALL fail validation or rendering with an error naming the
script, the character, the template line and the field, also when a declared or fallback font has the glyphs. Currency signs
SHALL be accepted wherever they are encoded.

#### Scenario: Arabic from the data
- **WHEN** a declared font has Arabic letters and the field `name` holds an Arabic word
- **THEN** rendering fails with "in 'name' is Arabic text, which isn't supported" and the line of the placeholder

#### Scenario: Baht sign
- **WHEN** a declared font has `฿` and a field holds "฿ 100"
- **THEN** the document renders

### Requirement: Split table rows
A split row SHALL break all its cells at the same height, with at least two lines of the row on each page where there is room, no text
lost or repeated, and the row's fill, borders and padding on every part. In a tagged PDF the parts SHALL be one row element.

#### Scenario: A row taller than a page
- **WHEN** a cell has 100 lines and a page holds 40
- **THEN** the row is on three pages, each with the header row, and the text is complete and in order

#### Scenario: splitRows
- **WHEN** a table has `splitRows=true` and five of a row's ten lines fit on the page
- **THEN** five lines are on the page and five on the next

#### Scenario: Without splitRows
- **WHEN** a ten-line row doesn't fit in the room left but fits on a page
- **THEN** it starts the next page

### Requirement: Even spacing
With `evenSpacing` the lines of a justified paragraph SHALL be broken so that the sum of the squared stretch per space, with a cost for
each hyphen and without the last line, is the smallest possible. The rules for hyphenation SHALL stay the same. Without it the breaks
SHALL be those of filling line by line.

#### Scenario: A wide gap spread out
- **WHEN** filling line by line gives a tight line followed by one with wide gaps, and moving a word down evens them
- **THEN** with `evenSpacing` the word is on the next line

#### Scenario: Off by default
- **WHEN** a template doesn't set `evenSpacing`
- **THEN** its PDF has the same bytes as before

### Requirement: Ligatures
With `theme.ligatures` text in a declared font SHALL use the Latin ligatures of the font's `GSUB` `liga` feature, in measuring, line breaking,
the PDF and the SVG pages alike. Code, fixed-pitch fonts and letters in two styles SHALL NOT be joined. The extracted text SHALL have the
letters. A damaged table SHALL give no ligatures and no error.

#### Scenario: A ligature
- **WHEN** "office" is set with `ligatures: true` in a font with an `ffi` ligature
- **THEN** the PDF shows one glyph for `ffi` and the extracted text is "office"

#### Scenario: A break inside
- **WHEN** a soft hyphen in "of-fice" breaks the word
- **THEN** the lines are "of-" and "fice", each with its own letters

### Requirement: Marks that fit their page
The layout SHALL give two different notes on one page different marks, also when a note starts on the page after its reference, and the
same note one mark on a page. The marks in a repeated table header SHALL NOT be used for other notes on its page. When a longer mark moves its reference to another page, the document SHALL be laid out again until the marks
fit their pages, in a limited number of layouts.

#### Scenario: A mark that moves its own line
- **WHEN** the second mark of a page moves its line to the next page, where one asterisk would let it move back
- **THEN** the layout ends, and no page has two notes with the same mark

### Requirement: Clickable images
An image with a link SHALL have one link annotation over exactly the drawn image, on the page the image is placed on, also when it
floats, stands in a column or a group, has a fixed position or is repeated on later pages. Its caption SHALL NOT be part of it.

#### Scenario: Floating image with a link
- **WHEN** a floating image with a link moves to the top of the next page
- **THEN** its link annotation is on that page, over the image

#### Scenario: Link in the caption
- **WHEN** an image with a link has a caption with another link
- **THEN** the image and the caption's text each have their own link annotation

### Requirement: Bounded allocations
What a render allocates SHALL be kept within a limit for a one-page invoice with embedded fonts, a report of about 20 pages and a table of
10,000 rows, checked by tests. Reducing it SHALL NOT change a byte of the output. Memory kept between renders SHALL be limited to what
belongs to the template and buffers of at most 1 MB each.

#### Scenario: More allocated than before
- **WHEN** a change makes the invoice allocate more than its limit
- **THEN** a test fails with the number of bytes and the limit

#### Scenario: Parallel renders
- **WHEN** 24 threads render different records with one `DocumentTemplate`
- **THEN** each PDF has the same bytes as when it is rendered alone

### Requirement: Characters written in parts
Text with a character written as a base character and combining marks SHALL be laid out, measured and written as the composed character of Unicode's
normalization form C when the font of the text has a glyph for it. When the font has the parts but not the composed character, the parts SHALL be
kept. When it has neither, the composed character SHALL be taken from a fallback font that has it.

#### Scenario: Name from macOS
- **WHEN** a record has the name `Zoe` followed by U+0308
- **THEN** the PDF has the same bytes as with the name `Zoë`, also in tables, code, headers and the text of an SVG

#### Scenario: Font with only the parts
- **WHEN** the font has glyphs for `e` and U+0301 but not for `é`
- **THEN** the document renders with both glyphs, as before

#### Scenario: No composed character
- **WHEN** the text has `q` followed by U+0303 and the font has no glyph for U+0303
- **THEN** the error names U+0303 and the field
