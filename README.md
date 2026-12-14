# netpdf

A .NET command-line tool (`netpdf`) and library to split and merge PDFs, and to render PDFs from Markdown templates
plus JSON data.

- **CLI** (`Net.Code.Pdf/`, assembly `netpdf`): `split`, `merge`, `template validate` and `template render`.
- **Library** (`Net.Code.Pdf.Templating/`, package `Net.Code.Pdf.Templating`, preview): parse a Markdown template
  once and render records in-process to a byte array or a stream, with culture-aware formatting, embedded fonts and
  images from disk, memory, embedded resources or `data:` URIs, PDF/A-2b/3b output and file attachments (for
  example the UBL XML of an invoice). The CLI's `template` commands use the same library.

Both are managed-only and run on Windows, Linux and macOS; rendering is byte-deterministic. The templating library
writes PDFs with its own writer and has no dependencies; the CLI uses System.CommandLine and PdfPig (split and merge).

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
named with `--name` (for example `"{invoiceNo}.pdf"`). Two records whose names differ only in case
(`INV-1.pdf` and `inv-1.pdf`) are a duplicate on every OS, also on Linux: the command fails before writing
anything, so a batch never depends on the file system's case rules, stays portable to Windows and macOS, and can't
overwrite one of its own outputs on a case-insensitive file system.
Image and font paths written in the template resolve against the template's directory and may leave it
(`../assets/logo.png`). An image path that comes from the data (`path="{{ logo }}"`) must stay inside the asset
root, by default the template's directory; `--assets <dir>` (on `template render` and `template validate`) chooses
another root, such as the parent of `templates/`. A data path that escapes it (`..`, an absolute path, a drive
letter, a UNC path, a symbolic link pointing outside) fails validation naming the record and the path, so the data
can't read arbitrary files. `data:` URIs are unaffected.
`merge`, `split` and `template render` write their outputs all or nothing:

- Every output is first written to a temporary file next to it. The files are moved into place only when all of
  them are complete.
- An existing file is replaced only with `--force`. This also holds for a file that appears while the command runs:
  the command then fails (exit code 1) and leaves that file as it is.
- If a move fails halfway, the outputs already moved are removed and the files they replaced are restored. With
  `--force` an existing output is first moved aside to a backup next to it, which is deleted after a successful commit.
- On failure, the temporary files and the directories the command created are removed. A directory that is not
  empty stays.
- Ctrl+C (or SIGTERM) is checked before every input, page, range, record and laid-out block and before the files are
  moved into place, not in the middle of one step: writing out one finished PDF can't be interrupted. The command then
  cleans up the same way, writes `Cancelled.` to stderr and returns 1, and the process waits for that however long the
  current step takes. Once the moves have started they run to the end. A second Ctrl+C ends the process at once.
- The cleanup is best effort and not crash-safe. If the process is killed (a second Ctrl+C, `kill -9`, closing the
  console window), temporary files (`.<name>.<id>.tmp`) can remain. If that happens while the files are being moved,
  or a restore itself fails, a backup file (`.<name>.<id>.bak`) can remain next to the output.
`--conformance pdfa-2b|pdfa-3b` renders archival PDF/A files.

### Split and merge

`merge <inputs...> --output <file> [--force]` joins two or more PDFs, in the order given, into one file. An output
without an extension gets `.pdf`; another extension is an error. The output can't be one of the inputs, even with
`--force`. A token starting with `-` before `--` is an unknown option (so a misspelled `--outptu` isn't taken for a
file name); inputs whose names start with `-` go after `--`: `merge --output all.pdf -- -draft.pdf report.pdf`.

`split <input> --ranges <ranges> [--output <file>] [--suffixes <list>] [--force]` writes one PDF per range:

- `--ranges` is a comma-separated list of ranges, each one of `N` (one page), `N-M` (pages N to M), `-M` (pages 1
  to M), `N-` (page N to the last page) or `-` (every page). Page numbers are ASCII digits, starting at 1, without a
  sign; spaces around numbers and commas are ignored. Ranges may not overlap and must lie within the document. The
  outputs follow the order of the ranges, so `5-,1-4` puts the last pages in the first file.
- Output names are `<base>.<suffix>.pdf` in the directory of `--output` (default: next to the input), where `<base>`
  is the file name of `--output` without its extension (default: the input's name). Without `--suffixes` the suffixes
  are the range numbers `1`, `2`, ...: `split report.pdf --ranges 1-2,3-` writes `report.1.pdf` and `report.2.pdf`.
- `--suffixes` is a comma-separated list with one suffix per range, for example `--ranges 1,2- --suffixes
  cover,body` gives `report.cover.pdf` and `report.body.pdf`. Suffixes must be non-empty and unique (ignoring case);
  invalid file name characters become `_` and trailing dots and spaces are removed.
- `--output`, when given, must end in `.pdf` or have no extension.

Neither command replaces an existing file without `--force`; see the commit guarantees above.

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
- [Examples](example/): an invoice (nl-BE formatting, totals, Dutch page numbers), a fiscal certificate letter,
  the invoice as PDF/A-3b with its UBL XML attached (`example/archiving`), and a lorem ipsum text in four fonts
  showing paragraphs, headings and page breaks (`example/typography`)
- [OpenSpec changes](openspec/): current proposals and specs

The package is built by CI (`dotnet pack`, uploaded as a workflow artifact) but not published to any feed yet.
