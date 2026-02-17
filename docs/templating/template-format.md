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
- `theme.fontName`, `theme.fontSize`, `theme.accentColor`, `theme.headerText`, `theme.footerText`
- `defaults.paragraph.alignment`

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
- `path` (or `imagePath`) required
- `left`/`leftCm`, `top`/`topCm`, `width`/`widthCm`, `height`/`heightCm`
- `keepAspectRatio`, `alignment`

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
- Block-level rules for heading/paragraph/table/image/positioning apply exactly as before.
