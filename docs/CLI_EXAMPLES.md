# Command examples

The commands run from a folder with `templates/` and `data/` next to each other, as in the
[examples](EXAMPLES.md). `netpdf` is a .NET tool: see [install](INSTALL.md#the-netpdf-command).
Every option is described in [The netpdf command](CLI.md).

## Validate Template

```powershell
netpdf template validate --template .\templates\invoice.md
```

Validate with sample data:

```powershell
netpdf template validate --template .\templates\invoice.md --data .\data\invoices.single.json
```

Fail on [warnings](TEMPLATE_FORMAT.md#warnings) too, for example in CI:

```powershell
netpdf template validate --template .\templates\invoice.md --warnings-as-errors
```

Every error and warning with its range and fixes, as JSON (for editors and agents):

```powershell
netpdf template validate --template .\templates\invoice.md --format json
```

Apply the safe fixes (a misspelt name with one close candidate) in place, or first see them as a diff; `--unsafe`
also applies the first fix of each warning:

```powershell
netpdf template fix --template .\templates\invoice.md --dry-run
netpdf template fix --template .\templates\invoice.md
```

See how the body was read, one line per block, with the warnings:

```powershell
netpdf template explain --template .\templates\invoice.md
```

## Export The Data Schema

Write the JSON Schema of the data file (an array of records), declared in the template's
[data section](TEMPLATE_FORMAT.md#data-declaration) or inferred from it, for whoever produces the JSON:

```powershell
netpdf template schema --template .\templates\invoice.md --output .\data\invoices.schema.json
```

`--record` writes the schema of one record instead; without `--output` the schema goes to standard output.

## Run The Template's Checks

Verify the template's [checks](TEMPLATE_FORMAT.md#checks) on every record, without writing a PDF (exit code 1 when
one fails, for example in CI):

```powershell
netpdf template check --template .\templates\invoice.md --data .\data\invoices.batch.json
```

`--format json` prints the results as JSON instead. To render only when every check passes:

```powershell
netpdf template render --template .\templates\invoice.md --data .\data\invoices.batch.json --output .\output --name "{invoiceNo}.pdf" --check
```

## Compare Pages With Approved Snapshots

Render every record's pages as SVG and compare them with the approved ones (exit code 1 when a page changed, was
added or removed); open `.\snapshots\batch\review.html` to see what changed:

```powershell
netpdf template snapshot --template .\templates\invoice.md --data .\data\invoices.batch.json --approved .\snapshots\batch --name "{invoiceNo}"
```

When the change is what you meant, approve it with the same command and `--approve`. See
[Reviewing changes](REVIEWING.md).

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

Every record needs its own file name. Names are compared ignoring case on every OS, Linux included: `INV-1.pdf` and
`inv-1.pdf` are a duplicate and the command fails (exit code 1) before writing anything. On Windows and macOS those
names are the same file, so one record would overwrite the other; comparing them the same way everywhere keeps a
batch portable and keeps a case-insensitive file system from silently losing an output.

## Render One PDF To Print

`--merged` writes all records into one PDF, and `--double-sided` starts every document on the front of a sheet:

```powershell
netpdf template render --template .\templates\invoice.md --data .\data\invoices.batch.json --output .\output\print.pdf --merged --double-sided
```

## Render PDF/A

`--conformance pdfa-2b` or `--conformance pdfa-3b` renders every record as an archival PDF/A file (overriding the
template's `conformance`; `--conformance none` turns it off). The template needs a declared TrueType font; with a
standard font the command fails with exit code 1 before writing anything. Attachments are library-only (see
[library-usage.md](LIBRARY_USAGE.md#archiving-and-attachments)).

```powershell
netpdf template render --template .\templates\invoice.md --data .\data\invoices.batch.json --output .\output --name "{invoiceNo}.pdf" --conformance pdfa-3b
```

`template validate` takes the same option to check that a template can be rendered as PDF/A:

```powershell
netpdf template validate --template .\templates\invoice.md --conformance pdfa-2b
```

## Image Paths From Data

An image path written in the template (`path="../assets/logo.png"`) resolves against the template's directory and
may leave it. A path that comes from the data (`path="{{ logo }}"`) must stay inside the asset root: by default the
template's directory, or the directory given with `--assets`. Relative data paths still start from the template's
directory. With templates in `templates/` and images in `assets/` next to it, make the parent the root:

```powershell
netpdf template render --template .\templates\letter.md --data .\data\letters.json --output .\output --name "{id}.pdf" --assets .
```

A data path that escapes the root (`../../secret.png`, `C:\secret.png`, `\\server\share\x.png`, or a symbolic link
inside the root that points outside it) fails validation with exit code 1, naming the record and the path, before
anything is written. `data:` URIs are unaffected. `template validate --data` takes the same `--assets` option.

## Read JSON From STDIN

```powershell
Get-Content .\data\invoices.batch.json -Raw | netpdf template render --template .\templates\invoice.md --data - --output .\output --name "{invoiceNo}.pdf"
```

## Split And Merge

The options (`--ranges` syntax, `--suffixes`, default output names, `--force`) are described in
[The netpdf command](CLI.md#split-and-merge).

```powershell
# report.1.pdf (pages 1-2) and report.2.pdf (page 3 to the end), next to report.pdf
netpdf split .\report.pdf --ranges "1-2,3-"

# .\out\part.cover.pdf and .\out\part.body.pdf, replacing existing files
netpdf split .\report.pdf --ranges "1,2-" --output .\out\part.pdf --suffixes "cover,body" --force

netpdf merge .\cover.pdf .\report.pdf --output .\combined.pdf
```

`invoice.md` is just an example name.

The CLI is a thin client of the templating library: applications can render the same templates in-process, one
record at a time, to a byte array or a stream (see [library-usage.md](LIBRARY_USAGE.md)).
