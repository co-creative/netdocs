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
The file names are made safe the same way on every OS: `< > : " / \ | ? *` and control characters become `_`,
trailing dots and spaces are removed, a reserved Windows device name (`CON`, `PRN`, `AUX`, `NUL`, `COM1`-`COM9`,
`LPT1`-`LPT9`, also with an extension) gets a `_` prefix, and `.pdf` is added when missing. Split `--suffixes` get the
same character replacement and trimming.

```powershell
netpdf template render --template .\templates\invoice.md --data .\data\invoices.batch.json --output .\output --name "{invoiceNo}.pdf"
```

## Render PDF/A

`--conformance pdfa-2b` or `--conformance pdfa-3b` renders every record as an archival PDF/A file (overriding the
template's `conformance`; `--conformance none` turns it off). The template needs a declared TrueType font; with a
standard font the command fails with exit code 1 before writing anything. Attachments are library-only (see
[library-usage.md](library-usage.md#archiving-and-attachments)).

```powershell
netpdf template render --template .\templates\invoice.md --data .\data\invoices.batch.json --output .\output --name "{invoiceNo}.pdf" --conformance pdfa-3b
```

`template validate` takes the same option to check that a template can be rendered as PDF/A:

```powershell
netpdf template validate --template .\templates\invoice.md --conformance pdfa-2b
```

## Read JSON From STDIN

```powershell
Get-Content .\data\invoices.batch.json -Raw | netpdf template render --template .\templates\invoice.md --data - --output .\output --name "{invoiceNo}.pdf"
```

`invoice.md` is just an example name.

The CLI is a thin client of the templating library: applications can render the same templates in-process, one
record at a time, to a byte array or a stream (see [library-usage.md](library-usage.md)).
