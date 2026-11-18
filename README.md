# netpdf

A .NET command-line tool (`netpdf`) and library to split and merge PDFs, and to render PDFs from Markdown templates
plus JSON data.

- **CLI** (`Net.Code.Pdf/`, assembly `netpdf`): `split`, `merge`, `template validate` and `template render`.
- **Library** (`Net.Code.Pdf.Templating/`, package `Net.Code.Pdf.Templating`, preview): parse a Markdown template
  once and render records in-process to a byte array or a stream, with culture-aware formatting, embedded fonts and
  images from disk, memory, embedded resources or `data:` URIs, PDF/A-2b/3b output and file attachments (for
  example the UBL XML of an invoice). The CLI's `template` commands use the same library.

Both are managed-only (PdfPig, System.CommandLine) and run on Windows, Linux and macOS; rendering is byte-deterministic.

## Build, test, run

Requires the .NET SDK pinned in `global.json`.

```shell
dotnet build Net.Code.Pdf.slnx -c Release
dotnet test Net.Code.Pdf.slnx -c Release
dotnet pack Net.Code.Pdf.slnx -c Release -o artifacts   # builds the Net.Code.Pdf.Templating .nupkg
```

Run the CLI from source:

```shell
dotnet run --project Net.Code.Pdf -- template validate --template example/invoices/templates/invoice.md
dotnet run --project Net.Code.Pdf -- template render --template example/invoices/templates/invoice.md \
  --data example/invoices/data/invoices.single.json --output example/invoices/output/invoice.pdf --force
dotnet run --project Net.Code.Pdf -- merge --help
dotnet run --project Net.Code.Pdf -- split --help
```

The `template render` data is always a JSON array: one record gives one file, several give a directory of files
named with `--name` (for example `"{invoiceNo}.pdf"`). Existing files are only overwritten with `--force`.
Writing is all or nothing for `merge`, `split` and `template render`: every output is first written to a temporary
file next to it and moved into place only when all outputs are complete, so a failure leaves no partial files and
existing files untouched.
`--conformance pdfa-2b|pdfa-3b` renders archival PDF/A files.

## Library

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/invoice.md");
byte[] pdf = template.Render(new { InvoiceNo = "INV-1", Total = 1234.5m });
```

## Documentation

- [Template format](docs/templating/template-format.md): front matter, directives, tables, fonts, formatting filters
- [Library usage](docs/templating/library-usage.md): the in-process API, asset providers, settings and errors
- [CLI examples](docs/templating/cli-examples.md)
- [Examples](example/): an invoice (nl-BE formatting, totals, Dutch page numbers), a fiscal certificate letter, and
  the invoice as PDF/A-3b with its UBL XML attached (`example/archiving`)
- [OpenSpec changes](openspec/): current proposals and specs

The package is built by CI (`dotnet pack`, uploaded as a workflow artifact) but not published to any feed yet.
