# Example: Archiving (PDF/A and attachments)

This folder renders the invoice example (`../invoices`) as an archival PDF:

- `render-pdfa.cs`: a file-based C# program that uses the library API (`DocumentTemplate`, `RenderSettings`).
- `invoice.ubl.xml`: the same invoice as a UBL 2.1 XML document, the structured data that travels with the PDF.

It writes five files to `output/` (or the directory given as the first argument):

| File | Conformance | Attachments |
| --- | --- | --- |
| `invoice.pdf` | none | none |
| `invoice.attachment.pdf` | none | `invoice.xml` |
| `invoice.pdfa-2b.pdf` | PDF/A-2b | none (the library allows attachments only with PDF/A-3b or no level) |
| `invoice.pdfa-3b.pdf` | PDF/A-3b | `invoice.xml` (`application/xml`, relationship `Alternative`) plus a custom XMP property |
| `invoice.fullfont.pdfa-2b.pdf` | PDF/A-2b | none; Lato with the OS/2 no-subsetting bit (fsType `0x0100`) set in memory, so the whole font is embedded |

The full-font sample patches the font only in memory while it renders (the patched font is never saved or
distributed); the program checks that the whole font program was embedded.

The library has no knowledge of UBL: the XML is just a file with a MIME type, a relationship and a description. The
same API attaches a JSON or CSV export, or the CII XML and XMP extension schema of a Factur-X/ZUGFeRD profile (see
[library usage](../../docs/templating/library-usage.md#archiving-and-attachments)).

CI runs this program and validates the PDF/A files with [veraPDF](https://verapdf.org) (the `conformance` job in
`.github/workflows/ci.yml`), and uploads all samples as the `pdfa-samples` artifact.

## Render

```powershell
dotnet run example/archiving/render-pdfa.cs
```

## Render as PDF/A from the CLI

The CLI renders PDF/A without attachments (attachments are library-only):

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\invoices\templates\invoice.md --data example\invoices\data\invoices.single.json --output example\archiving\output\invoice.cli.pdfa-3b.pdf --conformance pdfa-3b --force
```

## Validate with veraPDF

With Docker (or Podman) installed:

```powershell
docker run --rm -v "${PWD}/example/archiving/output:/data" verapdf/cli:v1.30.3 --format text /data/invoice.pdfa-2b.pdf /data/invoice.pdfa-3b.pdf /data/invoice.fullfont.pdfa-2b.pdf
```
