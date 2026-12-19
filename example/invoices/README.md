# Example: Document Templating

This folder shows the complete templating flow using an invoice-shaped example:

1. Template: `templates/invoice.md`
2. Assets: `assets/logo.png` and the embedded font `fonts/Lato-*.ttf` (SIL Open Font License, `fonts/OFL.txt`)
3. Data: `data/invoices.single.json` and `data/invoices.batch.json`

The engine is generic. The invoice is just one template design.

The invoice is in Dutch (Belgium) and shows the formatting features:

- `culture: nl-BE` in the front matter, so `{{ unitPrice | currency:EUR }}` prints `€ 49,99`,
  `{{ taxRate | percent }}` prints `21%` for `0.21` and `{{ issueDate | date:d MMMM yyyy }}` prints `10 februari 2026`.
- `{{ reference | default:"-" }}` prints `-` when the record has no reference (the second batch record).
- A totals block: a table with `header=false borders=none` over the record's `totals` rows (the caller computes the
  amounts; the template only formats them).
- `theme.pageNumberText: "Pagina {page} van {pages}"` for Dutch page numbering in the footer.
- A `data` section in the front matter that declares the fields of an invoice: the template is checked against it,
  and every record is checked before it renders (`reference: string?` may be missing or null). `netpdf template
  schema --template example/invoices/templates/invoice.md` writes it as JSON Schema.
- A `checks` section that states what must be true of every invoice: up to 15 lines fit on one page, the totals are
  on the last page, the key fields are shown, there is no overflow, widow or orphan, and every declared field is
  used. `netpdf template check` verifies them on the layout of every record; CI runs it.

The template declares Lato, so the font is embedded and the PDF looks the same everywhere (and PDF/A, which requires
embedded fonts, works).

`example/archiving` renders this invoice as PDF/A-3b with its UBL XML attached.


## Validate Template

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template validate --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.single.json
```

## Check Template

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template check --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.batch.json
```

## Render Single Document

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.single.json --output example\invoices\output\invoice.single.pdf --force
```

## Render Multiple Documents

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.batch.json --output example\invoices\output --name "{invoiceNo}.pdf" --force
```
