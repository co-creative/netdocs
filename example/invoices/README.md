# Example: Document Templating

This folder shows the complete templating flow using an invoice-shaped example:

1. Template: `templates/invoice.md`
2. Asset: `assets/logo.bmp`
3. Data: `data/invoices.single.json` and `data/invoices.batch.json`

The engine is generic. The invoice is just one template design.

An additional domain example is available in `example/fiscal-certifications` for Dutch fiscal certification letters with logo + signature and a second-page transaction table.

## Validate Template

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template validate --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.single.json
```

## Render Single Document

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.single.json --output example\invoices\output\invoice.single.pdf --force
```

## Render Multiple Documents

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.batch.json --output example\invoices\output --name "{invoiceNo}.pdf" --force
```
