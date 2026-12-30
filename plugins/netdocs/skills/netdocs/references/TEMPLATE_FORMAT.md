<!-- Generated from docs/TEMPLATE_FORMAT.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# Template Format

A template is a Markdown file (`.md` or `.markdown`), used by the library and the `netpdf` CLI alike. It has three
parts:

- YAML [front matter](#front-matter) for the document, page and theme settings.
- A body in [CommonMark 0.31.2](https://spec.commonmark.org/0.31.2/) with GitHub pipe tables: headings, paragraphs,
  emphasis, code, links, lists, block quotes, code blocks, thematic breaks, images and tables (see
  [Markdown](#markdown)).
- `:::` [directives](#directives) for what Markdown can't say: positioned blocks, sized images, data-driven tables,
  conditionals, spacing and page breaks.

`{{ placeholders }}` take values from the record anywhere in the body (see [Data contract](#data-contract)).

```md
---
documentTitle: "Quote {{ number }}"
culture: en-GB
---

# Quote {{ number }}

Dear {{ customer.name }}, thank you for your request. **Prices** exclude VAT.

:::table rowsFrom=lines zebra=true widths="* 3"
| Description | Amount |
|-------------|-------:|
| {{ description }} | {{ amount | currency:EUR }} |
:::

:::if condition="discount"
A discount of {{ discount | percent }} applies.
:::
```

## Data Contract

- A template renders one record, a JSON object, at a time. The library takes the record as a .NET object or JSON
  (see [library usage](LIBRARY_USAGE.md#records)); with the CLI, the data file is a JSON array of records.
- Placeholders resolve against the current record root, case-insensitively.
- `{{ record.some.path }}` also works, and always addresses the record, also inside a table row.
- A path is letters, digits, `_`, `-` and `.`. A `{{` or `}}` that isn't part of a placeholder
  (`{{ customer name }}`, `{{ total | number:2 }`) fails parsing, naming the line and the fragment. Single braces
  (`{page}`) are plain text.
- Write `\{{` and `\}}` for literal double braces: `Use \{{ name \}} for the name` prints
  `Use {{ name }} for the name`. Both braces of a pair need the backslash (`\{{ name }}` leaves a stray `}}` and fails
  parsing). The escapes work wherever placeholders do: paragraphs, headings, `:::paragraph` bodies, table headers and
  cells, the image `path` and `documentTitle`. Values from the record are never scanned for placeholders or escapes:
  they print exactly as they are.
- For a backslash directly before a placeholder, double it: `\\` right before `{{` or `}}` writes one backslash and
  the braces keep their meaning, so `C:\out\\{{ file }}` prints `C:\out\` followed by the value, and `\\\{{` prints
  `\{{`. Elsewhere a backslash follows Markdown: before punctuation it escapes it (`5 \* 3` prints `5 * 3`,
  `a\\b` prints `a\b`), before anything else it prints as is (`C:\out`). Inside a quoted value (a directive
  attribute such as `path="..."` or a quoted front matter value) `\\` is already read as one backslash, so write
  `\\\\{{` there: `path="img\\\\{{ logo }}"` reads `img\` and the value.
- A placeholder may end in one filter that formats the value: `{{ total | currency:EUR }}` (see
  [Formatting values](#formatting-values)).

## Data Declaration

The front matter's `data` section declares the fields of a record, so the template states the shape of its data:

```md
---
data:
  invoiceNo: string
  issueDate: date
  total: number
  # optional: may be missing or null
  reference: string?
  customer:
    name: string
  # an array of objects
  items[]:
    description: string
    amount: number
  # an array of values
  tags[]: string
---
# Invoice {{ invoiceNo }}

{{ customer.name }}, {{ issueDate | date:d MMMM yyyy }}, reference {{ reference | default:"-" }}

:::table rowsFrom=items
| Description | Amount |
|---|---:|
| {{ description }} | {{ amount | currency:EUR }} |
:::

Total: {{ total | currency:EUR }}
```

One field per line, indented by two spaces per level:

- `name: type` is a value. The types are `string`, `number` (a JSON number), `integer` (a whole number), `boolean`,
  `date` (an ISO-8601 date string, `"2026-02-10"`), `datetime` (an ISO-8601 date-time string, with or without an
  offset: `"2026-02-10T14:30:00"`, `"2026-02-10T14:30:00+01:00"`) and `any` (any value, also an object or an array).
- `name: type?` is optional: the record may leave it out or set it to `null`. Every other field is required.
- `name:` followed by indented fields is an object; `name?:` an optional one.
- `name[]:` followed by indented fields is an array of objects (`name[]?:` an optional one); `name[]: type` is an
  array of values (`name[]: type?` an optional one).
- A name is letters, digits, `_` and `-`. Whole-line `#` comments are ignored. An unknown type, a malformed line or a
  field declared twice fails parsing, naming the line.

With a declaration, the template is checked against it when it is parsed:

- Every placeholder, `rowsFrom`, `:::if` condition, image path and link destination must name a declared field.
  Inside a data-driven table's row, a path is looked up in the item's fields first, then in the record's;
  `record.` always addresses the record. A numeric segment indexes an array (`items.0.amount`), and every path below
  an `any` field is accepted.
- `rowsFrom` must name an array.
- A placeholder (also in an image path, a link destination or the title) must not name an object or an array, with
  or without a filter (`default` doesn't make one printable): `{{ customer }}` fails, listing the fields to print
  instead (`'customer.name', 'customer.email'`); `{{ items }}` fails, pointing to `:::table rowsFrom=items`. A
  `:::if` condition may name an array (true when it has items); an object in a condition parses but fails for every
  record that has it (see [Conditional](#conditional)), so test one of its fields instead.
- A filter must suit the field's type: `number`, `currency` and `percent` need a `number` or `integer`, `date` needs a
  `date` or `datetime`. `default` goes with any field, and an `any` field takes every filter.
- An error names the line and suggests the closest declared field:
  `Field 'customer.nmae' is not declared in the template's data section. Did you mean 'customer.name'?`

Every record is then checked against the declaration before it is bound: required fields must be present and not
`null`, and every value must be of its declared type (a `number` must be a JSON number: the string `"12.50"` is
rejected, although a template without a declaration formats it). All problems of a record are reported together in
one error naming the record, each with the path of its value and the line that declares the field:

```text
Record 2 for 'invoice.md' doesn't match the template's data declaration:
'invoiceNo' is missing (in 'invoice.md' at line 3 for record 2)
'items[1].amount' should be a number, but is the string "ten" (in 'invoice.md' at line 13 for record 2)
```

Fields the declaration doesn't name are allowed, so a record may carry more than the template prints.

A field declared optional binds as `null` when the record leaves it out or sets it to `null` (also when an optional
object on its path is missing): a placeholder prints nothing (the `default` filter prints its text), a `:::if`
condition on it is false, and a `rowsFrom` over it gives no rows. A condition on an optional object is false when the
object is missing, but fails when it is there (an object is not a condition): test one of its fields instead
(`contact.email`). An image path or link destination that binds to empty text still fails, as it does for `null`.
Without a declaration, and for a path below an `any` field, a missing field still fails with "could not be
resolved".

Without a declaration nothing is checked against a shape; the shape is inferred from the template instead (for the
[JSON Schema export](LIBRARY_USAGE.md#data-schema)): the paths it uses become fields (dots make objects), a `rowsFrom`
makes an array whose items have the row's fields (a row path without `record.` is taken as a field of the item),
filters set the type (`number`, `currency` and `percent` a number, `date` a date; two different ones, or none, give
`any`), and a field is optional when every use of it is inside a `:::if` or has the `default` filter. A `:::if`
condition itself counts as a required use, because a condition on a missing field fails.

## Front Matter

Front matter is optional but usually used for title/page/theme/styles:

```md
---
documentTitle: "Invoice {{ invoiceNo }}"
culture: nl-BE
page:
  size: A4
  margins: [1.8, 1.8, 1.8, 1.8]
theme:
  fontName: "Arial"
  fontSize: 10
  accentColor: "#11558F"
  footerText: "Contoso Ltd"
  pageNumberText: "Pagina {page} van {pages}"
styles:
  h1: { fontSize: 22 }
  paragraph:
    alignment: justify
---
```

Supported keys:

- `brand`: the path of a brand file that holds the look (`page`, `fonts`, `theme`, `styles`, `culture`); the
  template's own values override it key by key (see [Brand files](#brand-files))
- `documentTitle`: the PDF's title; a title longer than PDF/A's string limit (32767 bytes: 32767 ASCII
  characters, otherwise 16382 UTF-16 code units) is shortened, in the document information and the XMP alike
- `culture`: an IETF tag such as `nl-BE`, `fr-BE` or `en-GB` for the formatting filters (see
  [Formatting values](#formatting-values)); without it the invariant culture applies
- `conformance`: `pdfa-2b` or `pdfa-3b` renders an archival PDF/A file, `none` (the default) a plain PDF; it needs a
  declared font as `theme.fontName` (and as `theme.codeFontName` when the template has code spans, see
  [Fonts](#fonts)) and RGB or grayscale JPEGs (a CMYK JPEG fails
  validation). The CLI's `--conformance` and the library's
  `RenderSettings.Conformance` override it. Attachments (PDF/A-3b) are added through the library, see
  [Archiving and attachments](LIBRARY_USAGE.md#archiving-and-attachments).
- `tagged`: `true` writes a tagged PDF, with a structure tree read from the template (see
  [Accessibility](#accessibility)); `false` (the default) an untagged one. The CLI's `--tagged` and the library's
  `RenderSettings.Tagged` turn it on too.
- `outline`: `true` writes PDF bookmarks (the outline in a viewer's side panel) for every heading, a number from 1
  to 5 for the headings up to that level (`outline: 2`: `#` and `##`), `false` (the default) none. The viewer opens
  with the outline shown. Each bookmark goes to its heading.
- `accessibility`: `pdfua-1` renders a PDF that follows PDF/UA-1 (ISO 14289-1): tagged, with the PDF/UA rules checked
  at validation (see [Accessibility](#accessibility)); `none` (the default) adds nothing. It combines with
  `conformance`. The CLI's `--accessibility` and the library's `RenderSettings.Accessibility` override it.
- All lengths are in centimetres and font sizes in points, here and in the directives.
- `page.size`: `A4` (the default), `A3`, `A5`, `A6`, `B5`, `Letter`, `Legal` or `Executive`
- `page.width`, `page.height`: any page size, such as a book's trim size (6 × 9 in is `15.24` by `22.86`); set
  both or neither, each from 5 to 200 cm; they win over `page.size`
- `page.margins`: `[top, right, bottom, left]`, the order of CSS, or one number for all four; default 1.8
- `page.marginTop`, `page.marginBottom`, `page.marginLeft`, `page.marginRight`
- `page.facingPages`: `true` sets the pages as a book's spreads: page 1 is a right-hand page and the even pages are
  left-hand pages. `page.marginInner` (at the binding) and `page.marginOuter` then take the place of `marginLeft` and
  `marginRight`, mirrored on the even pages; `page.margins` takes one number. The text, its images and the header and footer move with the margins; blocks
  positioned with `left` and `top` keep their place on the page. Default `false`. See also
  [`:::pageBreak side=right`](#page-break).
- `fonts.<family>.regular`, `.bold`, `.italic`, `.boldItalic` (see [Fonts](#fonts))
- `theme.fontName`, `theme.fontSize`, `theme.accentColor`, `theme.headerText`, `theme.footerText`
- Running headers: the header and footer texts (with the `firstPage` ones below) replace `{h1}` with the title of
  the page's chapter (level-1 heading) and `{h2}` with its section (level 2): the first one that starts on the page,
  else the last one before it; a new chapter clears `{h2}` until its first section. `{page}` and `{pages}` print the
  page number and count, so `headerText: "{h1} · {page}"` with `pageNumberText: ""` moves the page number to the
  header. The band keeps the lines its text needs with short titles: a longer title is shortened and ends in `…`,
  so the body starts at the same height on every page. A heading positioned with `:::paragraph left=` doesn't
  count. [`:::page`](#page) leaves the bands out on chosen
  pages.
- `theme.codeFontName`: the font family of code spans, a declared family or a standard font; default `Courier`
- `theme.fallbackFonts`: declared font families for the characters a font lacks, such as `[IBM Plex Sans]`; see
  [fallback fonts](#fallback-fonts)
- `theme.textColor`: the colour of text (`#RRGGBB`): headings, paragraphs, lists, tables, code; default black. Links
  keep `theme.accentColor`, the header and footer stay grey. A [style](#styles) can set its own `color`.
- `theme.firstPageHeaderText`, `theme.firstPageFooterText`: the header and footer text of page 1 instead of
  `theme.headerText` and `theme.footerText`; `""` leaves page 1 without it (a cover letter without the running footer).
  The body keeps room for the taller of the two on every page.
- `theme.lineHeight`: the line height of text, as a multiple of the font size from 1 to 3 (`1.4` for book text);
  default the font's own line spacing. It applies to headings, paragraphs, list items, quotes, captions, the table
  of contents and notes; a [style](#styles) can set its own `lineHeight`. Tables, code blocks and the header and
  footer keep the font's spacing.
- `page.footnotes`: `page` prints [footnotes](#footnotes) at the bottom of the page that refers to them; `marked`
  only those whose label starts with `*`; default `end`, as endnotes
- `theme.ligatures`: `true` joins `fi`, `fl` and the like in declared fonts; default `false`. See [fonts](#fonts).
- `theme.kernStandardFonts`: `true` kerns Helvetica and Times, as declared fonts always are; default `false`, because it moves
  line breaks in existing documents.
- `theme.evenSpacing`: `true` breaks the lines of justified text for even spaces; default `false`. See [Even spacing](#even-spacing).
- `theme.hyphenate`: hyphenates body text: `true` in the language of `culture`, or a language (`nl`, `fr`, `de`,
  `en-US`, `en-GB`); default `false`; see [hyphenation](#hyphenation)
- `theme.pageNumberText`: the page number line in the footer, with the tokens `{page}` and `{pages}`; default
  `"{page} / {pages}"`, for example `"Pagina {page} van {pages}"` or `"Page {page} of {pages}"`. An empty text
  (`""`) hides the page number. The text may wrap or contain line breaks; the footer band reserves all its lines.
- `styles.*`: the look of each Markdown element: headings per level, paragraphs, lists, quotes, code, tables (see
  [Styles](#styles))
- `data`: the fields of a record (see [Data declaration](#data-declaration))
- `checks`: what must be true of every rendered document (see [Checks](#checks))
- `markdown.breaks`: `true` (the default) prints every newline inside a paragraph as a line break; `false` joins the
  lines with a space, as CommonMark does (see [Line breaks and blank lines](#line-breaks-and-blank-lines))
- `markdown.blankLines`: `space` (the default) adds a line of space for every blank line beyond the first between two
  blocks; `collapse` makes any number of blank lines one gap, as CommonMark does

## Styles

The `styles` section sets the look of each Markdown element, so a template keeps writing `#`, `-` and `>` instead of
a `:::paragraph` with a size: the text stays a heading, a list or a quote (in a [tagged PDF](#accessibility) too).

```yaml
styles:
  heading:                     # every heading level
    fontName: Fraunces
    color: "#312E81"
  h1: { fontSize: 26, spaceAfter: 0.5 }
  h2: { fontSize: 15, spaceBefore: 0.4 }
  h4: { fontSize: 10.5, italic: true, bold: false }
  paragraph: { alignment: justify, lineHeight: 1.4, firstLineIndent: 0.5, spaceAfter: 0 }
  quote: { italic: true, color: "#555555" }
  caption: { fontSize: 8, italic: true }
  footnote: { fontSize: 7.5 }
  list: { spaceAfter: 0.1 }
  code: { fontSize: 8.5 }
  table:
    header: { background: "#E8E8F4", color: "#1E1B4B" }
    body: { fontSize: 9 }
```

| Element | What it styles | Properties |
|---|---|---|
| `heading` | every heading, `#` to `######` | all text properties, `pageBreakBefore`, `header`, `footer`, `pageNumber` |
| `h1` ... `h6` | headings of that level, over `heading` | all text properties, `pageBreakBefore`, `header`, `footer`, `pageNumber` |
| `paragraph` | paragraphs, `:::paragraph` included | all text properties, `firstLineIndent`, `keepTogether`, `keepWithNext` |
| `quote` | paragraphs in a block quote, over `paragraph`; the quote's box | all text properties, `background`, `border`, `borderColor`, `padding`, `boxSpaceBefore`, `boxSpaceAfter`, `keepTogether`, `keepWithNext` |
| `list` | paragraphs in a list item, over `paragraph` (and over `quote` for a list in a quote); also the markers' size and colour | all text properties, `keepTogether`, `keepWithNext` |
| `image` | images in the flow | `alignment`, `spaceBefore`, `spaceAfter` |
| `caption` | an image's [caption](#thematic-breaks-and-images), over `paragraph` except its size and its space before and after | all text properties |
| `footnote` | [footnotes](#footnotes) and their numbers, over `list` and `paragraph` | all text properties |
| `code` | code blocks (code spans keep `theme.codeFontName`) | `fontName`, `fontSize`, `color`, `spaceBefore`, `spaceAfter`, `keepTogether`, `keepWithNext` |
| `divider` | a [`---`](#thematic-breaks-and-images) | `color`, `thickness`, `width`, `alignment`, `text`, `fontName`, `fontSize`, `spaceBefore`, `spaceAfter`, `atPageTop` |
| `table.header` | the header row | `fontName`, `fontSize`, `bold`, `italic`, `color`, `background` |
| `table.body` | the body rows | `fontName`, `fontSize`, `bold`, `italic`, `color` |

The text properties:

- `fontName`: a family declared in `fonts` or a standard font (see [Fonts](#fonts)); default `theme.fontName` (for
  `code`, `theme.codeFontName`). Bold and italic use that family's faces. For PDF/A it must be a declared font.
- `fontSize`: points; default `theme.fontSize`, and 18, 14, 12, 11, 10 and 10 for `h1` to `h6`.
- `bold`, `italic`: `true` or `false`; headings and the table header are bold by default. Emphasis in the text adds
  to them.
- `color`: `#RRGGBB`; default `theme.textColor` (white in the table header).
- `alignment`: `left` (the default), `center`, `right` or `justify`. Table cells take their column's alignment
  (`:--:`, `--:`).
- `spaceBefore`, `spaceAfter`: the space before and after the block in cm. Before a heading the default is 0.5 for `h1`, 0.4
  for `h2`, 0.3 for `h3` and 0.2 for `h4` to `h6`, so a heading stands closer to its own text than to the text above it;
  before other blocks 0. After a heading or a caption (whatever `paragraph` sets) it is 0.25, and after a paragraph or
  code block 0.15. Space before is left out at the top of a page; blank lines add to it (see
  [Line breaks and blank lines](#line-breaks-and-blank-lines)). In a tight list the items keep no space between them.
- `lineHeight`: the line height as a multiple of the font size, from 1 to 3; default `theme.lineHeight`, else the
  font's own line spacing. The extra space goes half above and half below the text.
- `hyphenate`: `true`, `false` or a language, as `theme.hyphenate`, which is the default except for headings; see
  [hyphenation](#hyphenation).
- `evenSpacing`: `true` or `false`, as `theme.evenSpacing`, which is the default; see [Even spacing](#even-spacing).
- `keepTogether`, `keepWithNext`, `pageBreakBefore`: see [page breaks](#page-breaks).
- `header`, `footer`, `pageNumber`: `false` leaves that band out on every page such a heading is on, as
  [`:::page`](#page) does for one page: `h1: { pageBreakBefore: right, header: false }` for chapter openings.
- `background` (`table.header`): the header row's fill; default `theme.accentColor`.

Book paragraphs (`paragraph` only):

- `firstLineIndent`: indents the first line of a paragraph that directly follows another paragraph, in cm. The first
  paragraph after a heading, list, quote, image, table, code block, divider or directive starts at the margin, as in
  a book. Combine it with `spaceAfter: 0`.

Quotes (`quote` only): without the first four of these, a quote is indented with a rule along its left side.

- `background`: the fill behind the quote's text (`#RRGGBB`).
- `border`: `left` (the default: the rule), `box` (a frame on four sides) or `none`.
- `borderColor`: the colour of the rule or frame (`#RRGGBB`); default `theme.accentColor`.
- `padding`: the space between the box and the text, in cm, on every side; the text keeps it from the right edge too.
- `boxSpaceBefore`, `boxSpaceAfter`: the space above and below the whole quote in cm, outside its box; default 0. They also
  work for a quote with only the rule. Use these to set a quote apart from the text around it: `spaceBefore` and
  `spaceAfter` belong to each paragraph in the quote. The space before is left out at the top of a page, and stays when a
  floating image before the quote moves to a later page. A quote that opens or closes with another quote has this space once.

A quote split over pages gets its box, with its padding, on each page. A quote inside a quote gets its own box, over the outer one.

Images (`image` only): `spaceBefore` (default 0) and `spaceAfter` (default 0.2) are the space around the figure in cm. A figure
with a caption has its `spaceAfter` below the caption, over the caption's own. The style also applies to images in
[columns](#columns): give a small picture there `spaceBefore=0 spaceAfter=0` when it needs no space.

Dividers (`divider` only):

- `thickness`: the line's thickness in points; default 1. `color` defaults to `theme.accentColor`, `spaceBefore` to 0.1 and
  `spaceAfter` to 0.2 cm.
- `width`: the line's width in cm; default the text width. `alignment` places a shorter one: `center` (the default), `left` or
  `right`.
- `text`: printed instead of the line, in `fontName` and `fontSize`: `divider: { text: "* * *" }`.
- `atPageTop`: `false` leaves the divider out where a page ends just before it, for a line that closes what is above it. It
  then doesn't move to the next page with the block after it.

The line above the notes at the end of a document keeps its own look.

Precedence, property by property: the built-in look, then `heading`, then the level (`h2`); for a paragraph,
`paragraph`, then `quote` or `list` for each container it is in, the innermost last. The attributes of a
`:::paragraph` (`fontSize`, `bold`, `italic`, `alignment`) win over every style. A [brand file](#brand-files) can hold
`styles` too; the template's values override the brand's property by property.

An entry is either indented keys or one line in braces: `h1: { fontSize: 26, color: "#312E81" }`. An unknown element
or property, or a value of the wrong kind, fails parsing with its line.

## Brand files

A company's invoice, letter and statement share a look: fonts, page size and margins, font size, accent colour,
header and footer, page numbers. Declare it once in a brand file and name it in each template with `brand:`:

```yaml
# brand/acme.yml
fonts:
  Lato:
    regular: fonts/Lato-Regular.ttf
    bold: fonts/Lato-Bold.ttf
page:
  size: A4
  margins: [2, 2, 2, 2]
theme:
  fontName: Lato
  fontSize: 10
  accentColor: "#C8102E"
  footerText: "Acme Ltd"
```

```md
---
documentTitle: "Quote {{ number }}"
brand: brand/acme.yml
---
# Quote {{ number }}
```

- A brand file is YAML in the front matter syntax, without the `---` lines around it (a leading `---` and a closing
  `---` or `...` are allowed). It takes only the look keys: `page.*`, `fonts.*`, `theme.*`, `styles.*`, `culture`,
  and `locked`. Any other key (`data`, `checks`, `documentTitle`, `conformance`, `tagged`, `accessibility`,
  `markdown`, or another `brand`) fails
  parsing, naming the brand file, its line and the accepted keys: content keys describe the document and stay in the
  template. A brand file can't name another brand.
- The brand path is an asset path, relative to the template like an image, and is read through the template's asset
  provider: a folder (the CLI, `DocumentTemplate.Load`), embedded resources, in-memory assets or the playground's
  assets. A missing or unreadable brand file fails parsing, naming the path.
- Font paths in a brand file are relative to the brand file's folder: `fonts/Lato-Regular.ttf` in `brand/acme.yml`
  is `brand/fonts/Lato-Regular.ttf`. They are read through the same asset provider, so they stay inside its root.
- The brand's values apply first; every value the template sets overrides the brand's, key by key: a template
  with `theme.fontSize: 11` keeps the brand's accent colour and fonts. `page.margins` sets the four margins, so it
  overrides each margin the brand sets. Font styles merge per family: a template can add `italic` to the brand's Lato.
  Styles merge per element and property: `styles.h1.fontSize` in the template keeps the brand's `styles.h1.color`.
- Every override is a `BRAND_OVERRIDE` warning naming the key, the template's value and the brand's (see
  [Warnings](#warnings)), also when the values are equal: the look stays declared in one place. With `locked: true` in
  the brand file an override fails parsing instead, naming the key and the brand file.
- An error in a brand value (an unknown font, a colour that isn't `#RRGGBB`) names the brand file and its line, and
  the template's `brand:` line. Editors mark errors in a brand file on the template's `brand:` line; they offer no
  fixes there, since a fix would edit the template rather than the brand file.
- `template explain --effective` prints every look key in effect with its value and where it comes from: the template,
  the brand or the default (see [The netpdf command](CLI.md)).

The [examples](https://co-creative.github.io/netdocs/EXAMPLES.md) of four fictional companies each share a brand file between two documents: Aurora
Studio (a family of two typefaces), Helix Labs (IBM Plex Sans and Mono, PDF/A and PDF/UA), Maison Verte (Fraunces,
centred paragraphs, `fr-BE`) and Van Dam Advocaten (Times and `locked: true`). The typography samples share
`example/typography/brand.yml`; the letter and the release note share Northwind
Atelier's `example/brands/northwind.yml`.

## Markdown

The body after the front matter is parsed as [CommonMark 0.31.2](https://spec.commonmark.org/0.31.2/), with
directives for what Markdown can't say. Placeholders are read first, so they work anywhere (in emphasis, link text
and destinations, code spans), and a value from the record is never Markdown: `**{{ name }}**` is bold, but a `*` in
the name prints as `*`.

Two things differ from other Markdown renderers by default, so that the text prints the way it is typed: a newline
inside a paragraph is a line break, and extra blank lines add space (see
[Line breaks and blank lines](#line-breaks-and-blank-lines)). Parsing is CommonMark either way.

### How Markdown renders

| Markdown | Rendering |
|---|---|
| `#` to `######` and setext headings | Bold, at 18, 14, 12, 11, 10 and 10 pt (see [Styles](#styles)); kept with the block after them |
| `*em*`, `**strong**` | The italic, bold or bold-italic face of the paragraph's font family (a declared family without that face uses its regular face) |
| `` `code` `` | `theme.codeFontName` (default Courier), at the paragraph's size |
| Link | Accent colour, clickable: one link annotation per line the link covers. Only `http:`, `https:`, `mailto:` and `#id` (a [heading](#heading-ids-and-links-inside-the-document)) |
| Newline inside a paragraph | A line break (with `markdown.breaks: false`, a space); in justified text the line before it isn't stretched |
| Hard line break (`\` at the end of a line) | A line break, also with `markdown.breaks: false` |
| `<br>` (also `<br/>`) | A line break, wherever text goes: the way to break the text of a table cell, whose row is one line |
| Blank lines between blocks | One: the block's usual gap. Each one more: a line of space at the body font size (with `markdown.blankLines: collapse`, nothing) |
| Bullet list | `•` at the first level, `–` at the second, then alternating; the text indented by the marker's width plus 0.25 cm, continuation lines hanging under it |
| Ordered list | The source's start number and delimiter (`1.` or `1)`), numbers right-aligned in one column |
| Tight and loose lists | Tight: no space between items. Loose: the paragraph gap |
| Block quote | Indented 0.6 cm, with a 1.5 pt rule in the accent colour along its left side on every page it covers |
| Code block | Code font at the body size, spaces and lines kept, a light grey background, no justification |
| Thematic break | A 1 pt divider in the accent colour across the text width (or the list item's or quote's width) |
| Image alone in a paragraph | A flow image at its natural size, left-aligned |
| Pipe table | A table with a bold header row on the accent colour, columns aligned by the delimiter row |

The bullet `•` and the en dash `–` are WinAnsi characters, so the standard fonts can show them; a declared font
without them fails validation, as any missing glyph does.

### Headings and paragraphs

```md
# Quote {{ number }}

## Section heading

Thank you for your request.
Each line of a paragraph starts a new line.
```

`#` to `######` make headings of levels 1 to 6. Paragraphs are separated by blank
lines. A line of `===` or `---` directly under text also makes it a heading (a setext heading, level 1 or 2), which
is easy to do by accident when a divider is meant, so it gives a [warning](#warnings): write `##`, or put a blank line
before `---` for a divider.

### Heading ids and links inside the document

Every heading has an id, so a link can point at it: `[text](#id)` jumps to the heading in the PDF.

```md
See [chapter 2](#geld-en-krediet) and [the sources](#sources).

## Geld en krediet

## Where the numbers come from {#sources}
```

- The id is derived from the heading's text as on GitHub: lower case, punctuation removed, spaces as `-`
  (`Geld en krediet` is `geld-en-krediet`, `Één keer` is `één-keer`). A second heading with the same text gets
  `-1`, a third `-2`, and so on. A heading without letters or digits gets `section`.
- `{#id}` at the end of a heading sets the id (letters, digits, `-`, `_`, `.` and `:`) and is not printed. Two
  headings with the same written id fail rendering, naming the line.
- The id comes from the heading as rendered, after its placeholders are bound. A link to an id that no heading has
  fails rendering, naming the line and suggesting the closest id.
- `outline: true` in the front matter adds bookmarks for the headings (see [Front matter](#front-matter)).

### Line breaks and blank lines

By default the body prints the way it is typed:

```md
{{ customer.name }}
{{ customer.street }}
{{ customer.street2 }}
{{ customer.city }}



Dear {{ customer.contact }},
```

- Every line of the address prints on a line of its own.
- A line made only of placeholders that bind to empty text is left out, with its line break: a customer without a
  `street2` gets no empty line between the street and the city. A line with any other text stays
  (`Ref: {{ reference }}` prints `Ref:`).
- The four blank lines put the paragraph gap plus three lines of space (at `theme.fontSize`) before "Dear". Only
  empty lines count, and only the longest run of them: a link reference definition between two blank lines adds
  nothing. The space is left out at the top of a page, and a positioned `:::paragraph` or `:::image` ignores it.

For prose wrapped over several source lines, or for the plain CommonMark behaviour, set:

```md
---
markdown:
  breaks: false
  blankLines: collapse
---
```

With `breaks: false`, end a line with `\` to break it.

### Inline formatting

| Markdown | Renders as |
|---|---|
| `*text*` or `_text_` | italic |
| `**text**` or `__text__` | bold (`***both***` is bold italic) |
| `` `code` `` | `theme.codeFontName` (default Courier), at the paragraph's size |
| `[text](https://example.com)`, `<https://example.com>`, `<info@example.com>` | a clickable link in the accent colour |
| a line ending in `\` or two spaces | a hard line break (also with `markdown.breaks: false`) |
| `\*`, `&amp;`, `&#169;` | the literal character (backslash escapes, entity and numeric references) |

Emphasis inside a heading adds to its bold face. Links may take their destination from the data
(`[Pay online]({{ paymentUrl }})`); `:::paragraph` bodies are inline Markdown too.

### Lists and block quotes

```md
- Bullet item with **bold** text
- Second item
  - Nested item
- Third item

3. Ordered lists keep their start number
4. and their delimiter (`1.` or `1)`)

> A block quote: indented, with a rule
> in the accent colour along its left side.
```

Bullets are `•` at the first level and `–` at the second, then alternate. Ordered lists keep the source's start
number and delimiter, with the numbers right-aligned in one column. A list item's continuation lines hang under its
text, and nested lists and quotes indent further. A tight list (no blank lines between its items) has no space
between items; a loose list puts the paragraph gap between them, and each blank line beyond the first adds a line
of space. Lists and quotes split across pages between lines,
the marker stays with its item's first line, and each page's part of a quote has its own rule. Directives can't be
used inside lists or quotes. Lists, quotes and `:::if` blocks nest at most 64 levels deep, and the indentation must
leave at least 1 cm of the page's width for the text.

### Code blocks

````md
```
Reference: {{ reference }}
    indented   spaces are kept
```
````

Fenced (```` ``` ```` or `~~~`) and indented (four spaces; an `INDENTED_CODE` [warning](#warnings), because the
indentation is easy to add by accident) code blocks are set in `theme.codeFontName` (default
Courier) at the body size, on a light grey background, with every space and line kept and no justification. Tabs
stop every four characters. A line too long for the width breaks at the character that no longer fits. Placeholders
work inside, and their values print literally. A fence's info string (` ```js `) is ignored: there's no syntax
highlighting. For PDF/A, set `theme.codeFontName` to a declared font, as for code spans.

### Footnotes

```md
Money is a promise to pay[^promise]. Banks create most of it[^banks].

[^promise]: See the central bank's own explanation.
[^banks]: [Money creation in the modern economy](https://example.com/money-creation),
  a paper from 2014.
```

- `[^label]` refers to the note `[^label]: text`. The label is any text without spaces or `]` and is not printed;
  case doesn't matter. A reference prints as a superscript number that links to its note. Notes are numbered in the
  order of their first reference, and a note referenced again keeps its number. References in a row print with
  a comma between them (`1,2`).
- A definition starts at the left margin; the lines after it that are indented belong to it. A note is one
  paragraph of inline Markdown (emphasis, code, links, placeholders); it can't refer to another note. Definitions
  can stand anywhere in the body and print nothing where they stand.
- A reference can stand in a paragraph, heading, list, quote, caption or table cell.
- The notes print as a numbered list, after a divider, in the `list` style: at each [`:::footnotes`](#footnotes-here)
  the notes referenced since the previous one, and at the end of the document the rest. A book can end each chapter
  with `:::footnotes`.
- A note without a reference is left out. `[^label]` without a definition prints as written.
- `styles.footnote` sets the look of the notes and their numbers, such as a smaller size (see [Styles](#styles)).

With `page.footnotes: page` the notes print at the bottom of the page instead:

```md
---
page:
  footnotes: page
styles:
  footnote: { fontSize: 7.5 }
---
Money is a promise to pay[^promise].

[^promise]: See the central bank's own explanation.
```

- Each note prints on every page that refers to it, always with the same number, under a short rule above the footer. It
  is 0.85 times the paragraph size unless `styles.footnote` sets a size.
- A line, or a table row, whose note doesn't fit below it moves to the next page with the note. This can leave some space
  at the bottom of the page. A note too long for the page it moves to continues at the bottom of the next one.
- `:::footnotes` has nothing to print then, so it fails.

With `page.footnotes: marked` a document has both: a note whose label starts with `*` prints at the bottom of the page, and all
others print as numbered endnotes. That suits a book with a list of sources at the end and a few remarks on the page itself:

```md
---
page:
  footnotes: marked
---
Money is a promise to pay![^*magic] Banks create most of it[^banks].

[^*magic]: Almost magic, but not perfect.
[^banks]: [Money creation in the modern economy](https://example.com/money-creation)
```

- The notes on the page are marked `*`, `**`, `***` instead of numbered, so the numbers of the endnotes don't shift. The marks start
  again on every page: `**` is the second note of its page.
- A note on the page can refer to a numbered one (`[^*magic]: Almost magic.[^banks]`), which gets its number where the text
  refers to the note on the page. No other note can refer to a note.
- For the rest they behave as with `page.footnotes: page`. `styles.footnote` sets the look of both kinds.
- `:::footnotes` prints the numbered notes.

### Thematic breaks and images

```md
Above the line.

---

![Company logo](../assets/logo.png)
```

A line of three or more `-`, `*` or `_` (with a blank line before it, or `---` would underline a heading) is a
divider across the text width, in the accent colour; inside a list or a quote it spans that block's width.
`styles.divider` gives it another [look](#styles), such as a short line or `* * *`. An image
alone in its paragraph is a flow image at its natural size, left-aligned and narrowed to the text width when it's
wider. Its path follows the `:::image` rules (relative to the template, from the data, a `data:` URI); the alt text
isn't shown, but a tagged PDF keeps it as the image's alternative text (placeholders included:
`![Signature of {{ name }}](sign.png)`). An empty alt (`![](rule.png)`) marks a decorative image. Use `:::image` for a
sized, aligned or positioned image.

The image's title is its caption: `![Growth since 1990](growth.png "Figure 1. Growth since 1990")` prints "Figure 1.
Growth since 1990" under the image in the `caption` [style](#styles) (by default 0.85 times the paragraph size), and
the image moves to the next page with its caption when they don't fit together. The caption
is inline Markdown: emphasis, code, links, placeholders and [footnote references](#footnotes); escape a `*` or `_` to
print it. In a tagged PDF it is a paragraph after the figure.

An image alone in a link is a link itself: `[![The shop](shop.png)](https://shop.example)`. It takes the destinations of a
link in the text: `https:`, `http:`, `mailto:`, a heading (`#id`), or a placeholder.

### Pipe tables

```md
| Item | Amount |
|------|-------:|
| **Coffee** | {{ coffee | currency:EUR }} |
| Tea \| herbal | {{ tea | currency:EUR }} |
```

A pipe table (a header row, a delimiter row, then one or more rows) is a static table across the text width, with
its columns sharing the width equally. The delimiter row sets each column's alignment: `:---` or `---` left, `:---:`
centred, `---:` right. Cells take inline Markdown and placeholders; a filter's `|` inside `{{ }}` doesn't split a
cell, and `\|` prints a pipe. The header row is bold on the accent colour, repeats on every page the table continues
on, and its cells can't be empty. A row that fits on a page isn't split across pages, unless the table has
[`splitRows`](#table). A table inside a list item or a quote takes that
block's width. For rows from the data, zebra rows, borders, column widths or no header row, wrap it in the
[`:::table` directive](#table).

### Not supported

These fail validation with a message naming the line:

- HTML, as blocks (`<div>`) or inline (`<b>bold</b>`). There are two exceptions: `<br>`, a line break, and a comment,
  `<!-- not printed -->`, which may span lines. A comment between blocks has its own lines; text after `-->` fails.
- Links other than `http:`, `https:`, `mailto:` and `#id` (relative paths, `javascript:`). A destination from the
  data is checked per record, and a record with another scheme fails naming the record and the line.
- Images inside text (`Signed ![](sig.png) by us`): put the image in a paragraph of its own.

Some characters have a Markdown meaning: `*`, `_`, `` ` ``, `[`, `<`, `&` and `\`, lines starting with `-`, `+`, `*`,
`1.` or `>`, lines indented four spaces, and a line of `---` or `===` under a paragraph line (which makes it a
heading). Escape such a character with a backslash (`\*`) to print it. Values from the record are never Markdown, so
they need no escaping.

## Directives

A directive starts with a `:::name` line, may have `key=value` attributes on that line (quote a value with spaces:
`widths="2 * 3"`), and ends with a `:::` line:

| Directive | For |
|---|---|
| [`:::paragraph`](#paragraph) | A paragraph with its own font, size, colour or alignment, or at a fixed position on the page |
| [`:::group`](#group) | Blocks that stay together on one page |
| [`:::columns`](#columns) | Blocks next to each other, such as an image beside text |
| [`:::heading`](#heading) | One heading with its own look or page |
| [`:::divider`](#divider) | One divider with its own look |
| [`:::image`](#image) | An image with a size, an alignment, a caption or a fixed position |
| [`:::table`](#table) | A pipe table with rows from the data, zebra rows, borders, column widths or no header row |
| [`:::if`](#conditional) | Blocks shown only when a condition is true |
| [`:::each`](#repeated-blocks) | Blocks repeated for every item of an array: lists, paragraphs, headings, tables |
| [`:::spacer`](#spacer) | Vertical space |
| [`:::pageBreak`](#page-break) | A new page, or the next right-hand page (`side=right`) |
| [`:::page`](#page) | The page without its header, footer or page number |
| [`:::toc`](#table-of-contents) | A table of contents: the headings after it with their page numbers |
| [`:::footnotes`](#footnotes-here) | The [footnotes](#footnotes) referenced so far |

Directives are allowed at the top level of the body and inside `:::if`, `:::each`, `:::group` and `:::column`; a `:::` line inside a list item or a block
quote fails parsing. A directive line interrupts a paragraph. A divider is a thematic break (`---`), or
[`:::divider`](#divider) when it needs its own look.

### Paragraph

```md
:::paragraph left=2.0 top=3.0 width=8.0 fontSize=9 italic=true
Text with {{ placeholders }}.
:::
```

The body is inline Markdown (emphasis, code, links), joined into one paragraph. A body without text fails parsing; a
body whose placeholders all bind to empty text draws nothing for that record, like a Markdown paragraph (use the
template's [checks](#checks) to require the value).

Supported attributes:
- `left`, `top`, `width`, `height`
- `border`, `padding`: a frame around the text. With `left` and `top` it is the positioned frame; without
  them the paragraph stays in the flow, at the full width, with the padding on every side and the border around it
  (a paragraph split across pages is framed on each page).
- The text properties of the [styles](#styles), for this paragraph only: `fontName`, `fontSize`, `bold`, `italic`, `color`,
  `alignment`, `lineHeight`, `hyphenate`, `firstLineIndent`, `spaceBefore` and `spaceAfter` (the last three not with a fixed position)
- `keepTogether`, `keepWithNext`: see [page breaks](#page-breaks); not with a fixed position
- `pages` (with `left` and `top`): see [Repeated on later pages](#repeated-on-later-pages)

### Image

```md
:::image path="../assets/logo.png" left=10.5 top=1.0 width=2.8 keepAspectRatio=true
:::
```

The body is the image's caption, in inline Markdown and the `caption` [style](#styles), as the title of a Markdown image is:

```md
:::image path="../assets/logo.png" width=8 alignment=center alt="Growth since 1990"
*Figure 1.* Growth since 1990. Source: {{ source }}
:::
```

An image at a fixed position takes no caption.

Supported attributes:
- `path`, required: a PNG, JPEG or SVG file, relative to the template (see [asset
  paths](#asset-paths)). Other formats (BMP, GIF, WebP, ...) fail validation. SVG images are drawn as vectors (see
  [SVG images](#svg-images)). All standard PNG variants are
  accepted, including 1-bit grayscale (QR codes, scanned signatures), palette and interlaced images; transparency
  (alpha channel or `tRNS`) is kept. JPEGs need 8 bits per sample, 1 (gray), 3 (RGB) or 4 (CMYK) components and
  baseline or progressive (Huffman) coding, as cameras and image editors write them; lossless, arithmetic-coded and
  hierarchical JPEGs fail validation. The same image used several times is embedded once. An image may have at most 50 megapixels (width x height); a larger one, or a file whose header claims a larger size,
  fails validation.
- The path may come from the data (`path="{{ qrImage }}"`) and may be a `data:` URI with a base64 PNG or JPEG
  (`data:image/png;base64,iVBORw0...`), or an SVG as base64 or percent-encoded text
  (`data:image/svg+xml,%3Csvg ...`), so a record can carry its own image, such as a QR code. Base64 makes the
  data about a third larger than the image; for large or shared images, use a file or the library's asset providers.
- A file path that comes from the data must stay inside the asset root: with the CLI the template's directory or
  `--assets <dir>`, with the library the `DirectoryAssetProvider` root. `..`, absolute paths, drive letters, UNC paths
  and symbolic links leading outside fail validation naming the record and the path.
- `alt`: the image's alternative text in a tagged PDF (`alt="Company logo"`, placeholders allowed); without it the
  image is decorative (see [Accessibility](#accessibility)).
- `link`: where a click on the image goes, such as `link="https://shop.example"`, `link="#prices"` or `link="{{ url }}"`, with the
  rules of a link in the text. All of the image is clickable, wherever it is placed; the caption isn't, and can have links of its own.
  For a QR code that readers scan on paper and click on a screen, use the same address. Links inside an SVG file aren't kept.
- `left`, `top`, `width`, `height`
- `keepAspectRatio` (default `true`), `alignment`
- `spaceBefore`, `spaceAfter`: the space around it, as in the `image` [style](#styles); not with a fixed position
- `keepWithNext`: see [page breaks](#page-breaks); not with a fixed position
- `float=true`: an image that doesn't fit on the page goes to the top of the next one with its caption, and the text after
  it fills this page (a `:::spacer` right after it goes too); otherwise the page ends with a gap. Figures keep their order and come before a page break in the
  template (`pageBreakBefore`, `:::pageBreak`). Give every figure `float=true` or none, so none passes another, and refer
  to them by number. Not with `keepWithNext` or a fixed position; in a `:::group` kept together or a `:::column` the image stays put, with a warning.
- `float=section`: the same, but the figure stays in its section. The next heading of the section's level, or a higher one, waits
  until the figure is placed; a subheading doesn't.
- `pages` (with `left` and `top`): see [Repeated on later pages](#repeated-on-later-pages)

Sizing: with only a width or a height the other follows the image's aspect ratio; with both and
`keepAspectRatio=true` the image is scaled to fit inside that box; with `keepAspectRatio=false` it is stretched to
it. Without a size, a PNG or JPEG is one point per pixel (72 dpi) and an SVG has its own size (below), scaled down
to the content width if needed.

#### Repeated on later pages

A `:::paragraph` or `:::image` at a fixed position (`left` and `top`) is drawn on the page the flow has reached.
`pages` places it on later pages too, at the same position: a letterhead, a logo, a "continued" note.

```md
:::image path="../assets/logo.png" left=16.5 top=1.0 width=2.8 pages=all alt="Northwind"
:::

:::paragraph left=2 top=1.2 width=10 fontSize=8 pages=following
Northwind, invoice {{ invoiceNo }} (continued)
:::
```

- `this` (the default): only the page it is placed on.
- `all`: that page and every later page.
- `following`: every later page, not the one it is placed on.

`pages` without `left` and `top` fails parsing. The copies on later pages are page furniture (artifacts) in a tagged
PDF; the block itself, on its own page, is read as usual. A link in the block works on every page, and belongs to the
one `Link` element of the block. For a different header or footer on the first page, see
`theme.firstPageHeaderText` and `theme.firstPageFooterText` in [Front Matter](#front-matter).

#### SVG images

An SVG file is converted to PDF vector graphics: it stays sharp at any zoom level and in print. netpdf draws a
static subset of SVG, the part that logos, icons and simple charts exported from an editor use:

- Shapes: `path` (all commands, arcs included), `rect` (with rounded corners), `circle`, `ellipse`, `line`,
  `polyline`, `polygon`; `g`, `defs` and `use` (references inside the same file).
- Painting: `fill` and `stroke` with any CSS colour (`#rgb`, `#rrggbb`, `rgb()`, `hsl()`, the named colours,
  `currentColor`), `fill-rule`, `stroke-width`, line caps and joins, the miter limit, dashes, `opacity`,
  `fill-opacity` and `stroke-opacity`. Properties can be attributes or in a `style="..."` attribute.
- Gradients: `linearGradient` and `radialGradient` (with a focal point), in either `gradientUnits`, with a
  `gradientTransform` and inheritance through `href`.
- `transform` (`matrix`, `translate`, `scale`, `rotate`, `skewX`, `skewY`), `viewBox` and `preserveAspectRatio`.

The size of an SVG is its `width` and `height` (in `px`, `pt`, `pc`, `mm`, `cm` or `in`; a plain number is CSS
pixels, 96 per inch), or its `viewBox` when they are missing or percentages. An SVG with neither fails validation.

Text (`<text>`, as charts made in a browser, with D3 or by a script have) is drawn with the template's fonts:

```xml
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 200" font-family="Inter, sans-serif">
  <text x="200" y="24" font-size="18" font-weight="600" text-anchor="middle">Emissions per year</text>
  <text x="380" y="190" font-size="12" text-anchor="end" fill="#6f6178">in tonnes CO₂</text>
</svg>
```

- `font-family` uses the first family of the list that the template declares; any other name (`sans-serif`,
  `Arial`) uses the body font (`theme.fontName`). `font-weight` 600 and up, or `bold`, uses the family's bold face,
  `font-style: italic` its italic face. [Fallback fonts](#fallback-fonts) apply.
- `x`, `y`, `dx`, `dy` (in user units, or `em` of the font size), `font-size`, `text-anchor` (`start`, `middle`,
  `end`), `dominant-baseline` (`auto`, `alphabetic`, `middle`, `central`, `hanging`), `fill`, `stroke`, the
  opacities and `transform` work as in a browser, also when set on a `<g>` or the `<svg>`. Whitespace is collapsed
  as SVG does.
- The text is real text in the PDF, in the document's embedded fonts: it can be selected and searched.
- `<tspan>` gives part of the text its own font, size or colours, and moves it with `x`, `y`, `dx` and `dy`: a `<tspan>` with
  the text's `x` and a `dy` of `1.2em` is a new line, and `text-anchor` places each such line by itself.
- `<textPath>` isn't supported, nor a list of positions in `x` or `y`, `baseline-shift`, `opacity` on a `<tspan>`, a
  gradient on text, `letter-spacing`, `word-spacing`, `text-decoration`, `textLength` or vertical text. They fail
  validation with the line.

Anything else fails validation naming the element or property and its line in the SVG, so a logo never renders
with silently missing parts: `<style>` style sheets, embedded raster images, nested `<svg>`, clipping paths, masks,
filters, markers, patterns, CSS units relative to a font (`em`, `ex`) outside text, gradients with
`spreadMethod="reflect"` or `"repeat"`, and gradients whose stops have different opacities. Titles, descriptions, metadata, editor data in other XML namespaces (Inkscape, Illustrator) and unused
definitions are ignored.

For safety, an SVG may have at most 5 MB, 20,000 elements (counting the copies `use` makes), a million path
commands and 64 levels of nesting. The DOCTYPE line that editors write is skipped without being read; entity
references and references to other files fail. SVG images are allowed in PDF/A files.

### Spacer

```md
:::spacer height=0.4
:::
```

Left out at the top of a page the text runs on to (see [page breaks](#page-breaks)).

### Group

```md
:::group
> The quote and the line that says who said it stay together.

*Anna Peeters, 2024*
:::
```

The blocks inside, of any kind, stay on one page when they fit on one. Directives work inside a group.

- `keepTogether=false`: the quotes, list items, code blocks and paragraphs inside may split over pages although their
  [style](#styles) says `keepTogether: true`
- `keepWithNext=true`: the last block stays with the start of the block after the group; `false` turns the colon rule off
  for it (see [page breaks](#page-breaks))

### Columns

```md
:::columns alignment=middle
:::column width=5
![A shop with empty shelves](images/shop.svg)
:::
:::column
**Why it is wrong.** Below the market price, shops sell out: producers make less, and more people want to buy.
:::
:::

This paragraph is below the columns, across the page.
```

Each `:::column` holds blocks of any kind, and the columns stand next to each other, from left to right.

- `gap` (`:::columns`): the space between two columns in cm; default 0.5
- `alignment` (`:::columns`): where a column goes that is shorter than the highest: `top` (the default), `middle` or `bottom`
- `width` (`:::column`): the column's width in cm. Columns without one share what is left equally

The columns stay together on one page. When they don't fit on a page next to each other, they follow each other instead, each
in its own width, and the [layout report](LAYOUT_REPORT.md) has an overflow event. The columns can come from the data:
an `:::if` or `:::each` directly inside `:::columns` holds `:::column` blocks. A page break, `:::page`, `:::toc`,
`:::footnotes` and other columns can't be inside a column, an image in one doesn't float, and a heading in one starts no page.
Text doesn't flow from one column to the next.

### Heading

```md
:::heading level=1 pageBreakBefore=false spaceBefore=1
Afterword {#afterword}
:::
```

One heading that differs from the others of its level. The body is its text, with an [id](#heading-ids-and-links-inside-the-document)
if you like; it counts in the table of contents, the running header and the bookmarks as `#` headings do.

- `level`: 1 to 6
- every property of a [heading style](#styles), over that style: `fontSize`, `color`, `spaceBefore`, `pageBreakBefore`,
  `header`, ...

### Divider

```md
:::divider width=3 color="#B3264A" spaceAfter=0.5
:::
```

One divider that differs from the others: it takes every property of the `divider` [style](#styles), over that style. A `---` has
the style's own look.

### Page Break

```md
:::pageBreak
:::

:::pageBreak side=right
:::
```

Starts a new page. `side=right` starts the next content on a right-hand (odd) page and `side=left` on a left-hand
(even) one: when the next page is on the other side, the page in between stays blank, without header, footer, page
number or repeated blocks (`pages=all`). Use it for chapters, with or without
[`page.facingPages`](#front-matter); the blank page still counts.

### Page

```md
:::page footer=false
:::

# Paper, Ink and Type
```

Sets the page it is on, the page the layout has reached at the directive: `header=false` leaves out the header text,
`footer=false` the footer text and the page number, `pageNumber=false` the page number only. Use it for a title
page, a part title or a chapter opening. The page keeps its number (the next page is still 2), and the body keeps
its size. After a `:::pageBreak` it sets the new page. For a heading that starts its page with
[`pageBreakBefore`](#page-breaks), put the directive after the heading; before it, it sets the previous page.

### Table of contents

```md
# Contents

:::toc levels=2
:::
```

Lists the headings that come after it, up to `levels` (1 to 6, default 3), each on its own line in the paragraph
style: the title indented 0.5 cm per level below the shallowest, the page number right-aligned, and the whole entry
linked to its heading. A long title wraps before the page numbers' column. Headings before the directive (its own
title, a title page) are not listed. Headings from `:::if` and `:::each` are listed as rendered.

### Footnotes here

```md
:::footnotes
:::
```

Prints the [footnotes](#footnotes) referenced since the previous `:::footnotes` (or since the start). The notes
not printed by one print at the end of the document. With `page.footnotes: page` the notes are at the bottom of the
pages, and the directive fails; with `marked` it prints the numbered ones.

### Conditional

```md
:::if condition="has_rrn"
Paragraph shown when `has_rrn` is true.
:::

:::if condition="not has_rrn"
Paragraph shown when `has_rrn` is false.
:::
```

Supported condition forms:
- `field.path`: the field's truth (below)
- `not field.path` or `!field.path`: its opposite
- `field.path == value` and `field.path != value`: compare with a value, which is text in quotes (`'paid'` or
  `"paid"`; inside `condition="..."` write single quotes), a number (`3`, `0.5`), `true`, `false` or `null`. Text
  compares exactly (case matters); a number equals the same number (`3` and `3.0`); `null` equals `null` and a missing
  optional field. Values of another kind are never equal: the text `"3"` isn't the number `3`.

```md
:::if condition="status == 'paid'"
Thank you for your payment.
:::
```

Conditions are strict:
- A field that is missing from the record is an error naming the template, the line, the record and the field.
  Add the field (`"discount": null` or `false`) to the data when it is optional, or declare it optional in a
  [data section](#data-declaration) (`discount: number?`): a missing optional field is false.
- `true` and `false` (also the strings `"true"` and `"false"`, case-insensitive) are themselves.
- Other text is true unless it is empty (`""`), so `:::if condition="note"` shows a block only when there is a note.
- A number is true unless it is `0`.
- `null` is false.
- An array is true when it has at least one element, so `:::if condition="items"` shows a block only when there are
  items and `not items` only when the list is empty.
- An object is true.

`:::if` and `:::each` blocks can be nested up to 64 levels deep; deeper nesting fails parsing, naming the line.

### Repeated blocks

`:::each from=path` repeats what it holds for every item of the array at `path`, in order:

```md
:::each from=services
## {{ name }}

{{ description }}
:::
```

- Inside, a path is looked up in the item first, then in the items around it (an outer `:::each`), then in the
  record, as in a [data-driven table](#table)'s row. `record.` always means the record.
- A list alone in the block repeats its items: one list, numbered on, not a list per item.

  ```md
  :::each from=attendees
  1. {{ name }}, {{ company }}
  :::
  ```

- Blocks nest: a `:::table rowsFrom=lines` inside `:::each from=orders` takes each order's own lines, and a cell can
  still print the order's `number` and the record's `currency`.

  ```md
  :::each from=orders
  ## Order {{ number }}

  :::table rowsFrom=lines
  | Item | Amount |
  |---|--:|
  | {{ name }} | {{ amount | currency:EUR }} |
  :::
  :::
  ```

- An empty array, or an optional array (`items[]?` in a [data section](#data-declaration)) that is missing or `null`,
  gives nothing. Any other value that isn't an array fails the record, naming the field and the line.

### Table

```md
:::table rowsFrom=transactions zebra=true widths="3.2 *"
| Amount | Description |
|-------:|:------------|
| {{ amount | currency:EUR }} | {{ remittanceInfo }} |
:::
```

`:::table` wraps one [pipe table](#pipe-tables) and adds what Markdown can't say. Options on the `:::table` line:
- `rowsFrom`: the array field the rows come from. The pipe table then has exactly one row below its delimiter row,
  repeated for each item. An empty array gives no rows: the table shows its header row only (and nothing with
  `header=false`); wrap it in `:::if condition="items"` to leave it out. Without `rowsFrom` the table's rows are
  static, as outside `:::table`.
- `zebra=true`: shade every other row.
- `header=false`: no header row; the header row's cells may then be empty (the pipe table still needs one).
- `borders=grid|rows|none`: `grid` (default) draws every cell, `rows` draws a rule above the table and under every
  row, `none` draws no borders.
- `widths`: column widths in cm, separated by spaces (`widths="2 * 3"`). A `*`, or a column without an entry, shares
  the remaining width equally. Widths that exceed the text width are scaled down together.
- `splitRows=true`: a row that doesn't fit in the room left on the page starts there and goes on over the next page, instead of
  moving there whole. All its cells break at the same height, with at least two lines on each page; a row of three lines or fewer
  stays whole. A row taller than a page is always split.

Rules:
- `rowsFrom` must resolve to an array (or to a missing or `null` field the [data section](#data-declaration)
  declares optional, which gives no rows).
- The body of `:::table` is one pipe table, and nothing else.
- Row placeholders resolve against the current item first, then the record. Prefix a path with `record.` to read the
  record even when the item has a field with the same name. Header placeholders resolve against the record.

A totals block is a table without header and borders over rows the data supplies (the template formats amounts;
it doesn't calculate them):

```md
:::table rowsFrom=totals header=false borders=none widths="10.4 4 3"
|  |  |  |
|--|--|-:|
|  | {{ label }} | {{ amount | currency:EUR }} |
:::
```

with `"totals": [{ "label": "Subtotaal", "amount": 118.98 }, { "label": "Btw", "amount": 24.99 }, ...]`.

## Formatting Values

Without a filter a placeholder prints the value as it is in the data (`19.00`, `2026-02-10`). A filter after `|`
formats it in the template's culture:

| Filter | Example | nl-BE | fr-BE | en-GB |
| --- | --- | --- | --- | --- |
| `number[:decimals]` | `{{ quantity \| number:2 }}` for 1234.5 | `1.234,50` | `1 234,50` | `1,234.50` |
| `currency:<ISO code>` | `{{ total \| currency:EUR }}` for 1234.5 | `€ 1.234,50` | `1 234,50 €` | `€1,234.50` |
| `percent[:decimals]` | `{{ vatRate \| percent }}` for 0.21 | `21%` | `21 %` | `21%` |
| `date[:<.NET format>]` | `{{ issueDate \| date:d MMMM yyyy }}` for "2026-02-10" | `10 februari 2026` | `10 février 2026` | `10 February 2026` |
| `default:"<text>"` | `{{ reference \| default:"-" }}` for null, `""` or a missing field | `-` | `-` | `-` |

- `number` without decimals keeps the value's own decimals (`3` stays `3`, `19.50` stays `19.50`) and adds digit
  grouping. Numbers are read as decimals, so amounts are never rounded through binary floating point; rounding is
  half away from zero. A number written as a JSON string (`"19.5"`) is accepted too.
- `currency` takes an ISO 4217 code and prints that currency's symbol in the culture's currency pattern, with the
  currency's own number of decimals.
- `percent` multiplies by 100: the data holds `0.21` for 21 %.
- `date` reads ISO-8601 dates (`2026-02-10`) and date-times (`2026-02-10T14:30:00`, with an optional offset or `Z`,
  printed as written and never converted to another time zone). Without a format it uses the culture's short date
  (`d`); the format is any [.NET date format](https://learn.microsoft.com/dotnet/standard/base-types/custom-date-and-time-format-strings).
  A format with an offset specifier (`z`, `zz`, `zzz` or `K`, outside quotes) needs a value with an offset or `Z`
  (`2026-02-10T14:30:00+01:00`); a value without one fails for that record, so the output never depends on the
  machine's time zone. The standard format `U` (universal time) is rejected for the same reason.
- `default` prints its text when the field is missing, `null` or an empty string (`""`); any other value, including
  a string of only spaces, `0` and `false`, prints as is.
- One filter per placeholder. Filters work wherever placeholders do: text, headings, list items, table cells, code,
  link destinations and `documentTitle`.
- An unknown filter (`{{ total | money }}`) or an invalid argument (`currency:EURO`, `number:x`) is a template error
  naming the line. A value of the wrong type (`number` on a text, `date` on a number) fails for that record, naming
  the filter, the field and the line; a missing field (without `default`) fails naming the field and the line.
- Culture: the front matter `culture` applies to every record; an application can override it per render
  (`RenderSettings.Culture`). Without either, the invariant culture applies (`1,234.50`, `21 %`, `02/10/2026`).
  Exact glyphs come from the operating system's ICU data, which can differ slightly between versions (for example
  the space before `%`). Don't run with `InvariantGlobalization` enabled (common in container images) when a template uses a culture: the culture is then
  unknown and parsing fails.
- Formatted values may contain non-ASCII characters (`€`, `£`, `é` in month names) and no-break spaces. A standard
  font writes the WinAnsi characters (see [Fonts](#fonts)), which cover most Western European formats; other
  characters (for example `₹` or `zł`) need a declared font. With a standard font, no-break spaces are
  written as plain spaces.

## Fonts

A template declares the font families it uses, with font files relative to the template (see [asset
paths](#asset-paths) for files outside the template's folder). Declared fonts are embedded in the PDF, so the output
is the same on Windows, Linux, macOS and in containers; fonts installed on the machine are never used.

```md
---
fonts:
  Brand Sans:
    regular: fonts/BrandSans-Regular.ttf
    bold: fonts/BrandSans-Bold.ttf
    italic: fonts/BrandSans-Italic.ttf
    boldItalic: fonts/BrandSans-BoldItalic.ttf
theme:
  fontName: "Brand Sans"
---
```

- `regular` is required; a missing `bold`, `italic` or `boldItalic` falls back to `regular`.
- Code spans use `theme.codeFontName` (default `Courier`), a declared family or a standard font, in the bold or
  italic face of the text around them. Its characters are checked against that family.
- A font file is TrueType (`.ttf`), OpenType with CFF outlines (`.otf`), WOFF (`.woff`) or WOFF2 (`.woff2`), as
  fonts come from Google Fonts or Fontsource. The file needs one of these extensions; its content decides how it is
  read (a `.ttf` holding CFF outlines works). A WOFF or WOFF2 file is
  unpacked when it is read, so it renders exactly as the font it was made from. Font collections (`.ttc`) and
  CID-keyed OpenType fonts (some CJK `.otf` fonts) fail validation: use the `.ttf` version. A
  variable TrueType font prints in its default style only: declare the static files for bold and italic. Check that the
  font's licence allows embedding.
- WOFF2 needs a Brotli decoder, which .NET doesn't have in the browser: in the [playground](https://co-creative.github.io/netdocs/PLAYGROUND.md) a WOFF2
  font fails validation, with a message to convert it to `.ttf`, `.otf` or `.woff`. The library and `netpdf` read it
  everywhere else. The font's own embedding flags (OS/2 `fsType`) are honoured: a font marked
  "restricted licence" (and not also "preview & print" or "editable") or "bitmap embedding only" fails validation;
  a font marked "no subsetting" is embedded whole.
- Pairs of letters are kerned (`AV`, `To`) with the pairs in the font's own `GPOS` or `kern` table; the line breaks count with
  it. Fixed-pitch fonts aren't kerned, and Helvetica and Times only with `theme.kernStandardFonts: true`, by the pairs in
  Adobe's metrics.
- `theme.ligatures: true` sets the ligatures of declared fonts (`fi`, `fl`, `ffi` and what else the font's `liga` feature
  has for Latin letters), for example in a book. Copied and searched text keeps its letters. Code, fixed-pitch fonts and
  letters in two styles are never joined, and a word broken between the letters has them apart. A font without ligatures
  prints as before. Leave it off for Turkish, where a joined `fi` can lose the dot of the `i`.
- There is no limit on the number of distinct characters, and characters outside the Basic Multilingual Plane (for
  example `𝐀`, U+1D400) work when the font has them. Each face is embedded once, as a subset holding only
  the glyphs the document uses (or whole, when the font forbids subsetting).
- Symbol fonts with only a Windows Symbol `cmap` (such as Wingdings) work: their characters are U+F020-U+F0FF,
  and as in other applications the plain codes U+0020-U+00FF select the same glyphs (`A` gives the font's
  U+F041 glyph).
- `theme.fontName` names a declared family (case-insensitive) or a PDF standard font: `Helvetica` (alias `Arial`),
  `Times` (alias `Times New Roman`) or `Courier` (alias `Courier New`). Without `theme.fontName` the document uses
  Helvetica. Any other name is a validation error.
- Standard fonts are not embedded and write the WinAnsi characters (printable ASCII, Latin-1 letters such as `é`,
  `ë`, `ç`, and `€`, `–`, `—`, curly quotes, `…`, `•`, `™`). Other characters (`Ł`, `₹`, Greek, Cyrillic, emoji)
  need a declared font, as body font or as a [fallback font](#fallback-fonts), and validation names the field and
  character otherwise.
- PDF/A (`conformance: pdfa-2b` or `pdfa-3b`) and PDF/UA (`accessibility: pdfua-1`) require every font to be
  embedded, so a standard font fails validation with a conformance level or PDF/UA; declare a font.

The typography example declares Lato in four styles (SIL Open Font License, `example/fonts` in the repository).

### Scripts that aren't supported

Text prints from left to right, one character after another. That is right for Latin, Greek, Cyrillic, Armenian, Georgian,
Chinese, Japanese and Korean. Scripts that run from right to left, or whose letters take their form or place from their
neighbours, would print wrongly: Hebrew, Arabic, Syriac, Thaana, N'Ko, the Indic scripts, Thai, Lao, Tibetan, Myanmar,
Khmer and Mongolian. Such text fails validation or rendering with an error that names the script, the field and the line, whatever
the font has. Currency signs of these scripts (`฿`) print.

Chinese and Japanese text without spaces is broken where the line is full, as one word that is too long: the layout report has an
`OVERFLOW` event for it, and a line can start with a full stop. Support for more
scripts is on the [roadmap](https://github.com/co-creative/netdocs/blob/master/ROADMAP.md).

### Accents

A letter and its accent can be stored as one character (`é`) or as two (`e` and U+0301, as macOS writes names). Both print the same: the two become one
character when the font has it. An accent on a letter for which no such character exists needs a font with a glyph for the accent. An app with
`InvariantGlobalization` doesn't combine them, as .NET doesn't there.

### Fallback fonts

A character the font of its text has no glyph for (`₂` or `→` in a book font) fails rendering. `theme.fallbackFonts`
lists declared families to take such characters from:

```md
---
fonts:
  Fraunces:
    regular: fonts/Fraunces9pt-Regular.ttf
  IBM Plex Sans:
    regular: fonts/IBMPlexSans-Regular.ttf
theme:
  fontName: Fraunces
  fallbackFonts: [IBM Plex Sans]
---
CO₂ emissions → down.
```

- Each character the text's font lacks is set in the first fallback family that has it, in the same bold or
  italic face; the rest of the text keeps its font. Here `CO` and `emissions` are Fraunces, `₂` and `→` IBM Plex Sans.
- It holds for every font (`theme.fontName`, `theme.codeFontName`, a style's `fontName`) and all text: headings,
  paragraphs, tables, list markers, code, the table of contents, the header and footer.
- Spaces keep the text's font, and a fallback character doesn't change the line height.
- A fallback must be a declared family: it is embedded, also for PDF/A. Write a name with a comma in quotes
  (`["Name, Inc"]`); one name may stand alone (`fallbackFonts: IBM Plex Sans`).
- With fallback fonts, a standard body font (Helvetica, Times, Courier) can show characters outside WinAnsi too: they
  come from the fallback. A character that no font has fails rendering, with the template line and the field.
- A brand file can set the list; a template's own list replaces it.

### Hyphenation

Justified text in a narrow column gets wide gaps when long words can't break. `theme.hyphenate` breaks them, with a
hyphen, where the language allows it:

```md
---
culture: nl-BE
theme:
  hyphenate: true
styles:
  paragraph: { alignment: justify }
  quote: { hyphenate: false }
---
De verantwoordelijkheid van de onderneming voor duurzame verpakkingen.
```

- `true` takes the language of `culture` (the template's, or the one given when rendering). A language sets it apart from
  the culture: `nl`, `fr`, `de`, `en-US` or `en-GB`; regions such as `nl-BE` work too. `en` is American English, and an
  English region other than `US` is British. Any other language, or `true` without a culture, is an error.
- It holds for paragraphs, list items, quotes, captions and notes. A [style](#styles) can set its own `hyphenate`;
  headings are only hyphenated when their style says so. Tables, code, the table of contents, the header and footer
  keep whole words.
- At least three letters stay before the hyphen and three after it, and at most three lines in a row end in one. The last
  word of a paragraph stays whole.
- Web and mail addresses, words with digits, abbreviations such as `BTW` and names such as `JavaScript` stay whole.
- Values from the data are hyphenated too, names included.
- To choose the break points of a word yourself, write soft hyphens (`&shy;`) in it: it then breaks only there. The
  patterns are good, not perfect, and a soft hyphen also corrects a wrong break. A word of another language follows the
  text's rules, so an English word in Dutch text can break wrongly; a soft hyphen at its end (`spillover&shy;`) keeps it
  whole.

### Even spacing

Lines are filled one by one: a line takes every word that fits, even when the next line then gets wide gaps. In justified text
`evenSpacing: true` looks at all lines of a paragraph together and chooses the breaks that keep the spaces most alike:

```md
---
theme:
  evenSpacing: true
styles:
  paragraph: { alignment: justify }
  quote: { evenSpacing: false }
---
Paper is a mat of plant fibres. Rags were beaten to a pulp in water, a mould with a fine mesh was dipped into the vat.
```

- It holds for justified headings, paragraphs, list items, quotes, captions and notes, and changes nothing in other text. A
  [style](#styles) can set its own `evenSpacing`. Tables and code aren't affected.
- It is off by default, because it moves line breaks: a paragraph can take a line more or less.
- It works with and without [hyphenation](#hyphenation), by the same rules. Together they give the most even text.
- A paragraph with a word wider than the line is filled line by line.

### Asset paths

Font and image paths are relative to the template file. With the CLI, a path written in the template may leave the
template's folder (`../assets/logo.png`, `../fonts/Lato-Regular.ttf`); only paths that come from the data must stay
inside the asset root (`--assets`, by default the template's folder). With the library, every path must stay inside the
root of the asset provider: `DocumentTemplate.Load` uses the template's folder as root, so for templates that refer to
`../assets` pass a `DirectoryAssetProvider` rooted at the parent folder (see [library
usage](LIBRARY_USAGE.md#assets)).

## Page breaks

The layout breaks pages so that related lines stay together, without settings:

- A paragraph leaves at least two lines at the bottom of a page and takes at least two to the next one. A paragraph of
  up to three lines isn't split.
- A heading stays with the block after it: the first two lines of a paragraph, a table's header and first row, an image
  with its caption, the first line of a code block. Headings in a row move together.
- A paragraph that ends in a colon ("You need:") and a divider (`---`) stay with the block after them in the same way. A
  longer paragraph takes its last two lines along.
- An image stays with its [caption](#thematic-breaks-and-images), and [columns](#columns) stay next to each other.
- A [`:::spacer`](#spacer) is left out at the top of a page, except on page 1 and after a `:::pageBreak`.

A rule that can't hold, because the blocks together don't fit on an empty page, is dropped for those blocks.

To keep more together:

| Setting | Where | What it does |
|---|---|---|
| `keepTogether: true` | `styles.paragraph`, `styles.quote`, `styles.list`, `styles.code`; `:::paragraph`, `:::table`, `:::group` | The paragraph, whole quote, list item, code block or table stays on one page when it fits on one |
| `keepWithNext: true` | The same, and `:::image` | It stays with the start of the block after it: the last lines or the last row of a long one. `false` turns the colon rule off |
| `:::group` | Around any blocks | Together they stay on one page, or one quote gets its own setting: see [group](#group) |
| `float=true` | `:::image` | An image that doesn't fit goes to the next page and the text fills this one: see [image](#image) |
| `pageBreakBefore` | `styles.heading`, `styles.h1` ... | Each such heading starts a page: `true` the next one, `right` a right-hand (odd) page, `left` a left-hand one |

```yaml
styles:
  h1: { fontSize: 24, pageBreakBefore: right, spaceBefore: 4 }   # chapters on a right-hand page, 4 cm down
  quote: { background: "#F4EEF6", padding: 0.3, keepTogether: true }
```

A heading with `pageBreakBefore` keeps its `spaceBefore` at the top of its page, and starts no second page when nothing is on
the page yet (the first chapter, or after a `:::pageBreak`). A block at a fixed position counts, such as a title page, unless it repeats
on every page; a `:::spacer` there doesn't count, and its height stays above the
heading. When the next page is on the other side, a blank page without
header and footer comes in between. To leave the header out on the chapter's own page, put a
[`:::page header=false`](#page) after the heading: before it, the directive sets the previous page. `header: false` in the style
does it for every chapter. For one heading that differs, write [`:::heading`](#heading): a `#` heading takes no attributes, and
`## Title {pageBreakBefore=false}` prints the braces, with a warning.

## Rendering

- Text wraps at spaces (a word longer than the line breaks at the character that no longer fits) and is aligned
  left, center, right or justify; the last line of a justified paragraph, and a line that ends in a hard line break,
  is left-aligned. A line may mix styles (regular, bold, italic, code, links); each piece is measured in its own face,
  and a word stays whole across a change of style (`**net**work`).
- Links are drawn in `theme.accentColor` and are clickable: each line a link covers gets a link annotation.
- A soft hyphen (U+00AD, `&shy;` in HTML) marks where a word may be hyphenated: it is invisible inside a line, and
  when the line breaks there it prints as `-`. A word that doesn't fit breaks at its last soft hyphen that fits
  with the hyphen, before it would move to the next line or break at a character. The font needs a glyph for `-`,
  not for the soft hyphen; without a `-` glyph soft hyphens stay invisible and never break. With [`hyphenate`](#hyphenation) words also break
  where the language allows it.
- Blocks flow from page to page; paragraphs split between lines, headings, images and table rows move to the next
  page as a whole. A table row taller than a page is split between lines, and with [`splitRows`](#table) every row that doesn't
  fit is. An image, a table's header row or a line of text (a very large font size) taller than a page is a rendering error naming
  the block.
- [Page breaks](#page-breaks) never leave a single line of a paragraph alone, and keep a heading with what follows it.
- Tables repeat their header row on every page they continue on.
- Every page shows `theme.headerText` at the top and `theme.footerText` plus the page number line
  (`theme.pageNumberText`, by default "page / pages", e.g. `2 / 3`) at the bottom.
- Output is byte-deterministic: rendering the same template, data and assets twice gives identical files (fixed
  creation date, document ID derived from the content), on any operating system with Microsoft's .NET builds (see
  the compression note in [library usage](LIBRARY_USAGE.md#output)).

## Accessibility

```yaml
---
documentTitle: Waste collection notice
culture: en-GB
accessibility: pdfua-1
conformance: pdfa-2b
---
```

A tagged PDF (`tagged: true`) carries a structure tree: the logical content in reading order, which screen readers,
reflow and text extraction use. The tree follows the template, so the reading order is the template's order, and
the roles come from the Markdown and the directives:

| Template | Structure element |
|---|---|
| `#` to `######` headings | `H1` to `H6` |
| Paragraphs, `:::paragraph` | `P` |
| Lists | `L`, with an `LI` per item holding the marker (`Lbl`) and the content (`LBody`) |
| Block quotes | `BlockQuote` |
| Code blocks | `Code` |
| Tables, pipe or `:::table` | `Table`, with the header row in `THead` (its cells `TH`, scope column) and the rows in `TBody` (`TR`, `TD`); a table without rows (an empty `rowsFrom`) holds its header row directly |
| Links | `Link`, with its text and the link annotation |
| `:::toc` | `TOC`, with a `TOCI` per entry holding its title, page number and links |
| Images with alternative text | `Figure`, with the alt text |
| Images with a link | `Link`, with the `Figure` and the link annotation, both described by the alt text (without one, by the destination) |

Everything else is an artifact, which assistive technology skips: the header, footer and page numbers, a table's
header row repeated on the next pages, borders, zebra stripes, dividers, and images without alternative text
(decorative images). The links in a repeated header row, and in the copies of a block with
[`pages`](#repeated-on-later-pages), do belong to the structure: the `Link` element of the original has the annotations
of all its pages, so a link works on every page and is read once. A table that runs over several pages is one `Table`. The document language (`/Lang`) is
`culture` (`en` without one), and a viewer shows `documentTitle` in its title bar.

`accessibility: pdfua-1` writes a tagged PDF that follows PDF/UA-1. It adds the PDF/UA identification to the XMP
metadata (with `conformance` too, so a file can be PDF/A-2b and PDF/UA-1 at once), and validation checks the rules a
template can break, naming the line:

- every font is embedded: `theme.fontName` (and `theme.codeFontName` with code spans) must be a declared TrueType
  font, as for PDF/A;
- `documentTitle` is set;
- the first heading is level 1, and no heading goes more than one level deeper than the one before it (`#` then
  `###` fails; going back up, `###` then `#`, is fine). Headings inside `:::if` are checked for each record too, as
  rendered.

An image without alternative text is a `DECORATIVE_IMAGE` warning under PDF/UA, with no fix: if the image carries
meaning, write a description (`![Company logo](logo.png)`, `alt="Company logo"` on `:::image`); a decorative image
(a rule, a background) is fine as it is. An image with a link always needs a description that says where it leads. `tagged: false` doesn't turn tagging off with `pdfua-1`. Without `tagged`
and `accessibility` the PDF is exactly as before, byte for byte.

## Checks

The `checks` section states what must be true of every document the template renders: the number of pages, a field
on the first or last page, fields that must be shown, no overflow. `netpdf template check` (see
[The netpdf command](CLI.md#template-check)) and `DocumentTemplate.CheckAsync` (see
[library usage](LIBRARY_USAGE.md#checks)) verify them on the layout of each record, without writing a PDF; a person
reviews a short list of checks instead of every PDF. Checks never change the rendered PDF, and `template render` only
runs them with `--check`.

```md
---
data:
  invoiceNo: string
  customer:
    name: string
  lines[]:
    description: string
    amount: number
  total: number
checks:
  - name: fits one page
    pages: { max: 1 }
    when: { count: lines, max: 15 }
  - name: total on the last page
    onPage: { field: total, page: last }
  - shown: [invoiceNo, customer.name, "lines[].amount"]
  - name: no layout problems
    noEvents: all
  - allFieldsShown: true
---
# Invoice {{ invoiceNo }}

{{ customer.name }}

:::table rowsFrom=lines
| Description | Amount |
|---|---:|
| {{ description }} | {{ amount | number }} |
:::

Total: {{ total | number }}
```

Each check starts with `- ` and has exactly one kind, from a fixed list (not an expression language):

| Kind | Passes when |
|---|---|
| `pages: { max: n }` | the record lays out on at most `n` pages |
| `pages: { exactly: n }` | the record lays out on exactly `n` pages |
| `onPage: { field: path, page: first }` | the field's value is printed on that page: `first`, `last` or a page number |
| `shown: [path, ...]` | every field's value is printed somewhere in the document |
| `noEvents: [OVERFLOW, ...]` | the layout has none of these [layout events](LAYOUT_REPORT.md#events): `OVERFLOW`, `PAGE_BREAK`, `HEADER_REPEATED`, `WIDOW`, `ORPHAN`; `noEvents: all` means every event but `PAGE_BREAK` and `HEADER_REPEATED` |
| `allFieldsShown: true` | every field of the data shape is used by a placeholder, a `:::if` condition or a `rowsFrom` |

A check may also have:

- `name:`, the name results show (without it, the kind: `pages`, `onPage`, ...);
- `when:`, so it only applies to some records: `when: field`, `when: not field`, `when: field == value` and
  `when: field != value` are true as the same [condition](#conditional) of `:::if` is (a field the record doesn't
  have is false, and equals `null`); `when: { count: lines, max: 15 }` and
  `when: { count: lines, min: 2 }` compare an array's number of items. No other forms: a value that needs computing
  belongs in the data. A check whose `when` is false is skipped for that record.

Values are written on the key's line: a map `{ key: value, ... }` or a list `[a, b]`. Kinds, keys and event codes are
case-sensitive. Quote a path with `[]` in a list or map (`"lines[].amount"`).

**Field paths** are names separated by `.` (`customer.name`); `lines[].amount` means the amount of every item of
`lines`, and `lines[2].amount` (or `lines.2.amount`) one item. A path may name an object or an item
(`customer`, `lines[0]`): it is then shown when any field under it is. With a [data declaration](#data-declaration)
every path must name a declared field, and an array's items need `[]` or `[n]`; without one, any path is accepted.

**How fields are found:** `onPage` and `shown` look for text bound from the field's data path, not for its formatted
text, so `1.250,00` versus `1250` and a value that appears twice never mislead them. A field is shown when its
placeholder printed some text: a missing or `null` value prints nothing, so it is not shown (unless a `default`
filter prints its text). With `[]` every item the record has must be shown; an empty or missing array passes.

**`allFieldsShown`** is a template-level check: it compares the data shape (declared, or inferred when there is no
`data` section, in which case it always passes) with the paths the template uses, so it gives the same result for
every record. A field used only under a `:::if` that is false for a record still counts. Fields a record has but the
shape doesn't (`$case`, `internalId`) don't count. A `:::if` on an object, or the `rowsFrom` of an array of objects,
doesn't use the fields under it.

**Results:** each check passes, fails or is skipped. A failure is an error, never a warning, and names the record,
the check (its name or its kind) and, where it applies, the page, the template line and the data path: `record 17,
check "fits one page": 2 pages, max 1 (page 2, line 34)`. A failure of `allFieldsShown` gives the field's line in the
data declaration.

**Errors when parsing:** an unknown kind or key, a missing argument, an unknown event code, a malformed `when` and a
field path the data declaration doesn't have fail parsing, naming the line and suggesting the closest name
(`Unknown check 'onpage' ... Did you mean 'onPage'?`).

**Edge cases:** checks hold for the records you check. `netpdf template check --cases` (and
`DocumentTemplate.GenerateEdgeCases`) generates records from the data shape that each vary one field of a sample (a
long or unbroken name, an empty array, 200 items, a missing optional field, a large amount, a leap day, non-ASCII
or CJK text) and checks each one, naming the case in every failure: `case "unbroken customer.name", check "no layout
problems": OVERFLOW ...`. A case that can't be rendered at all (a character the font can't write) is reported as a
failure of that case. See [Template cases](CLI.md#template-cases). A failure that reflects what the template is for
(an invoice's few total lines don't fit one page when there are 200) is better stated with `when:` than ignored.

## Full Examples

The [examples](https://co-creative.github.io/netdocs/EXAMPLES.md) show complete templates and the PDFs they render: an invoice (culture, formatting
filters, a totals table, Dutch page numbering), a letter with positioned blocks, conditionals and embedded fonts, a
PDF/A invoice with an XML attachment, and a text in four fonts flowing over pages.

## Validation Rules

Template-level rules (front matter: `page`, `theme`, `fonts`, `styles`, `culture`, `conformance`, the syntax of placeholders, filters and directives, and block attributes such as
`alignment`, `fontSize`, positions, widths, `spacing`, `borders` and table `widths`) are checked once, when the
template is parsed (`template validate` without data checks them too). Their errors name the template and the
line, never a record, and are reported once however many records a batch has; a block attribute error starts with the
block kind (`paragraph.alignment must be one of ...`). Record-level rules (block content such as text, image paths
and table rows, images, characters the standard fonts can show) are checked for every record after binding:

- The template body must contain at least one block (an empty file fails with "The template is empty.").
- `page.size` must be one of the named sizes; `page.width` and `page.height` must be set together, each from 5 to
  200 cm.
- Margins and `theme.fontSize` must be greater than zero.
- `theme.accentColor` must be `#RRGGBB`.
- `theme.fontName` must name a declared font family or a standard font; declared font files must exist and be
  TrueType (`.ttf`); text set in a standard font must use WinAnsi characters only, unless `theme.fallbackFonts` is
  set. Each `theme.fallbackFonts` entry must name a declared family.
- Images must be PNG, JPEG or SVG (files or `data:` URIs); PNG and JPEG of at most 50 megapixels, and their headers
  must pass the checks rendering makes (PNG colour type and bit depth; JPEG coding process, precision and component count), so a
  valid batch doesn't stop halfway on an image.
- `culture` must be a known culture; filters must be known and have valid arguments.
- `conformance` must be `none`, `pdfa-2b` or `pdfa-3b`; with a conformance level `theme.fontName` must be a declared
  (embedded) font and JPEG images must not be CMYK (4 colour components).
- `tagged` must be `true` or `false`; `accessibility` must be `none` or `pdfua-1`. With `pdfua-1` `theme.fontName`
  must be a declared font, `documentTitle` must be set, the first heading must be level 1 and no heading may skip a
  level (see [Accessibility](#accessibility)).
- Table `borders` must be `grid`, `rows` or `none`.
- HTML (except `<br>` and comments), images inside text and links other than `http:`, `https:` and `mailto:` fail
  (a link destination from the data is checked per record).
- With a `data` section, every path the template uses must name a declared field of a type that suits its filter,
  and every record must match the declaration (see [Data declaration](#data-declaration)).
- Every check in `checks` has one known kind with valid arguments, and with a `data` section its field paths name
  declared fields (see [Checks](#checks)).
- Lists, quotes and `:::if` blocks nest at most 64 levels deep, and leave at least 1 cm of width for the text.
- A pipe table has at least one row and no empty header cell (unless `:::table header=false`); with `rowsFrom` it
  has exactly one row, which an empty array repeats no times. The body of `:::table` is one pipe table.

### Warnings

Some text parses but probably doesn't mean what it looks like. Such text is a warning, not an error: the template
parses and renders as written, and `template validate` reports the warning with its line after its result
(`--warnings-as-errors` makes it fail), `template render` prints it on stderr, and the library lists it in
`DocumentTemplate.Warnings`. Each warning has a stable code:

| Code | When | What to write instead |
|---|---|---|
| `SETEXT_HEADING` | A `---` or `===` line directly under text: it makes the text a level-2 or level-1 heading. | `## Heading` for a heading; a blank line before `---` for a divider. |
| `ORDERED_LIST_START` | A block that starts with a number, a `.` or `)` and a space other than `1.` (`2026. A good year`), and has one item: it is an ordered list numbered from that number. | Escape the delimiter: `2026\. A good year`. |
| `INDENTED_CODE` | Text indented by four spaces or more after a blank line: it is a code block. | Remove the indentation, or fence the code block with ```` ``` ````. |
| `UNDEFINED_REFERENCE` | `[text]`, `[text][label]` or `[text][]` with no definition `[label]: url`: it reads as a link reference and prints as text. Not reported when a placeholder is inside (`[{{ n }}]`). | Escape each opening bracket (`\[note]`, `\[text]\[label]`), or add the definition. |
| `COLLAPSED_BLANK_LINES` | With `markdown.blankLines: collapse`, more than one blank line between blocks: the extra lines have no effect. | Remove the extra lines, or use `blankLines: space`. |
| `HEADING_ATTRIBUTES` | A `#` heading that ends in `{key=value}`: it prints as text, because such a heading takes only an id (`{#id}`). | [`:::heading`](#heading) with the attributes, or a heading [style](#styles). |
| `FLOAT_IGNORED` | `float` on an image in a `:::group` that is kept together or in a `:::column`: the image stays with the blocks around it. | Remove `float`, or put the image outside. |
| `BRAND_OVERRIDE` | A front matter value overrides the value of the template's brand file (see [Brand files](#brand-files)); one warning per template line, naming each key with both values. | Remove the key to use the brand's look, or keep it when this template must differ. |
| `DECORATIVE_IMAGE` | With `accessibility: pdfua-1` (or `--accessibility pdfua-1`), an image without alternative text: PDF/UA writes it as an artifact that assistive technology skips. | A description: `![Company logo](logo.png)`, or `alt="..."` on `:::image`; nothing when the image is decorative. An image with a link always needs one. |

For example, this body gives a `SETEXT_HEADING` warning at its second line, and renders "Total due" as a heading:

```text
Total due
---
```

`template explain --template <file>` shows how the body was read, one line per block, with the warnings.

#### Fixes

Every warning and error has a range (start and end line and column) and zero or more fixes: edits of the template
text that resolve it. The playground offers them on the marker, `template validate --format json` lists them, and
`template fix` applies them (see [The netpdf command](CLI.md)). A fix is *safe* only when it is a did-you-mean
with a single candidate (`currncy` becomes `currency`); a tool may apply it without asking. Every other fix is
unsafe and is for a person or agent to choose: one fix per candidate when several names are equally close, and every
warning fix, because a warning means the author probably meant something else:

| Code | Fixes (all unsafe) |
|---|---|
| `SETEXT_HEADING` | Write it as an ATX heading (`## Total due`, the lines joined); or put a blank line before the underline (a divider after `---`, text after `===`). |
| `ORDERED_LIST_START` | Escape the number (`2026\. A good year`). |
| `INDENTED_CODE` | Remove four columns of indentation (a paragraph); or fence the lines with ```` ``` ```` (a code block that prints the same). |
| `UNDEFINED_REFERENCE` | Escape the opening brackets (`\[note]`). |
| `COLLAPSED_BLANK_LINES` | Remove the extra blank lines. |
| `HEADING_ATTRIBUTES` | None. |
| `FLOAT_IGNORED` | None. |
| `BRAND_OVERRIDE` | Remove the overriding line, and the sections it leaves empty, so the brand's value applies. |
| `DECORATIVE_IMAGE` | None: only the author knows what the image shows. |

Fixes keep quote markers and list indentation as they are.

Errors about an unknown directive, directive attribute, filter, front matter key or record field name the closest
known name when there is one (the same letters in another case, or at most two edits away):
`Directive 'table' does not support attribute 'rowsfrom'. Allowed: ... Did you mean 'rowsFrom'?`. Directive
attributes are case-sensitive (`rowsFrom`, not `rowsfrom`); directive names, filters, front matter keys and record
fields are not.
