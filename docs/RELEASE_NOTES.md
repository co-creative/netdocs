# Release Notes

## Unreleased

- The agent skill gives the command that runs the `netpdf` tool without installing it, and has the pages it links to, so it can be read without a network. See [The agent skill](AGENT_SKILL.md).

## 1.6.0

Released 2026-12-29.

- `DocumentTemplate.RenderAll` renders many records, such as a mail merge: one document per record, with optional settings for each. An image that
  the template names, such as a logo, is read and decoded once for the whole run. See [A mail merge](LIBRARY_USAGE.md#a-mail-merge).
- `DocumentTemplate.RenderMerged` and `netpdf template render --merged` render many records into one PDF for a printer, with each font and image in it
  once. `MergeSettings.DoubleSided` (`--double-sided`) starts every document on the front of a sheet. See
  [One PDF to print](LIBRARY_USAGE.md#one-pdf-to-print).
- `netpdf merge` writes what the files share, such as a logo or the same font subset, once: 500 invoices of 10.1 MB become one file of 1.7 MB. The
  pages look the same.
- **Fixed:** `netpdf merge` and `netpdf split` dropped links to a page, such as those of a table of contents. They now go to the same page in the new
  file; a part of a split document leaves out links to pages it doesn't have.
- **Fixed:** a name with its accents stored apart (`e` and U+0301 for `é`, as macOS writes it) failed with most fonts, or printed the accent beside its
  letter. It now prints as the one character it is. See [Accents](TEMPLATE_FORMAT.md#accents).

## 1.5.1

Released 2026-12-29.

- **Faster, above all on a server:** a render allocates much less memory, so the garbage collector stops the threads less often. A one-page
  invoice with embedded fonts allocates 75% less, a report of 17 pages 64% less and a table of 10,000 rows 74% less. With the
  server collector, about half as many reports again are rendered per second on 24 threads, and 70% more large tables on 12. The output
  is the same.
- **Images are read once per document** instead of twice. `netpdf template render` reads an image that the template names, such as a
  logo, once for all records. So every document of a run has the same logo, also when the file is replaced meanwhile.
- The guide says how to render many documents at the same time, with numbers: [On a server](LIBRARY_USAGE.md#on-a-server).
- **Fixed:** in a tagged PDF, a link in a block with `pages=all` or `pages=following`, or in a table's repeated header row, had no `Link`
  element on the later pages, so a document with `accessibility: pdfua-1` didn't comply with PDF/UA. All its annotations now
  belong to one `Link` element. See [Accessibility](TEMPLATE_FORMAT.md#accessibility).

## 1.5.0

Released 2026-12-28.

- An image can be a link: `:::image path="qr.svg" alt="The shop" link="https://shop.example"`, or `[![The shop](qr.svg)](https://shop.example)`
  for an image on its own line. All of the image is clickable, also in a float, a column or a group, and a caption keeps its
  own links. It takes the destinations of a link in the text. See [Image](TEMPLATE_FORMAT.md#image).

## 1.4.0

Released 2026-12-28.

The same as 1.4.0-preview.1. New since 1.3.0, both for `page.footnotes: marked`:

- **Changed:** the asterisks of the notes on the page start again on every page, so a page with one note has `*`. Lines with a mark
  can break elsewhere.
- A note on the page can refer to a numbered endnote. See [Footnotes](TEMPLATE_FORMAT.md#footnotes).

## 1.4.0-preview.1

Released 2026-12-28.

- **Changed:** with `page.footnotes: marked` the asterisks start again on every page, instead of at every heading that starts a page.
  A page with one note always has `*`. See [Footnotes](TEMPLATE_FORMAT.md#footnotes).
- A note on the page can refer to a numbered endnote, for example to cite a source: `[^*remark]: As shown before.[^source]`.

## 1.3.0

Released 2026-12-28.

Everything from the two previews below; nothing else changed since 1.3.0-preview.2. New since 1.2.0:

- Notes at the bottom of the page and endnotes in one document, with `page.footnotes: marked`.
- Finer typesetting, off by default: `evenSpacing`, `theme.ligatures` and `theme.kernStandardFonts`.
- **Changed:** a table row taller than a page is split over the pages; it failed the render before. `splitRows=true` splits more rows.
- **Changed:** a footnote reference straight after an exclamation mark is a reference; it was printed as written before.
- Less memory for long tables and long texts.

## 1.3.0-preview.2

Released 2026-12-28.

- The asterisks of page notes (`page.footnotes: marked`) have the size of the text. In 1.3.0-preview.1 they were as small and high
  as the numbers, and easy to miss.

## 1.3.0-preview.1

Released 2026-12-28.

- `page.footnotes: marked` prints notes at the bottom of the page and endnotes in one document: a note whose label starts with `*`
  (`[^*remark]`) is on the page, marked `*`, and the others are numbered endnotes. See [Footnotes](TEMPLATE_FORMAT.md#footnotes).
- A footnote reference straight after an exclamation mark (`Wow![^note]`) is a reference. Before, it was read as an image and
  printed as written, with a warning.
- `theme.ligatures: true` sets the ligatures of declared fonts (`fi`, `fl`, `ffi`), and `theme.kernStandardFonts: true` kerns
  Helvetica and Times. Both are off by default. See [Fonts](TEMPLATE_FORMAT.md#fonts).
- `evenSpacing: true`, in the theme or in a style, chooses the line breaks of a justified paragraph together, so that the spaces
  between the words are more alike. See [Even spacing](TEMPLATE_FORMAT.md#even-spacing).
- A table row taller than a page is split over the pages instead of failing the render. `splitRows=true` on `:::table` also splits
  the rows that would move to the next page whole. See [Table](TEMPLATE_FORMAT.md#table).
- Rendering allocates less memory: about 30% less for long tables and half for long texts, and a long table
  has about a quarter less in memory at its peak. The output is the same.

## 1.2.0

Released 2026-12-28.

- An agent skill, `netdocs`, teaches a coding agent to use the library. See [The agent skill](AGENT_SKILL.md).
- The documentation has the same structure as the other co-creative libraries, with a Tools tab for the `netpdf` command, the
  MCP server and the playground. Pages moved: `templating/template-format` is now `TEMPLATE_FORMAT`, the other pages of
  `templating/` likewise, and `agents` is now `MCP`. Links to the old addresses no longer work.

## 1.2.0-preview.1

Released 2026-12-28.

- `styles.quote` takes `boxSpaceBefore` and `boxSpaceAfter`: the space above and below the whole quote, outside its box, whatever
  is in it. `spaceBefore` and `spaceAfter` are still those of each paragraph in the quote.

## 1.1.0

Released 2026-12-27.

- The library also targets .NET 10. The `netpdf` tool still needs .NET 11.
- **Changed:** declared fonts are kerned: pairs such as `AV` and `To` stand closer, as the font's designer set them. Lines get
  slightly shorter or longer, so a line or page can break elsewhere. The standard fonts aren't kerned.
- **Changed:** headings have space before them by default (0.5 cm for `h1`, 0.4 for `h2`, 0.3 for `h3`, 0.2 for `h4` to `h6`), except at
  the top of a page. A document with headings gets longer. For the old look: `styles.heading.spaceBefore: 0`.
- **Changed:** text in Hebrew, Arabic, the Indic scripts, Thai and similar scripts fails with an error that names the script. With a font
  that has the letters it printed in the wrong order or form until now. See
  [Scripts that aren't supported](TEMPLATE_FORMAT.md#scripts-that-arent-supported).
- An empty page is written without compression, in the same bytes on every .NET version.
- New: [Why Net.Code.Pdf](WHY.md), a fuller [page for agents](FOR_AGENTS.md) and a
  [roadmap](https://github.com/co-creative/netdocs/blob/master/ROADMAP.md).

## 1.0.0

Released 2026-12-26.

The first stable version. The API follows semantic versioning from here: a breaking change comes only with a new major version. `--prerelease` is no longer needed to install the packages.

- A new example, a booklet with a cover, floating figures, columns and dividers; it is also a playground sample.

## 0.1.0-preview.17

Released 2026-12-26.

- **Fixed:** a heading with `pageBreakBefore` printed over a page that held only blocks at a fixed position, such as a title page.
- `:::image float=section` keeps a floating figure in its section: the next heading of that level waits for it.
- `styles.image` with `alignment`, `spaceBefore` and `spaceAfter`, and the two spaces on `:::image`. A figure with a caption has the
  space after it below the caption.
- `:::divider` for one divider with its own look, with the properties of `styles.divider`.
- `:::paragraph` takes `firstLineIndent`; `0` turns the style's indent off.
- `float` on an image that can't float (in a `:::group` or `:::column`) gives a `FLOAT_IGNORED` warning.

## 0.1.0-preview.16

Released 2026-12-26.

- `:::columns` puts blocks next to each other: an image beside text, or a row of cards from an array. Each `:::column` takes a
  width or a share of the rest; `alignment` places the shorter ones at the top, in the middle or at the bottom.
- `styles.divider` gives `---` a colour, thickness, width, alignment and space of its own, or prints a text such as `* * *`
  instead of a line. `atPageTop: false` leaves it out where a page ends just before it.
- Comments: `<!-- ... -->` isn't printed, between blocks and inside text.
- `<tspan>` in SVG text: other fonts, sizes and colours inside a text, and several lines in one `<text>`. `baseline-shift` was
  ignored and now fails.
- A `#` heading that ends in `{key=value}` gives a `HEADING_ATTRIBUTES` warning: it prints as text.
- **Changed:** the space before a divider (0.1 cm) is left out at the top of a page, as for every other block.
- Fixed: a positioned paragraph or image inside a `:::group` counted in the group's height.

## 0.1.0-preview.15

Released 2026-12-26.

**Two more names change, the last before 1.0.** `netpdf template fix` rewrites both; change a brand file by hand.

- With `page.facingPages` the margins at the sides are `page.marginInner` and `page.marginOuter`. `marginLeft`, `marginRight` and
  a list in `page.margins` fail there: they meant inner and outer, which was easy to get wrong.
- `page.footnotes` is `page` or `end`, where the notes print, instead of `true` or `false`.
- A caption is a `caption` in the layout report, no longer a `paragraph`.

New:

- `:::group` keeps any blocks together on one page, or lets one quote split when its style says `keepTogether`.
- `keepTogether` and `keepWithNext` both work on `:::paragraph`, `:::table` and `:::group` and in the styles of paragraphs, quotes,
  lists and code.
- `:::image float=true`: a figure that doesn't fit goes to the next page and the text fills this one.
- `:::heading` for one heading that differs from its style, such as a chapter that starts no page.
- `header: false`, `footer: false` and `pageNumber: false` in a heading's style leave the bands out on its pages.
- A block that stays with the next counts the space before that block, such as a boxed quote's padding.

Fixed:

- A heading with `pageBreakBefore` starts no second page after a `:::pageBreak` and a `:::spacer`: it left an empty page. The
  spacer's height stays above the heading.

## 0.1.0-preview.12

Released 2026-12-26.

**Template names and .NET names change once, before 1.0.** Run `netpdf template fix --template <file>` on each template: it
writes the new names and puts the margins in their new order. A template with an old name fails, naming the new one.

- `page.marginsCm: [top, left, bottom, right]` is now `page.margins: [top, right, bottom, left]`, the order of CSS, or one
  number for all four. `page.widthCm`, `heightCm`, `marginTopCm` and the others lose their `Cm`. All lengths are in centimetres.
- Directive attributes have one spelling: `left`, not `leftCm`; `path`, not `imagePath`. `:::spacer` takes `height` instead of
  `spacingCm`. A brand file has the same keys; change it by hand.
- Every public type is in the namespace `Net.Code.Pdf.Templating`: remove the `using` lines for `.Abstractions` and `.Assets`.
- Reports, diagnostics, fixes, `ValidationResult` and `RenderedDocument` have no public constructor. `LayoutReport.Version` and
  `CheckReport.Version` are now `JsonVersion`. `ValidationResult.Diagnostics` gives each error with its template line.

New in templates:

- `:::paragraph` takes `fontName`, `color`, `spaceBefore`, `spaceAfter`, `lineHeight` and `hyphenate`, besides the size, style and
  alignment it took.
- The body of a `:::image` is its caption, in inline Markdown.
- Headings of level 6 (`######`), with `styles.h6`.
- `template fix` keeps going until nothing is left to fix (it stopped after 10 rounds).
- An unknown key lists the keys that exist, and common guesses (`title`, `theme.font`, `src`) name the right one.

**Pages can break in other places than before**, because of the page break rules below. Look at your documents, or compare
them with `template snapshot`, when you upgrade.

- Page breaks leave no single lines: a paragraph keeps at least two lines on each page, and one of up to three lines isn't
  split. A paragraph that ends in a colon and a divider stay with the block after them, as a heading does, and an image stays
  with its whole caption. A `:::spacer` is left out at the top of a page the text runs on to.
- `keepTogether: true` keeps a paragraph, quote, list item or code block on one page (in `styles`), and a `:::paragraph` or
  `:::table` (as an attribute). `keepWithNext=true` keeps a `:::paragraph` or `:::image` with the block after it.
- `styles.h1.pageBreakBefore: right` starts each chapter on a right-hand page (`true`: the next page), for every heading level.
  Its `spaceBefore` then counts at the top of the page.
- With `page.footnotes` a note prints on every page that refers to it, with the same number. Before, only the first page had
  it.
- Hyphenation keeps at least three letters before the hyphen (was two) and doesn't break the last word of a paragraph.
- `netpdf` reads and writes UTF-8 when its input or output is a file or a pipe. On Windows
  `netpdf template layout ... > report.json` lost characters such as `€` and `•`, and `--data -` could misread them.
- A quote with a background, border or padding keeps its padding at the top of a page and in every part when it breaks
  over pages.
- Two footnote references in a row print as `1,2` instead of `12`.
- An image's title is inline Markdown, so its caption can have emphasis, links, code and footnote references. Before,
  they printed as written and the note was missing. To print a `*` or `_` as such, escape it.

## 0.1.0-preview.11

Released 2026-12-25.

- Automatic hyphenation: `theme.hyphenate: true` breaks long words with a hyphen in the language of `culture`, for
  Dutch, French, German and English; `theme.hyphenate: nl` names the language. It holds for paragraphs, list items,
  quotes, captions and notes, and `hyphenate` in a style turns it on or off for that element. A word with a soft hyphen
  breaks only there. Without the key nothing changes.
- Footnotes at the bottom of the page: `page.footnotes: true` prints each note on the page that refers to it, under a
  short rule and in smaller type. A line moves to the next page with its note when the note doesn't fit; a very long note
  continues there. Without the key notes stay endnotes. The layout report names such a note `footnote`
  (`LayoutBlockKind.Footnote`).
- `styles.footnote` sets the look of notes, at the bottom of the page or as endnotes.
- Editors and the playground complete `styles.caption`.
- A font with CFF outlines (`.otf`) is embedded as a subset, as TrueType fonts are, instead of whole: a PDF with one gets
  smaller by most of the size of the font. The pages look the same.
- A footnote reference in a table cell prints its number and its note prints with the others; before, the cell showed
  the label and the note was missing. A reference in a heading no longer adds its number to the heading's id, table of
  contents entry, bookmark and running header.

## 0.1.0-preview.10

Released 2026-12-23.

- Fallback fonts: `theme.fallbackFonts: [IBM Plex Sans]` sets each character the text's font lacks (`₂`, `→`) in the
  first listed family that has it, in the same bold or italic. It holds for all text, the header, footer and code
  included. With fallback fonts a standard body font no longer rejects characters outside WinAnsi.
- The playground and editors complete the values of `page.facingPages`.
- Text in SVG images: `<text>` is drawn with the template's fonts (`font-family` picks a declared family, else the
  body font), with `x`, `y`, `dx`, `dy`, `font-size`, `font-weight`, `font-style`, `text-anchor`,
  `dominant-baseline`, `fill`, `stroke` and `transform`, inherited from groups. It is real, searchable text in the
  PDF. A chart made in a browser no longer has to be converted to paths or to PNG. `<tspan>` isn't supported yet.

## 0.1.0-preview.9

Released 2026-12-23.

- `--data` is optional for `template render`, `check`, `snapshot` and `layout`: without it the template renders one
  empty record, as with `[{}]`, for a template without data such as a book.
- Line height: `theme.lineHeight` (such as `1.4`) and `lineHeight` per text style. Without it the font's own line
  spacing stays.
- `styles.paragraph.firstLineIndent` indents the first line of a paragraph that follows another paragraph, as in a
  book.
- Image captions: the title of `![alt](figure.png "Caption")` prints under the image in the new `caption` style, on
  the same page as the image.
- Boxed quotes: `styles.quote` takes `background`, `border` (`left`, `box` or `none`), `borderColor` and `padding`.
- Running headers: `{h1}` and `{h2}` in `theme.headerText` and `theme.footerText` print the chapter and section of
  the page, `{page}` and `{pages}` the page number. A header or footer text with one of these four tokens as literal
  text now prints the value.
- `:::page header=false footer=false pageNumber=false` leaves the header, the footer or the page number out on its
  page.
- Facing pages: `page.facingPages: true` mirrors the margins on the even pages, and `:::pageBreak side=right` (or
  `left`) adds a blank page when the next page is on the wrong side.

## 0.1.0-preview.8

Released 2026-12-23.

- Page sizes for books and more: `page.size` also takes `A3`, `A5`, `A6`, `B5`, `Legal` and `Executive`, and
  `page.widthCm` with `page.heightCm` set any size, such as a 6 × 9 in trim size.
- Links inside the document: every heading has an id (from its text as on GitHub, or `{#id}` at its end), and
  `[text](#id)` jumps to it. A link to an unknown id fails rendering with the line. `outline: true` (or a number of
  levels) writes PDF bookmarks for the headings.
- Footnotes: `text[^1]` with `[^1]: note`. A reference prints as a superscript number linked to its note; the notes
  print as a numbered list at `:::footnotes` (the notes referenced since the previous one) and at the end.
- A table of contents: `:::toc levels=2` lists the headings after it with their page numbers, each entry linked.
  The layout report names it `tableOfContents`.
- Fonts as they are distributed: a declared font may be OpenType with CFF outlines (`.otf`, embedded whole), WOFF or
  WOFF2 (unpacked when read; WOFF2 not in the browser playground), next to TrueType. Messages say "declare a font"
  instead of "declare a TrueType font".

## 0.1.0-preview.7

Released 2026-12-22.

- Breaking: records are counted from 1 everywhere. `template layout --index <n>` (from 0) is now `--record <n>` (from
  1), and so is the argument of the MCP `layout` tool. In `template check --format json`, `index` and the case name in
  `record` are now `record`, the number from 1, and `case` (`checkVersion` 2). The MCP `snapshot` tool's `record` counts
  from 1, and `review` no longer returns `index`: `layout` takes its `record`.
- MCP results an agent can read: `check` takes `failuresOnly` (the failed checks only, with the full summary), `cases`
  and `layout` take the name of a `case`, and `snapshot` takes `statesOnly` (no SVGs).
- The MCP tools refuse an argument they don't know instead of ignoring it, `layout` returns the `record` or `case` it
  laid out, and `snapshot` returns each page's `case`. The `review` tool's description shows a complete `review.json`,
  and an incomplete one gives one error with everything that is missing.
- Name patterns (`--name`, and `name` in the MCP tools) also take `{{ field }}`, next to `{field}`. The MCP tools
  documented a form that didn't work.
- `template snapshot` no longer needs `--name` for several records: the pages are named after the template and
  numbered (`invoice-1.page-1.svg`).
- Edge cases: Chinese and Japanese characters are a case of their own, `CJK <field>`, so `non-ASCII <field>` passes
  with a font that has Latin, Greek and Cyrillic. The `author-template` prompt says which cases can't pass and to
  report those, and is also the MCP resource `netpdf://docs/author-template`.
- Messages: a character a font can't write names the field it comes from, and one missing from a declared font also
  the template line and what to do; a name pattern that fails names the record's fields or the two records that clash; an undeclared field is
  marked where it is written and lists the declared ones. Completion offers only the filters that suit a declared
  field.
- Fixed: `template validate` with data also finds a character that a declared font has no glyph for; it called such data
  valid, and rendering then failed.
- Fixed: in a table with `zebra=true borders=rows` a shaded row covered half of the rule above it.

## 0.1.0-preview.6

Released 2026-12-22.

- The `netpdf` CLI is on nuget.org as a .NET tool, `Net.Code.Pdf.Cli`:
  `dotnet tool install --global Net.Code.Pdf.Cli --prerelease`. It is released with the library, under the same version,
  and makes `netpdf mcp` available to agents without a clone of the repository. See
  [install](INSTALL.md#the-netpdf-command).
- MCP: the new `review` tool reads a review from the playground (`review.json`) and returns each comment with the text
  of its template lines and the index of the reviewed record; the `author-template` prompt says how to work through
  it. See [Agents](MCP.md#tools).
- The repository moved and was renamed: `jhgbrt/netpdf` is now [co-creative/netdocs](https://github.com/co-creative/netdocs),
  one of the co-creative .NET libraries; GitHub redirects the old address. The package ID `Net.Code.Pdf.Templating`,
  the namespaces and the `netpdf` command don't change.
- The documentation site moved to [co-creative.github.io/netdocs](https://co-creative.github.io/netdocs/), the
  playground and the examples' PDFs with it. The package's project and repository links point there. The site's
  header leads to all co-creative projects, and its footer lists the other libraries.
- The site publishes `llms.txt` and `llms-full.txt` (an index of its pages for language models, and the Markdown of
  every page next to its HTML page), and [For agents](FOR_AGENTS.md), a page for coding agents and the people who
  review their work: the call for each task, the rules to follow and the fix for each error.
- `pages=all|following` repeats a positioned `:::paragraph` or `:::image` on later pages (a letterhead, a logo, a
  "continued" note); `theme.firstPageHeaderText` and `theme.firstPageFooterText` give page 1 its own header and
  footer, or none with `""`.
- `styles` sets the look of each Markdown element: `heading` and `h1` to `h5`, `paragraph`, `list`, `quote`, `code`,
  `table.header` and `table.body`, each with `fontName`, `fontSize`, `bold`, `italic`, `color`, `alignment`,
  `spaceBefore` and `spaceAfter` (and `background` for the table header), indented or inline
  (`h1: { fontSize: 26 }`). Brand files can hold styles; a template overrides them property by property.
  `theme.textColor` sets the colour of all text.
- `####` and `#####` render as headings of levels 4 and 5 (11 and 10 pt, bold; `H4`, `H5` in a tagged PDF).
- Breaking: the `defaults` section moved into `styles`: `defaults.paragraph.alignment` is now
  `styles.paragraph.alignment`. The old key fails parsing, naming the new one.
- `:::each from=items` repeats blocks for every item of an array: a list from data, a section per service, a table per
  order (`rowsFrom` inside it takes the item's own array). Paths resolve in the item, then the enclosing items, then
  the record.
- `<br>` is a line break wherever text goes, table cells included (`| {{ street }}<br>{{ city }} |`).
- Conditions (`:::if`, checks' `when:`) compare with a value: `status == 'paid'`, `count != 0`, `note == null`.
  Breaking: a string is now true when it isn't empty, and an object is true, instead of failing the record.
- Playground: fonts are no longer part of the app's download (about 2.7 MB less). They are served as files with
  their licences and fetched the first time a template uses one.
- MCP: `complete` on a brand file (`.yml`, `.yaml`) offers the keys a brand takes (`page`, `fonts`, `theme`,
  `styles`, `culture`, `locked`) and their values.
- Breaking: `template snapshot` reports the approved pages of records no longer in the data as `removed`, and
  `--approve` deletes them. The approved folder now belongs to one template and data file (it used to leave pages of
  other names alone). In the library's result and the MCP `snapshot` tool, such a page has `record: null`.
- `netpdf mcp` stops as soon as every request it read is answered or cancelled; a request without a valid id (which
  isn't answered) no longer holds it for 30 seconds after its input ends.
- `:::paragraph border=true padding=...` without a position draws its frame in the flow (it was ignored).
- Breaking: a `:::paragraph` whose placeholders all bind to empty text draws nothing for that record, as a Markdown
  paragraph does, instead of failing the record ("blocks[n].text is required"). A `:::paragraph` without any text in
  the template now fails parsing at its line.
- Playground: the live preview is now the record's pages as SVG, from the same layout as the PDF, updated in place
  (only the pages that changed, scroll position kept) with the declared fonts loaded once; a note says when standard
  fonts are drawn with a browser font. The PDF is rendered only for the new PDF tab and Download. Click a text to move
  the editor to its template line and data path; the cursor's block is highlighted on the pages. A "Layout and
  checks" panel lists the layout events and failed checks, each linked to its box and line. Comments pinned to a box
  on a page record the page, box, template lines and data paths, travel in the share link and go to an agent with
  "Copy for agent" (Markdown) or "Download review.json" (`reviewVersion` 1). See
  [Using the playground](PLAYGROUND.md).
- Examples: four fictional companies, each with a brand file shared by two documents, rendered on the site and
  available in the playground: Aurora Studio (a proposal with a cover, and an invoice; Source Sans 3 with DM Serif
  Display as the bold face), Helix Labs (release notes as PDF/A-2b and PDF/UA-1, validated by veraPDF in CI, and a
  quote; IBM Plex Sans and Mono), Maison Verte (a menu and personal invitations in `fr-BE`; Fraunces) and Van Dam
  Advocaten (a letter and a fee note in `nl-BE` with Times and a locked brand). All fonts are under the SIL Open Font
  License, with their licence next to them.
- Tagged PDF and PDF/UA-1: `tagged: true` (front matter), `RenderSettings.Tagged` or `--tagged` write a tagged PDF
  whose structure tree follows the template: headings `H1`-`H3`, paragraphs `P`, lists `L`/`LI`/`Lbl`/`LBody`,
  `BlockQuote`, `Code`, tables `Table`/`THead`/`TBody`/`TR`/`TH`/`TD` (one table over several pages), links `Link`
  with their annotation, and images with alternative text `Figure`. The header, footer, page numbers, repeated table
  headers, borders, dividers and images without alternative text are artifacts; `/Lang` comes from the culture and
  viewers show `documentTitle`. `accessibility: pdfua-1` (`RenderSettings.Accessibility`, `--accessibility pdfua-1`
  on `template render` and `template validate`, and the MCP `render` and `validate` tools) writes PDF/UA-1, alone or
  with PDF/A-2b/3b, and checks its rules at validation: embedded fonts only, `documentTitle` set, the first heading
  at level 1 and no skipped heading level. Under PDF/UA an image without alternative text is a `DECORATIVE_IMAGE`
  warning. `:::image` takes an `alt` attribute, and Markdown image alt text (placeholders included) becomes the
  figure's alternative text. Untagged output is byte-identical to before. A new example, `example/accessible`, is
  validated by veraPDF against PDF/UA-1 and PDF/A-2b in CI. See
  [Accessibility](TEMPLATE_FORMAT.md#accessibility).
- Brand files: the look (`page.*`, `fonts.*`, `theme.*`, `defaults.*`, `culture`) can live in a YAML brand file that
  templates name with the new front matter key `brand: <path>`, read through the template's asset provider (a
  folder, embedded resources, in-memory assets, the playground and the MCP server's root). Font paths in a brand
  resolve relative to the brand file. The brand applies first and the template's values override it key by key;
  each override is a new `BRAND_OVERRIDE` warning naming the key and both values, with an unsafe fix that removes
  it, and `locked: true` in the brand makes an override an error. A brand file with a content key (`data`, `checks`,
  `documentTitle`, ...) fails naming the brand file and its line; so do invalid brand values. CLI: `template explain
  --effective` prints the brand and every look key in effect with its source (template, brand or default), and
  `template validate` names the brand; the MCP `explain` tool returns both. The playground completes `brand:` paths
  from its assets (the editor language service also completes the keys of a brand file, for editors that open one). The typography samples and Northwind Atelier's letter and release note now
  share their look through brand files, with byte-identical output. Templates without `brand:` are unchanged. See
  [Brand files](TEMPLATE_FORMAT.md#brand-files).
- Agent tools: the new `netpdf mcp [--root <dir>] [--allow-write]` runs a Model Context Protocol server over stdio
  for agents (Claude Code, VS Code and other MCP clients). Its tools mirror the template commands with JSON in and
  out: `validate` (diagnostics with ranges and fixes), `explain`, `fix` (returns the fixed text; writes nothing),
  `schema`, `cases`, `layout` (with `pages` and `eventsOnly` to keep the report small), `check` (also on the edge
  cases), `render`, `snapshot` (compares in memory and returns the changed pages as SVG; writes nothing and never
  approves), `snippets` and `complete`. Templates come as text or a path, data as JSON or a path; where the CLI
  prints JSON, the tool returns the same JSON. The server offers the template format, its checks section and the
  layout report as resources, and a prompt `author-template` with the authoring loop. Every path, including a
  template's fonts and images, is confined to `--root`; the server writes nothing without `--allow-write`, and
  `render` never overwrites without `force`. The CLI depends on the official MCP C# SDK (`ModelContextProtocol.Core`
  2.5.0, Apache-2.0); the templating package is unchanged and has no dependency. See [Agents](MCP.md).
- Diagnostic fixes: errors and warnings name a range in the template (line and column to end line and column) and
  carry fixes as text edits. A fix is safe only when it is a did-you-mean with one candidate; equally close
  candidates and every warning fix are unsafe (`SETEXT_HEADING`: an `##` heading or a blank line before the
  underline; `INDENTED_CODE`: unindent or fence; `ORDERED_LIST_START`, `UNDEFINED_REFERENCE`: escape;
  `COLLAPSED_BLANK_LINES`: remove the extra lines). Library: `TemplateWarning` gains `Column`, `EndLine`, `EndColumn`,
  `Fixes` and `ToDiagnostic()`; `DocumentTemplateException` gains `Diagnostic` and `Diagnostics` for parse errors;
  new types `TemplateDiagnostic`, `TemplateDiagnosticSeverity`, `TemplateFix` and `TextEdit`. CLI: `template validate
  --format json` prints every error and warning with its range and fixes; the new `template fix --template <t>
  [--unsafe] [--dry-run]` applies the safe fixes in place (with `--unsafe` also the first fix of each diagnostic that
  has only unsafe ones), in rounds, printing each change, or prints a unified diff. The playground marks the exact
  range and offers the fixes as quick actions. See [Warnings](TEMPLATE_FORMAT.md#warnings) and
  [The netpdf command](CLI.md).
- Edge-case records: the engine generates the records that break documents, from the template's data shape
  (declared, or inferred), each varying one field of a sample or of the minimal record and named in a `$case` field:
  long, unbroken, empty and non-ASCII strings; empty, single and many-item arrays; missing and `null` optional
  fields; zero, negative, large and many-decimal numbers; the start and end of a year and a leap day. The list is
  deterministic. Library: `DocumentTemplate.GenerateEdgeCases(sample, EdgeCaseOptions)` returns them as a JSON
  array; `CheckReport.Error` says why a case couldn't be checked. CLI: the new `template cases --template <t>
  [--sample <json>] --output <file> [--many n] [--force]` writes them, and `--cases` on `template check` and
  `template snapshot` generates and runs them in memory (with `--data` as the sample), naming each case in the
  results (`case "unbroken customer.name", check "no layout problems": OVERFLOW ...`); a case that fails data or
  font validation is reported as a failure of that case and the run goes on. With `--cases`, `--data` is optional,
  and snapshot pages are named after the case (`invoice.many-items.page-2.svg`). `check --format json` gains
  `error` per record and `errors` in the summary (`checkVersion` stays 1). Name patterns (`--name`) accept
  `{$case}`. CI checks the examples' edge cases against the known limits recorded next to each template
  (`invoice.known-cases.txt`). See [Template cases](CLI.md#template-cases).
- Page snapshots: review what a template change does to the documents, page by page. Library:
  `DocumentTemplate.RenderSvgPagesAsync` returns each page of a record as a self-contained, byte-deterministic SVG
  from the same layout as the PDF (text at its positions with its measured width, declared fonts embedded as subsets,
  images inline; the standard fonts as generic families, so their glyph shapes are approximate). CLI: the new
  `template snapshot --template <t> --data <d> --approved <dir> [--name <pattern>]` compares every page with the
  approved `<name>.page-<n>.svg` files, prints one line per changed, added or removed page and a summary (exit code 1
  when anything differs), and writes the received pages (`*.received.svg`) and `review.html` (side by side, a
  difference overlay, the layout events per changed page; no network needed). `--approve` makes the current pages the
  approved ones. These working files and approval are the only exceptions to "no overwrite without `--force`". The
  examples have approved snapshots, and CI compares them. See [Reviewing changes](REVIEWING.md).
- Template checks: a `checks:` section in the front matter states what must be true of every rendered document,
  from a fixed vocabulary: `pages: { max: n }` or `{ exactly: n }`, `onPage: { field: total, page: last }`,
  `shown: [customer.name, "lines[].amount"]`, `noEvents: [OVERFLOW, WIDOW, ORPHAN]` (or `all`) and
  `allFieldsShown: true` (every field of the data shape is used by the template), each with an optional `name:` and
  `when:` (`field`, `not field`, `{ count: lines, max: 15 }`). Checks are evaluated on the record's layout, finding
  fields by data path rather than by text, and are validated when the template is parsed (unknown kind, unknown
  field, did-you-mean). Library: `DocumentTemplate.CheckAsync` returns a `CheckReport` without writing a PDF. CLI: the
  new `template check --template <t> --data <d> [--format text|json]` prints one line per failed check and a summary
  (exit code 1 when one fails), and `template render --check` runs the checks first and renders nothing when one
  fails. Templates without `checks:` and the PDFs are unchanged. The invoice and letterhead examples have checks,
  and CI runs them. See [Checks](TEMPLATE_FORMAT.md#checks).
- Layout report: a JSON description of the laid-out pages of a record, for agents and reviewers to read instead of
  the PDF. Per page the blocks with their kind, box, template line, data paths and text; every text run with the
  ranges that came from a placeholder and their data paths (`lines[2].description`); and the layout events
  `OVERFLOW` (a word broken because it didn't fit, a frame or image past the page edge, text taller than its frame),
  `PAGE_BREAK` with its cause, `HEADER_REPEATED`, `WIDOW` and `ORPHAN`. Library: `DocumentTemplate.LayoutAsync`
  returns the `LayoutReport` without writing a PDF, and `RenderDocument` with `RenderSettings.IncludeLayoutReport`
  returns it next to the PDF; `LayoutReport.ToJson()` writes the stable JSON form (`reportVersion: 1`). CLI:
  `template render --report <file|dir>` writes `<name>.layout.json` next to each PDF (with the `--force` rule), and
  the new `template layout --template <t> --data <d> [--index <n>]` prints the report of one record. The PDF bytes
  don't change. See [Layout report](LAYOUT_REPORT.md).
- **Breaking:** the body prints the way it is typed. A newline inside a paragraph, heading, list item, quote or
  `:::paragraph` is a line break (it was a space), and each blank line beyond the first between two blocks adds a
  line of space (they collapsed into one gap). A line made only of placeholders that bind to empty text is left out
  with its line break, so an empty optional address line leaves no gap. Templates with prose wrapped over several
  lines join it, or restore the CommonMark behaviour with `markdown: breaks: false` and `blankLines: collapse` in
  the front matter. See [Line breaks and blank lines](TEMPLATE_FORMAT.md#line-breaks-and-blank-lines).
- Template warnings: text that parses but probably doesn't mean what it looks like (a `---` line under text, a
  single list item numbered like a year, text indented into a code block, a `[note]` without a definition, extra
  blank lines with `blankLines: collapse`) is listed in `DocumentTemplate.Warnings` (`TemplateWarning`: code, line,
  message). Warnings never fail parsing or rendering. See [Warnings](TEMPLATE_FORMAT.md#warnings).
- Errors about an unknown directive, directive attribute, filter, front matter key or record field suggest the
  closest known name (`Did you mean 'rowsFrom'?`).
- **Breaking:** directive attribute names are case-sensitive: `:::table rowsfrom=lines` fails, suggesting
  `rowsFrom` (it was accepted).
- Data declaration: the front matter's `data` section declares a record's fields (`invoiceNo: string`,
  `reference: string?`, `customer:` with indented fields, `items[]:` for an array of objects, `tags[]: string`), with
  the types `string`, `number`, `integer`, `boolean`, `date`, `datetime` and `any`. With it, the template is checked
  when parsed (every placeholder, `rowsFrom`, condition, image path and link must name a declared field, filters must
  suit its type, errors suggest the closest field), and every record is checked before it is bound, with all its
  problems and their paths (`items[1].amount`) in one error. Without it, the shape is inferred from the template.
  `DocumentTemplate.DataSchema` exports either as JSON Schema 2020-12. See
  [Data declaration](TEMPLATE_FORMAT.md#data-declaration).
- Data declaration: a field declared optional (`note: string?`, `items[]?:`) that is missing or `null` binds as
  `null`: its placeholder prints nothing (`default` prints its text), a `:::if` on it is false and a table over it
  has no rows. It failed with "could not be resolved" when it was missing. Templates without a declaration keep that
  error.
- Data schema: a required `any` field, and an item of an `any[]` array, is written as `{"not": {"type": "null"}}`
  (it was `{}`, which accepted `null` where the record check rejects it); an optional `any` field stays `{}`.
- Data declaration: a placeholder that names a declared object or array (`{{ customer }}`), with or without a filter,
  fails when the template is parsed, with its line and the fields to print instead (`'customer.name'`); it could
  never render.
- A data-driven table (`:::table rowsFrom=...`) over an empty array renders its header row only (nothing with
  `header=false`); it failed with "rows must contain at least one row". See [Table](TEMPLATE_FORMAT.md#table).
- CLI: the new `template schema --template <file> [--output <file>] [--force] [--record]` writes the JSON Schema of
  the data file (or of one record). See [The netpdf command](CLI.md).
- CLI: `template validate` lists the warnings after its result, and `--warnings-as-errors` makes them fail it;
  `template render` prints them on stderr once per run; the new `template explain --template <file>` shows how the
  body was read, one line per block, with the warnings. See [The netpdf command](CLI.md).
- Playground: the template and data editors are code editors (CodeMirror 6, MIT, served from the site, no CDN).
  The template editor highlights placeholders, directives and the front matter, and completes (Ctrl+Space, and
  while typing) front matter keys and values, directive names, attributes and their values, field paths (from the
  `data:` declaration, else the sample data, else the template; in a data-driven table the item's fields first),
  filters and their arguments. A bare `:::` inside an open directive is its closing line, so typing it offers
  nothing and Enter ends the line; Ctrl+Space there still offers the directive names. Errors and warnings are marked at their line as you type, with the message on hover
  and in a list under the editors; the data editor marks invalid JSON and records that don't match the `data:`
  declaration. An Insert menu (and Ctrl+Space at the start of a line) adds a table from data, a static table, an
  `:::if` block, an image, a positioned paragraph, a spacer, a page break, a list, a code block, a link or a `data:`
  declaration, with Tab moving through the parts to fill in.

## 0.1.0-preview.5 (2026-12-15)

- **Breaking:** the template body is CommonMark 0.31.2. Paragraphs, headings and `:::paragraph` bodies take inline
  Markdown: `*italic*`, `**bold**`, `` `code` `` (in `theme.codeFontName`, default Courier) and links, which are
  clickable and drawn in the accent colour. Placeholders work inside all of them, and record values are never
  Markdown. Text that printed literally before can now have a meaning (`*`, `_`, `` ` ``, `[`, `<`, `&`, `\`, a line
  starting with `-` or `1.`, a line of `---` under a paragraph line), and `a\\b` now prints `a\b`. HTML, images in
  text, and links other than http, https and mailto fail validation. See [Markdown](TEMPLATE_FORMAT.md#markdown).
- Bullet and ordered lists (nested, tight or loose, with a start number) and block quotes, split across pages. See
  [Lists and block quotes](TEMPLATE_FORMAT.md#lists-and-block-quotes).
- Fenced and indented code blocks in the code font, on a grey background, with their spaces kept. See
  [Code blocks](TEMPLATE_FORMAT.md#code-blocks).
- Pipe tables as static tables: alignment from the delimiter row, inline Markdown and placeholders in the cells. See
  [Pipe tables](TEMPLATE_FORMAT.md#pipe-tables).
- **Breaking:** `:::divider` and the YAML table body (`columns:`, `cells:`) are gone. They fail parsing, naming
  what to write instead: a thematic break (`---`), or a pipe table in `:::table` with `widths`.
- `:::table` wraps a pipe table: `rowsFrom` repeats its one body row for each item, and `zebra`, `borders`,
  `header=false` and `widths` (cm, `*` for a share of the rest) apply to it. See
  [Table](TEMPLATE_FORMAT.md#table).
- Thematic breaks (`---`, `***`, `___`) as dividers, and an image alone in its paragraph (`![alt](path)`) as a flow
  image at its natural size. See [Thematic breaks and images](TEMPLATE_FORMAT.md#thematic-breaks-and-images).
- A [Markdown example](EXAMPLES.md#markdown): a release note with lists, a quote, code in a declared monospace
  font (JetBrains Mono) and links, validated as PDF/A-2b. It is also a playground sample.
- SVG images, drawn as vectors: paths and basic shapes, transforms, `use`, solid colours, opacity, and linear and
  radial gradients, from files or `data:image/svg+xml` URIs. Unsupported SVG content (text, style sheets, filters,
  clipping, ...) fails validation naming the element and its line. See
  [SVG images](TEMPLATE_FORMAT.md#svg-images) and the [letterhead example](EXAMPLES.md#letterhead).

## 0.1.0-preview.4 (2026-12-15)

- Runs in the browser with Blazor WebAssembly. Before, every render failed there: the PDF file identifier was hashed
  with .NET's MD5, which the browser doesn't support. The library now has its own MD5, and PDFs keep the same bytes.
  See [library usage](LIBRARY_USAGE.md#blazor-webassembly) for culture data, assets and downloads.
- The site has a [playground](https://jhgbrt.github.io/netpdf/playground/): edit a template and its data, and see
  the PDF that the library renders in your browser.

## 0.1.0-preview.3 (2026-12-14)

The first version published on nuget.org, under the MIT licence. Versions `0.1.0-preview.1` and `0.1.0-preview.2`
were only built as CI artifacts.

- `DocumentTemplate`: parse a Markdown template once (from a string, file or embedded resource) and render records
  from JSON or .NET objects to a `byte[]` or a `Stream`. See [library usage](LIBRARY_USAGE.md).
- Own layout engine and PDF writer, with no package dependencies: paragraphs, headings that stay with the next
  block, tables with repeated header rows, positioned blocks, images, dividers, page breaks, conditionals.
- Fonts: declared TrueType fonts embedded as subsets (any script the font covers, no character limit), or the PDF
  standard fonts Helvetica, Times and Courier. Fonts installed on the machine are never used.
- Images: PNG (all standard variants, transparency kept) and JPEG, from files, memory, embedded resources or `data:`
  URIs.
- Formatting filters `number`, `currency`, `percent`, `date` and `default`, with the template's `culture`.
- PDF/A-2b and PDF/A-3b, with file attachments and custom XMP; validated with veraPDF on CI.
- Byte-deterministic output: the same input gives the same bytes on every operating system.
- Strict validation: every error is a `DocumentTemplateException` naming the template, line and record.
