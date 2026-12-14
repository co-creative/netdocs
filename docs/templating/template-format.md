# Template Format

`netpdf template` now supports a Markdown-first template format (`.md`, `.markdown`).
The template uses:

- YAML front matter for document/page/theme defaults.
- Markdown for narrative paragraphs and headings.
- `:::` directives for positioned blocks, images, tables, conditionals, and page flow.

Only Markdown templates are supported.

## Data Contract

- Input payload root must be a JSON array.
- Each entry must be a JSON object.
- In Markdown templates, placeholders resolve against the current record root, case-insensitively.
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
  `\{{`. A backslash anywhere else prints as is (`a\\b` stays `a\\b`). Inside a quoted value (a directive
  attribute such as `path="..."`, a quoted front matter value or table cell) `\\` is already read as one backslash,
  so write `\\\\{{` there: `path="img\\\\{{ logo }}"` reads `img\` and the value.
- A placeholder may end in one filter that formats the value: `{{ total | currency:EUR }}` (see
  [Formatting values](#formatting-values)).

Applications that use the library instead of the CLI render one record at a time; see
[library-usage.md](library-usage.md).

## Front Matter

Front matter is optional but usually used for title/page/theme/defaults:

```md
---
documentTitle: "Invoice {{ invoiceNo }}"
culture: nl-BE
page:
  size: A4
  marginsCm: [1.8, 1.8, 1.8, 1.8]
theme:
  fontName: "Arial"
  fontSize: 10
  accentColor: "#11558F"
  footerText: "Contoso Ltd"
  pageNumberText: "Pagina {page} van {pages}"
defaults:
  paragraph:
    alignment: justify
