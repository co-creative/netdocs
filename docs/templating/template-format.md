# Template Format

`netpdf template` uses Scriban templates (`.sbn`) that render a JSON `DocumentTemplateSpec`.

## Data Contract
- Input payload root must be a JSON array.
- Each entry must be a JSON object.
- In templates, each entry is available as `record`.

## DocumentTemplateSpec

```json
{
  "documentTitle": "Optional title",
  "page": {
    "size": "A4",
    "marginTopCm": 1.8,
    "marginBottomCm": 1.8,
    "marginLeftCm": 1.8,
    "marginRightCm": 1.8
  },
  "theme": {
    "fontName": "Arial",
    "fontSize": 10,
    "accentColor": "#11558F",
    "headerText": "Optional header",
    "footerText": "Optional footer"
  },
  "blocks": []
}
```

## Supported Blocks

### Heading
```json
{
  "type": "Heading",
  "text": "Document title",
  "level": 1,
  "fontSize": 14,
  "bold": true,
  "italic": false,
  "alignment": "Left",
  "leftCm": 2.0,
  "topCm": 4.0,
  "widthCm": 8.0
}
```

### Paragraph
```json
{
  "type": "Paragraph",
  "text": "Body text",
  "fontSize": 9,
  "bold": false,
  "italic": true,
  "alignment": "Justify",
  "leftCm": 2.0,
  "topCm": 6.0,
  "widthCm": 10.0,
  "heightCm": 3.0,
  "border": true,
  "paddingCm": 0.2
}
```

### KeyValues
```json
{
  "type": "KeyValues",
  "items": [
    { "key": "Invoice #", "value": "INV-001" },
    { "key": "Issue Date", "value": "2026-02-10" }
  ]
}
```

### Table
```json
{
  "type": "Table",
  "columns": [
    { "header": "Description", "align": "Left", "widthCm": 8.5 },
    { "header": "Qty", "align": "Right", "widthCm": 2.0 }
  ],
  "rows": [
    ["Widget", "2"],
    ["Support", "1"]
  ],
  "zebra": true
}
```

### Image
```json
{
  "type": "Image",
  "imagePath": "../assets/logo.bmp",
  "widthCm": 2.8,
  "heightCm": 1.2,
  "keepAspectRatio": true,
  "alignment": "Right",
  "leftCm": 10.5,
  "topCm": 1.0
}
```

### Absolute Positioning
- `Heading`, `Paragraph`, and `Image` blocks support absolute positioning via `leftCm` and `topCm` (relative to the full page, not margins).
- `leftCm` and `topCm` must be specified together.
- Positioned `Heading`/`Paragraph` blocks require `widthCm`.
- Optional: `heightCm`, `border`, and `paddingCm` on positioned `Paragraph`/`Heading`.

### Block Text Styling
- `Heading` and `Paragraph` support optional `fontSize`, `bold`, and `italic`.
- For headings, default size is still derived from `level` unless `fontSize` is specified.

### Divider
```json
{ "type": "Divider" }
```

### Spacer
```json
{ "type": "Spacer", "spacingCm": 0.3 }
```

### PageBreak
```json
{ "type": "PageBreak" }
```

## Validation Rules
- `blocks` must contain at least one block.
- `page.size` must be `A4` or `Letter` when specified.
- Page margins and `theme.fontSize` must be greater than zero when specified.
- `theme.accentColor` must be `#RRGGBB` when specified.
- Block validation:
  - `Heading` and `Paragraph`: `text` required.
  - `Heading.level`: must be 1-3 when specified.
  - `alignment`/`align`: `Left`, `Center`, `Right`, or `Justify`.
  - `leftCm` and `topCm`: must be specified together and be zero or greater.
  - `widthCm`: required for positioned `Heading`/`Paragraph`.
  - `heightCm`: must be greater than zero when specified.
  - `paddingCm`: must be zero or greater when specified.
  - `fontSize`: must be greater than zero when specified, and only valid for `Heading`/`Paragraph`.
  - `bold`: only valid for `Heading`/`Paragraph`.
  - `italic`: only valid for `Heading`/`Paragraph`.
  - `KeyValues.items`: at least one item with non-empty `key`.
  - `Table.columns` and `Table.rows`: required and non-empty.
  - Each table row must have the same cell count as `columns`.
  - `Image.imagePath` required.

## Example: Invoice Template (As Just One Use Case)

```scriban
{
  "documentTitle": "Invoice {{ record.invoiceNo }}",
  "theme": {
    "accentColor": "#11558F",
    "footerText": "Contoso Ltd"
  },
  "blocks": [
    { "type": "Heading", "text": "Invoice {{ record.invoiceNo }}", "level": 1 },
    {
      "type": "KeyValues",
      "items": [
        { "key": "Issue Date", "value": "{{ record.issueDate }}" },
        { "key": "Due Date", "value": "{{ record.dueDate }}" },
        { "key": "Customer", "value": "{{ record.customer.name }}" }
      ]
    },
    { "type": "Divider" },
    {
      "type": "Table",
      "columns": [
        { "header": "Description", "align": "Left", "widthCm": 8.5 },
        { "header": "Qty", "align": "Right", "widthCm": 2.0 },
        { "header": "Unit", "align": "Right", "widthCm": 3.0 },
        { "header": "Tax %", "align": "Right", "widthCm": 2.0 }
      ],
      "rows": [
        {{ for item in record.items }}
        ["{{ item.description }}", "{{ item.quantity }}", "{{ item.unitPrice }}", "{{ item.taxRate }}"]{{ if !for.last }},{{ end }}
        {{ end }}
      ]
    },
    { "type": "Paragraph", "text": "{{ record.notes }}" }
  ]
}
```
