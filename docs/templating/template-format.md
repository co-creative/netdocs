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
- In Markdown templates, placeholders resolve against the current record root.
- `{{ record.some.path }}` also works.

## Front Matter

Front matter is optional but usually used for title/page/theme/defaults:

```md
---
documentTitle: "Invoice {{ invoiceNo }}"
page:
  size: A4
  marginsCm: [1.8, 1.8, 1.8, 1.8]
theme:
  fontName: "Arial"
  fontSize: 10
  accentColor: "#11558F"
  footerText: "Contoso Ltd"
defaults:
  paragraph:
    alignment: justify
---
```

Supported keys:

- `documentTitle`
- `page.size` (`A4` or `Letter`)
- `page.marginsCm` (`[top, left, bottom, right]`)
- `page.marginTopCm`, `page.marginBottomCm`, `page.marginLeftCm`, `page.marginRightCm`
- `fonts.<family>.regular`, `.bold`, `.italic`, `.boldItalic` (see [Fonts](#fonts))
- `theme.fontName`, `theme.fontSize`, `theme.accentColor`, `theme.headerText`, `theme.footerText`
- `defaults.paragraph.alignment`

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
  font's licence allows embedding.
- There is no limit on the number of distinct characters. A face that writes more than 255 distinct characters in
  one document is embedded once per 255 characters (a limit of the PDF writer), which makes the file a little larger.
- `theme.fontName` names a declared family (case-insensitive) or a PDF standard font: `Helvetica` (alias `Arial`),
  `Times` (alias `Times New Roman`) or `Courier` (alias `Courier New`). Without `theme.fontName` the document uses
  Helvetica. Any other name is a validation error.
- Standard fonts are not embedded and only support printable ASCII: text with accents or symbols (`é`, `ë`, `€`)
  needs a declared font, and validation names the field and character otherwise.

The fiscal certificate example declares Lato (SIL Open Font License, `example/fiscal-certifications/fonts`).

## Rendering

- Text wraps at spaces (a word longer than the line breaks at the character that no longer fits) and is aligned
  left, center, right or justify; the last line of a justified paragraph is left-aligned.
- Blocks flow from page to page; paragraphs split between lines, headings, images and table rows move to the next
  page as a whole. A table row taller than a page is a rendering error naming the table and row.
- Tables repeat their header row on every page they continue on.
- Every page shows `theme.headerText` at the top and `theme.footerText` plus "page / pages" (e.g. `2 / 3`) at the
  bottom.
- Output is byte-deterministic: rendering the same template, data and assets twice gives identical files (fixed
  creation date, document ID derived from the content), on any operating system.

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
  signatures), palette and interlaced images.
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

Rules:
- `rowsFrom` is required and must resolve to an array.
- `columns` and `cells` are required.
- Number of `cells` must equal number of `columns`.
- Cell placeholders resolve against the current table row first, then the record.

## Full Example

See:

- `example/fiscal-certifications/templates/fiscal-certificate.md`

## Validation Rules

The same `DocumentTemplateSpec` validator is applied after binding:

- `blocks` must contain at least one block.
- `page.size` must be `A4` or `Letter` when specified.
- Margins and `theme.fontSize` must be greater than zero.
- `theme.accentColor` must be `#RRGGBB`.
- `theme.fontName` must name a declared font family or a standard font; declared font files must exist and be
  TrueType (`.ttf`); text set in a standard font must be printable ASCII.
- Images must be PNG or JPEG.
- Block-level rules for heading/paragraph/table/image/positioning apply exactly as before.

## Breaking Changes (PdfPig renderer)

Rendering moved from PDFsharp-MigraDoc to netpdf's own layout engine on the PdfPig writer:

- BMP images are no longer accepted; convert them to PNG.
- An unknown `theme.fontName` (for example `Century Gothic` without a `fonts` declaration) is a validation error
  instead of a silent fallback; declare the font or use a standard font.
- Standard fonts (`Arial`, `Helvetica`, `Times`, `Courier`, ...) only support printable ASCII; declare a TrueType
  font for other characters.
- Line breaks and spacing differ slightly from the MigraDoc output (different font metrics; spacers and dividers no
  longer add an empty line's height); the text content is the same.
