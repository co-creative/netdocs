# netdocs

Formerly netpdf. A .NET command-line tool (`netpdf`) and library to split and merge PDFs, and to render PDFs from Markdown templates
plus JSON data.

- **CLI** (`Net.Code.Pdf/`, .NET tool `netpdf`, package `Net.Code.Pdf.Cli`, preview): `split`, `merge`, `template validate` (`--format json` for agents), `template fix` (apply the safe fixes), `template render`, `template explain`, `template schema`, `template cases` (edge-case records), `template layout` (layout report),
  `template check` (checks declared in the template, `--cases` for edge cases), `template snapshot` (compare pages with approved ones)
  and `mcp` (an MCP server over stdio for agents: the template commands as tools, confined to a root, read-only unless `--allow-write`).
- **Library** (`Net.Code.Pdf.Templating/`, package `Net.Code.Pdf.Templating`, preview): parse a Markdown template
  once and render records in-process to a byte array or a stream, with culture-aware formatting, embedded fonts and
  images from disk, memory, embedded resources or `data:` URIs, PDF/A-2b/3b output and file attachments (for
  example the UBL XML of an invoice), and tagged PDF and PDF/UA-1 for accessibility. The CLI's `template` commands use the same library.

Both are managed-only and run on Windows, Linux and macOS; rendering is byte-deterministic. The templating library
writes PDFs with its own writer and has no dependencies; the CLI uses System.CommandLine, PdfPig (split and merge)
and the MCP C# SDK.
MIT licensed.

**Documentation: [co-creative.github.io/netdocs](https://co-creative.github.io/netdocs/)**, with the [examples](https://co-creative.github.io/netdocs/EXAMPLES.html)
rendered as PDFs and a [playground](https://co-creative.github.io/netdocs/playground/) that renders your template in the
browser.

```shell
dotnet add package Net.Code.Pdf.Templating --prerelease      # the library
dotnet tool install --global Net.Code.Pdf.Cli --prerelease   # the CLI, from the first release after 0.1.0-preview.5
```

## Build, test, run

Requires the .NET SDK pinned in `global.json`.

```shell
dotnet build Net.Code.Pdf.slnx -c Release
dotnet test Net.Code.Pdf.slnx -c Release
dotnet pack Net.Code.Pdf.slnx -c Release -o artifacts   # the two packages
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
named with `--name`. Commands never replace a file without `--force`, and write their outputs all or nothing. The
[CLI reference](docs/CLI.md) has the details: asset roots, output guarantees, PDF/A, and the `split` and `merge`
options.

## Library

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/invoice.md");
byte[] pdf = template.Render(new { InvoiceNo = "INV-1", Total = 1234.5m });
```

## Documentation

The Markdown sources of the [site](https://co-creative.github.io/netdocs/) are in [docs/](docs/README.md). The shared
build, site builder, workflows and release come from the co-creative library kit (`kit.json`; `RELEASING.md`);
restoring needs the co-creative package feed in `nuget.config` (see `RELEASING.md`, "Setup"). Build the site locally
with `dotnet dnx CoCreative.LibraryKit --yes -- site _site`, which publishes the Blazor WebAssembly playground
(`Net.Code.Pdf.Playground`), renders the examples (`tools/site-extras.sh`) and writes `_site/` (the pages alone:
`dotnet run --project Net.Code.Pdf.Site -c Release -- docs _site`). The build fails on broken links and on pages
missing from `docs/site.json`.

- [Template format](docs/templating/template-format.md): front matter, Markdown, directives, tables, fonts, formatting filters
- [Library usage](docs/templating/library-usage.md): the in-process API, asset providers, settings and errors
- [CLI reference](docs/CLI.md) and [CLI examples](docs/templating/cli-examples.md)
- [Examples](example/): an invoice (nl-BE formatting, totals, Dutch page numbers),
  the invoice as PDF/A-3b with its UBL XML attached (`example/archiving`), a notice as tagged PDF/UA-1
  (`example/accessible`), and a lorem ipsum text in four fonts
  showing paragraphs, headings and page breaks (`example/typography`); four fictional companies, each with a brand file
  shared by two documents: Aurora Studio's proposal and invoice, Helix Labs' release notes (PDF/A-2b and PDF/UA-1) and
  quote, Maison Verte's menu and invitations (fr-BE) and Van Dam Advocaten's letter and fee note (a locked brand)
- [OpenSpec changes](openspec/): current proposals and specs
- [Releasing](RELEASING.md): publishing a version to nuget.org with `kit release <version>`
