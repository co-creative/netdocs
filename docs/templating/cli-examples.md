# CLI Examples

## Validate Template

```powershell
netpdf template validate --template .\templates\invoice.sbn
```

Validate with sample data:

```powershell
netpdf template validate --template .\templates\invoice.sbn --data .\data\invoices.single.json
```

## Render Single PDF

When the input array contains one record, `--output` is a file path.

```powershell
netpdf template render --template .\templates\invoice.sbn --data .\data\invoices.single.json --output .\output\invoice.single.pdf
```

## Render Multiple PDFs

When the input array contains multiple records, `--output` is a directory and `--name` is required.

```powershell
netpdf template render --template .\templates\invoice.sbn --data .\data\invoices.batch.json --output .\output --name "{invoiceNo}.pdf"
```

## Read JSON From STDIN

```powershell
Get-Content .\data\invoices.batch.json -Raw | netpdf template render --template .\templates\invoice.sbn --data - --output .\output --name "{invoiceNo}.pdf"
```

`invoice.sbn` is just an example name. The same commands apply to any document template.
