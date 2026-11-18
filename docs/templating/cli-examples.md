# CLI Examples

## Validate Template

```powershell
netpdf template validate --template .\templates\invoice.md
```

Validate with sample data:

```powershell
netpdf template validate --template .\templates\invoice.md --data .\data\invoices.single.json
```

## Render Single PDF

When the input array contains one record, `--output` is a file path.

```powershell
netpdf template render --template .\templates\invoice.md --data .\data\invoices.single.json --output .\output\invoice.single.pdf
```

## Render Multiple PDFs

When the input array contains multiple records, `--output` is a directory and `--name` is required.

```powershell
netpdf template render --template .\templates\invoice.md --data .\data\invoices.batch.json --output .\output --name "{invoiceNo}.pdf"
```

## Read JSON From STDIN

```powershell
Get-Content .\data\invoices.batch.json -Raw | netpdf template render --template .\templates\invoice.md --data - --output .\output --name "{invoiceNo}.pdf"
```

`invoice.md` is just an example name.

The CLI is a thin client of the templating library: applications can render the same templates in-process, one
record at a time, to a byte array or a stream (see [library-usage.md](library-usage.md)).