---
```

Supported keys:

- `documentTitle`: the PDF's title; a title longer than PDF/A's string limit (32767 bytes: 32767 ASCII
  characters, otherwise 16382 UTF-16 code units) is shortened, in the document information and the XMP alike
- `culture`: an IETF tag such as `nl-BE`, `fr-BE` or `en-GB` for the formatting filters (see
  [Formatting values](#formatting-values)); without it the invariant culture applies
- `conformance`: `pdfa-2b` or `pdfa-3b` renders an archival PDF/A file, `none` (the default) a plain PDF; it needs a
  declared TrueType font as `theme.fontName` (see [Fonts](#fonts)) and RGB or grayscale JPEGs (a CMYK JPEG fails
  validation). The CLI's `--conformance` and the library's
  `RenderSettings.Conformance` override it. Attachments (PDF/A-3b) are added through the library, see
  [Archiving and attachments](library-usage.md#archiving-and-attachments).
- `page.size` (`A4` or `Letter`)
- `page.marginsCm` (`[top, left, bottom, right]`)
- `page.marginTopCm`, `page.marginBottomCm`, `page.marginLeftCm`, `page.marginRightCm`
- `fonts.<family>.regular`, `.bold`, `.italic`, `.boldItalic` (see [Fonts](#fonts))
- `theme.fontName`, `theme.fontSize`, `theme.accentColor`, `theme.headerText`, `theme.footerText`
- `theme.pageNumberText`: the page number line in the footer, with the tokens `{page}` and `{pages}`; default
  `"{page} / {pages}"`, for example `"Pagina {page} van {pages}"` or `"Page {page} of {pages}"`. An empty text
  (`""`) hides the page number. The text may wrap or contain line breaks; the footer band reserves all its lines.
- `defaults.paragraph.alignment`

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
- One filter per placeholder. Filters work in paragraphs, headings, table cells and `documentTitle`.
- An unknown filter (`{{ total | money }}`) or an invalid argument (`currency:EURO`, `number:x`) is a template error
  naming the line. A value of the wrong type (`number` on a text, `date` on a number) fails for that record, naming
  the filter, the field and the line; a missing field (without `default`) fails naming the field and the line.
- Culture: the front matter `culture` applies to every record; an application can override it per render
  (`RenderSettings.Culture`). Without either, the invariant culture applies (`1,234.50`, `21 %`, `02/10/2026`), so
  templates written before `culture` existed print as before. Exact glyphs come from the operating system's ICU
  data, which can differ slightly between versions (for example the space before `%`). Don't run with
  `InvariantGlobalization` enabled (common in container images) when a template uses a culture: the culture is then
  unknown and parsing fails.
- Formatted values may contain non-ASCII characters (`€`, `£`, `é` in month names) and no-break spaces. A standard
  font writes the WinAnsi characters (see [Fonts](#fonts)), which cover most Western European formats; other
  characters (for example `₹` or `zł`) need a declared TrueType font. With a standard font, no-break spaces are
  written as plain spaces.

## Fonts

A template declares the font families it uses, with TrueType files relative to the template. Declared fonts are
embedded in the PDF, so the output is the same on Windows, Linux, macOS and in containers; fonts installed on the
machine are never used.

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
- Only TrueType outlines (`.ttf`) are supported, not OpenType/CFF (`.otf`) or collections (`.ttc`). Check that the
  font's licence allows embedding. The font's own embedding flags (OS/2 `fsType`) are honoured: a font marked
  "restricted licence" (and not also "preview & print" or "editable") or "bitmap embedding only" fails validation;
  a font marked "no subsetting" is embedded whole.
- There is no limit on the number of distinct characters, and characters outside the Basic Multilingual Plane (for
  example `𝐀`, U+1D400) work when the font has them. Each face is embedded once, as a subset holding only the
  glyphs the document uses (or whole, when the font forbids subsetting).
- Symbol fonts with only a Windows Symbol `cmap` (such as Wingdings) work: their characters are U+F020-U+F0FF,
  and as in other applications the plain codes U+0020-U+00FF select the same glyphs (`A` gives the font's
  U+F041 glyph).
- `theme.fontName` names a declared family (case-insensitive) or a PDF standard font: `Helvetica` (alias `Arial`),
  `Times` (alias `Times New Roman`) or `Courier` (alias `Courier New`). Without `theme.fontName` the document uses
  Helvetica. Any other name is a validation error.
- Standard fonts are not embedded and write the WinAnsi characters (printable ASCII, Latin-1 letters such as `é`,
  `ë`, `ç`, and `€`, `–`, `—`, curly quotes, `…`, `•`, `™`). Other characters (`Ł`, `₹`, Greek, Cyrillic, emoji)
  need a declared font, and validation names the field and character otherwise.
- PDF/A (`conformance: pdfa-2b` or `pdfa-3b`) requires every font to be embedded, so a standard font fails
  validation with a conformance level; declare a TrueType font.

The fiscal certificate example declares Lato (SIL Open Font License, `example/fiscal-certifications/fonts`).

## Rendering

- Text wraps at spaces (a word longer than the line breaks at the character that no longer fits) and is aligned
  left, center, right or justify; the last line of a justified paragraph is left-aligned.
- A soft hyphen (U+00AD, `&shy;` in HTML) marks where a word may be hyphenated: it is invisible inside a line, and
  when the line breaks there it prints as `-`. A word that doesn't fit breaks at its last soft hyphen that fits
  with the hyphen, before it would move to the next line or break at a character. The font needs a glyph for `-`,
  not for the soft hyphen; without a `-` glyph soft hyphens stay invisible and never break.
- Blocks flow from page to page; paragraphs split between lines, headings, images and table rows move to the next
  page as a whole. A table row, an image or a line of text (a very large font size) taller than a page is a
  rendering error naming the block.
- A heading stays with the block after it: when the first line of the next flow block (a paragraph line, a table's
  header and first row, an image, a divider) doesn't fit below the heading, the heading moves to the next page too.
  Consecutive headings move together. Positioned blocks are skipped; a page break or the end of the document leaves
  the heading where it is, and so does a heading that couldn't fit with that first line even on an empty page.
- Tables repeat their header row on every page they continue on.
- Every page shows `theme.headerText` at the top and `theme.footerText` plus the page number line
  (`theme.pageNumberText`, by default "page / pages", e.g. `2 / 3`) at the bottom.
- Output is byte-deterministic: rendering the same template, data and assets twice gives identical files (fixed
  creation date, document ID derived from the content), on any operating system with Microsoft's .NET builds (see
  the compression note in [library usage](library-usage.md#output)).

## Markdown Blocks

### Headings

Use Markdown headings:

```md
## Section heading
### Subheading
```

Mapped to `Heading` blocks with corresponding level.

### Paragraphs

Plain Markdown paragraphs are mapped to `Paragraph` blocks.

```md
This is a normal paragraph.

