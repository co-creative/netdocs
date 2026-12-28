# Net.Code.Pdf

[![CI](https://github.com/co-creative/netdocs/actions/workflows/ci.yml/badge.svg)](https://github.com/co-creative/netdocs/actions/workflows/ci.yml)
[![Docs](https://github.com/co-creative/netdocs/actions/workflows/pages.yml/badge.svg)](https://co-creative.github.io/netdocs/)
[![NuGet](https://img.shields.io/nuget/v/Net.Code.Pdf.Templating.svg)](https://www.nuget.org/packages/Net.Code.Pdf.Templating)
[![Downloads](https://img.shields.io/nuget/dt/Net.Code.Pdf.Templating.svg)](https://www.nuget.org/packages/Net.Code.Pdf.Templating)

PDF templates you can test. Write a document as Markdown, render it in-process from JSON or .NET objects, and check it like
code before anyone receives it: quotes, invoices, letters, reports, books.

- **Checks in the template**: "fits one page", "the total is on the last page", "nothing overflows".
- **Edge cases made for you**: records with very long names, no lines, 200 lines, missing fields and huge amounts, each run
  through those checks.
- **A layout report**: the page, position, template line and data field of every text, without parsing the PDF.
- **Approved pages**: a visual change fails CI until a person approves it.
- **Ready for coding agents**: an MCP server with validation, fixes, checks and page comparison.
- **Errors instead of wrong documents**, naming the template, line, field and record.
- **No dependencies**: its own layout engine and PDF writer, all .NET, MIT. The same bytes on Windows, Linux, macOS and in the
  browser.
- **PDF/A and PDF/UA**, validated with veraPDF in CI.

[Why Net.Code.Pdf](https://co-creative.github.io/netdocs/WHY.html) shows each of these and says when to choose something else. The repository was formerly called netpdf. It holds:

- **CLI** (`Net.Code.Pdf/`, .NET tool `netpdf`, package `Net.Code.Pdf.Cli`): `split`, `merge`, `template validate` (`--format json` for agents), `template fix` (apply the safe fixes), `template render`, `template explain`, `template schema`, `template cases` (edge-case records), `template layout` (layout report),
  `template check` (checks declared in the template, `--cases` for edge cases), `template snapshot` (compare pages with approved ones)
  and `mcp` (an MCP server over stdio for agents: the template commands as tools, confined to a root, read-only unless `--allow-write`).
- **Library** (`Net.Code.Pdf.Templating/`, package `Net.Code.Pdf.Templating`): parse a Markdown template
  once and render records in-process to a byte array or a stream, with culture-aware formatting, embedded fonts and
  images from disk, memory, embedded resources or `data:` URIs, PDF/A-2b/3b output and file attachments (for
  example the UBL XML of an invoice), and tagged PDF and PDF/UA-1 for accessibility. The CLI's `template` commands use the same library.

The library targets .NET 10 and .NET 11 and has no dependencies; the CLI needs .NET 11 and uses System.CommandLine, PdfPig (split and merge)
and the MCP C# SDK.

## Install

```sh
dotnet add package Net.Code.Pdf.Templating      # the library
dotnet tool install -g Net.Code.Pdf.Cli         # the netpdf command
```

## Example

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/invoice.md");
byte[] pdf = template.Render(new { InvoiceNo = "INV-1", Total = 1234.5m });
```

## Documentation

The documentation is at **[co-creative.github.io/netdocs](https://co-creative.github.io/netdocs/)**, with a [playground](https://co-creative.github.io/netdocs/playground/) that runs in the browser.

- [Quickstart](https://co-creative.github.io/netdocs/QUICKSTART.html): render a quote from a template and a .NET object
- [Template format](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.html): front matter, Markdown, directives, tables, fonts, formatting filters
- [Library usage](https://co-creative.github.io/netdocs/LIBRARY_USAGE.html): the in-process API, asset providers, settings and errors
- [The netpdf command](https://co-creative.github.io/netdocs/CLI.html) and [command examples](https://co-creative.github.io/netdocs/CLI_EXAMPLES.html)
- [Release notes](https://co-creative.github.io/netdocs/RELEASE_NOTES.html)
- [Examples](example/): an invoice (nl-BE formatting, totals, Dutch page numbers),
  the invoice as PDF/A-3b with its UBL XML attached (`example/archiving`), a notice as tagged PDF/UA-1
  (`example/accessible`), and a lorem ipsum text in four fonts
  showing paragraphs, headings and page breaks (`example/typography`); four fictional companies, each with a brand file
  shared by two documents: Aurora Studio's proposal and invoice, Helix Labs' release notes (PDF/A-2b and PDF/UA-1) and
  quote, Maison Verte's menu and invitations (fr-BE) and Van Dam Advocaten's letter and fee note (a locked brand)

The [roadmap](ROADMAP.md) says what is next.

## For coding agents

The [agent guide](https://co-creative.github.io/netdocs/FOR_AGENTS.html) gives the call for each task and the rules to follow. [llms.txt](https://co-creative.github.io/netdocs/llms.txt) lists every page of the documentation as Markdown. [`netpdf mcp`](https://co-creative.github.io/netdocs/MCP.html) is an MCP server that validates, fixes, lays out and checks templates.

For Claude Code, install the guide as a skill ([other agents](https://co-creative.github.io/netdocs/AGENT_SKILL.html)):

```
/plugin marketplace add co-creative/plugins
/plugin install netdocs@co-creative
```

## Build

You need the .NET SDK that `global.json` names, and the co-creative package feed in `nuget.config` (see `RELEASING.md`, "Setup"). The shared build, site builder, workflows and release come from the co-creative library kit (`kit.json`).

- Build and test: `dotnet test --solution Net.Code.Pdf.slnx -c Release`.
- Documentation site with the playground: `dotnet dnx CoCreative.LibraryKit --yes -- site _site`. The build fails on broken links and on pages missing from `docs/site.json`.

Run the CLI from source:

```shell
dotnet run --project Net.Code.Pdf -- template validate --template example/invoices/templates/invoice.md
dotnet run --project Net.Code.Pdf -- template render --template example/invoices/templates/invoice.md \
  --data example/invoices/data/invoices.single.json --output example/invoices/output/invoice.pdf --force
dotnet run --project Net.Code.Pdf -- merge --help
dotnet run --project Net.Code.Pdf -- split --help
```

The `template render` data is always a JSON array: one record gives one file, several give a directory of files
named with `--name`. Commands never replace a file without `--force`, and write their outputs all or nothing.
[The netpdf command](https://co-creative.github.io/netdocs/CLI.html) has the details: asset roots, output guarantees, PDF/A, and the `split` and `merge`
options.

## Licence

MIT.