This is another one.
```

## Directives

### Paragraph

```md
:::paragraph left=2.0 top=3.0 width=8.0 fontSize=9 italic=true
Text with {{ placeholders }}.
:::
```

Supported attributes:
- `left`/`leftCm`, `top`/`topCm`, `width`/`widthCm`, `height`/`heightCm`
- `border`, `padding`/`paddingCm`
- `fontSize`, `bold`, `italic`, `alignment`

### Image

```md
:::image path="../assets/logo.png" left=10.5 top=1.0 width=2.8 keepAspectRatio=true
:::
```

Supported attributes:
- `path` (or `imagePath`) required: a PNG or JPEG file, relative to the template. Other formats (BMP, GIF, SVG, ...)
  fail validation. All standard PNG variants are accepted, including 1-bit grayscale (QR codes, scanned
  signatures), palette and interlaced images; transparency (alpha channel or `tRNS`) is kept. JPEGs need 8 bits
  per sample, 1 (gray), 3 (RGB) or 4 (CMYK) components and baseline or progressive (Huffman) coding, as cameras and
  image editors write them; lossless, arithmetic-coded and hierarchical JPEGs fail validation. The same image used several times is embedded once. An
  image may have at most 50 megapixels (width x height); a larger one, or a file whose header claims a larger size,
  fails validation.
- The path may come from the data (`path="{{ qrImage }}"`) and may be a `data:` URI with a base64 PNG or JPEG
  (`data:image/png;base64,iVBORw0...`), so a record can carry its own image, such as a QR code. Base64 makes the
  data about a third larger than the image; for large or shared images, use a file or the library's asset providers.
- A file path that comes from the data must stay inside the asset root: with the CLI the template's directory or
  `--assets <dir>`, with the library the `DirectoryAssetProvider` root. `..`, absolute paths, drive letters, UNC paths
  and symbolic links leading outside fail validation naming the record and the path. Paths written in the template
  itself are not limited this way by the CLI (`../assets/logo.png` works).
- `left`/`leftCm`, `top`/`topCm`, `width`/`widthCm`, `height`/`heightCm`
- `keepAspectRatio` (default `true`), `alignment`

Sizing: with only a width or a height the other follows the image's aspect ratio; with both and
`keepAspectRatio=true` the image is scaled to fit inside that box; with `keepAspectRatio=false` it is stretched to
it. Without a size, one pixel is one point (72 dpi), scaled down to the content width if needed.

### Spacer

```md
:::spacer spacingCm=0.4
:::
```

### Divider

```md
:::divider
:::
```

### Page Break

```md
:::pageBreak
:::
```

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
- `field.path`
- `not field.path`
- `!field.path`

Conditions are strict:
- A field that is missing from the record is an error naming the template, the line, the record and the field.
  Add the field (`"discount": null` or `false`) to the data when it is optional.
- `true` and `false` (also the strings `"true"` and `"false"`, case-insensitive) are themselves.
- A number is true unless it is `0`.
- `null` is false.
- An array is true when it has at least one element, so `:::if condition="items"` shows a block only when there are
  items and `not items` only when the list is empty.
- Any other value (another string, an empty string, an object) is an error naming the field.

`:::if` blocks can be nested up to 64 levels deep; deeper nesting fails parsing, naming the line.

### Table

```md
:::table rowsFrom=transactions zebra=true
columns:
  - header: "Amount"
    align: right
    widthCm: 3.2
  - header: "Description"
    align: left
    widthCm: 8.0
cells:
  - "{{ amount }}"
  - "{{ remittanceInfo }}"
:::
```

Options on the `:::table` line:
- `rowsFrom` (required): the array field the rows come from.
- `zebra=true`: shade every other row.
- `header=false`: no header row; column `header`s are then optional.
- `borders=grid|rows|none`: `grid` (default) draws every cell, `rows` draws a rule above the table and under every
  row, `none` draws no borders.

Rules:
- `rowsFrom` must resolve to an array.
- `columns` and `cells` are required; every column needs a `header` unless `header=false`.
- Number of `cells` must equal number of `columns`.
- Cell placeholders resolve against the current table row first, then the record. Prefix a path with `record.`
  to read the record even when the row has a field with the same name.

A totals block is a table without header and borders over rows the data supplies (the template formats amounts;
it doesn't calculate them):

```md
:::table rowsFrom=totals header=false borders=none
columns:
  - widthCm: 10.4
  - widthCm: 4.0
  - align: right
    widthCm: 3.0
cells:
  - ""
  - "{{ label }}"
  - "{{ amount | currency:EUR }}"
:::
```

with `"totals": [{ "label": "Subtotaal", "amount": 118.98 }, { "label": "Btw", "amount": 24.99 }, ...]`.

## Full Example

See:

- `example/invoices/templates/invoice.md`: culture, formatting filters, a totals table and Dutch page numbering
- `example/fiscal-certifications/templates/fiscal-certificate.md`: positioned blocks, conditionals, embedded fonts
- `example/typography/templates/typography-*.md`: headings and justified paragraphs flowing over pages, in Lato
  and the three standard fonts

## Validation Rules

Template-level rules (front matter: `page`, `theme`, `fonts`, `culture`, `conformance`,
`defaults.paragraph.alignment`, the syntax of placeholders, filters and directives, and block attributes such as
`alignment`, `fontSize`, positions, widths, `spacing`, `borders` and column `align`/`widthCm`) are checked once, when
the template is parsed (`template validate` without data checks them too). Their errors name the template and the
line, never a record, and are reported once however many records a batch has; a block attribute error starts with the
block kind (`paragraph.alignment must be one of ...`). Record-level rules (block content such as text, image paths
and table rows, images, characters the standard fonts can show) are checked for every record after binding:

- `blocks` must contain at least one block.
- `page.size` must be `A4` or `Letter` when specified.
- Margins and `theme.fontSize` must be greater than zero.
- `theme.accentColor` must be `#RRGGBB`.
- `theme.fontName` must name a declared font family or a standard font; declared font files must exist and be
  TrueType (`.ttf`); text set in a standard font must use WinAnsi characters only.
- Images must be PNG or JPEG (files or `data:` URIs) of at most 50 megapixels, and their headers must pass the
  checks rendering makes (PNG colour type and bit depth; JPEG coding process, precision and component count), so a
  valid batch doesn't stop halfway on an image.
- `culture` must be a known culture; filters must be known and have valid arguments.
- `conformance` must be `none`, `pdfa-2b` or `pdfa-3b`; with a conformance level `theme.fontName` must be a declared
  (embedded) font and JPEG images must not be CMYK (4 colour components).
- Table `borders` must be `grid`, `rows` or `none`.
- Block-level rules for heading/paragraph/table/image/positioning apply exactly as before.

## Breaking Changes (strict templates)

- `default` also applies to an empty string (`""`), which used to print nothing.
- A backslash directly before `{{` or `}}` is an escape (`\{{` prints `{{`) and no longer prints;
  two backslashes there (`\\{{`) print one.
- An invalid `page` or `theme` value, `defaults.paragraph.alignment` or block attribute (`alignment=sideways`,
  `fontSize=0`) fails when the template is parsed, once and without a record, instead of for every record at render
  time.
- An array in `:::if` is allowed (non-empty is true); it used to be an error.
- With the CLI, an image path from the data that leaves the asset root (the template's directory, or `--assets`)
  fails validation; it used to be read from anywhere.

## Changes with the own PDF writer

The templating library now writes PDFs with its own writer instead of PdfPig's. Not breaking for templates or the
CLI; the output bytes change:

- Standard fonts accept every WinAnsi character (`é`, `€`, `–`, curly quotes, ...) instead of printable ASCII only.
- TrueType fonts are embedded once per face as a Type 0 subset, with no limit on distinct characters and support
  for characters outside the Basic Multilingual Plane. Files are smaller.
- Attachments are written with the pages: a PDF has one trailer instead of an incremental update.
- The producer in the document information and XMP is `Net.Code.Pdf.Templating` (it was `PdfPig`).
- Text positions, images and extracted text are unchanged.

## Breaking Changes (PdfPig renderer)

Rendering moved from PDFsharp-MigraDoc to netpdf's own layout engine on the PdfPig writer:

- BMP images are no longer accepted; convert them to PNG.
- An unknown `theme.fontName` (for example `Century Gothic` without a `fonts` declaration) is a validation error
  instead of a silent fallback; declare the font or use a standard font.
- Standard fonts (`Arial`, `Helvetica`, `Times`, `Courier`, ...) only supported printable ASCII (WinAnsi since the
  own PDF writer); declare a TrueType font for other characters.
- Line breaks and spacing differ slightly from the MigraDoc output (different font metrics; spacers and dividers no
  longer add an empty line's height); the text content is the same.
