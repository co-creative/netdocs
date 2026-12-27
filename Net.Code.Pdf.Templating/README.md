# Net.Code.Pdf.Templating

PDF templates you can test. Write a document as Markdown, render it in-process from JSON or .NET objects, and check it like
code before anyone receives it: quotes, invoices, letters, reports, books.

## What makes it different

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

More, and when to choose something else: [Why Net.Code.Pdf](https://co-creative.github.io/netdocs/WHY.html).

> The API follows semantic versioning: a breaking change comes only with a new major version.

## Example

`templates/quote.md`:

```md
---
documentTitle: "Offerte {{ number }}"
culture: nl-BE
fonts:
  Lato:
    regular: fonts/Lato-Regular.ttf
theme:
  fontName: Lato
  pageNumberText: "Pagina {page} van {pages}"
---

# Offerte {{ number }}

Datum: {{ date | date:d MMMM yyyy }}

:::table rowsFrom=lines
| Omschrijving | Bedrag |
|---|---:|
| {{ description }} | {{ amount | currency:EUR }} |
:::
```

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/quote.md");   // parse once; thread-safe

var quote = new
{
    Number = "Q-1",
    Date = "2026-02-10",
    Lines = new[] { new { Description = "Consultancy", Amount = 1234.5m } }
};

byte[] pdf = template.Render(quote);

// Or straight to a stream (a file, an HTTP response); the stream stays open.
await using var file = File.Create("quote.pdf");
await template.RenderAsync(quote, file, new RenderSettings { RecordId = "Q-1" });
```

## Features

- Templates: CommonMark 0.31.2 with GitHub pipe tables: headings, paragraphs with bold, italic, code and clickable
  links, lists, block quotes, code blocks, thematic breaks, images and tables (with repeating header rows). `:::`
  directives add what Markdown can't say: positioned text, sized images, tables with rows from the data (zebra rows,
  `header=false`, `borders=grid|rows|none`, column widths), conditionals, spacers and page breaks.
- Formatting: `{{ value | number:2 }}`, `currency:EUR`, `percent`, `date:d MMMM yyyy`, `default:"-"` in the
  template's `culture` (or one set per render).
- Records: a `JsonElement` or any object (System.Text.Json, camelCase); lookup is case-insensitive.
- Assets: images and fonts from the template's directory (paths can't escape it), from memory
  (`InMemoryAssetProvider`), from embedded resources (`EmbeddedResourceAssetProvider`, or
  `DocumentTemplate.FromResource`), or a `data:` URI PNG, JPEG or SVG in the record. SVG images are drawn as vectors (a static subset:
  paths, shapes, transforms, solid colours, opacity, linear and radial gradients).
- Fonts: fonts declared in the template (TrueType, OpenType/CFF, WOFF, WOFF2) are embedded; output is the same on Windows, Linux, macOS and in
  containers, as subsets with no limit on characters, and kerned. Without a declared font, the PDF standard fonts are used
  (WinAnsi characters: Western European letters, `€`, curly quotes). Right-to-left and complex scripts (Arabic, Hebrew,
  Indic, Thai) aren't supported: such text fails with an error.
- Archiving: PDF/A-2b and PDF/A-3b (`RenderSettings.Conformance` or `conformance: pdfa-3b`), file attachments with
  their relationship (`PdfAttachment`, for example the UBL or CII XML of an invoice) and custom XMP metadata. The
  library knows no invoice formats: what is attached is the application's business.
- Accessibility: tagged PDF with a structure tree read from the template (`tagged: true` or
  `RenderSettings.Tagged`), and PDF/UA-1 (`accessibility: pdfua-1` or `RenderSettings.Accessibility`), alone or with
  PDF/A, its rules checked at validation.
- Verifiable: `LayoutAsync` returns a layout report (pages, blocks, the template line and data path of every text,
  and events such as overflow), `CheckAsync` evaluates the `checks:` declared in the template (page count, fields on
  a page, no overflow, every field used), `GenerateEdgeCases` makes records that each vary one field (long and
  non-ASCII text, empty and long lists, missing fields, extreme numbers and dates) to check them on, and
  `RenderSvgPagesAsync` draws each page as SVG for visual review; none of them writes a PDF.
- Errors: `DocumentTemplateException` naming the template, line, record and field.
- Small API: `DocumentTemplate`, its options and settings records, the asset providers and the archiving types;
  everything else (the CLI's batch layer, the parsed models) is internal.
- Platforms: .NET 10 and .NET 11, on Windows, Linux, macOS, in containers and in the browser with Blazor WebAssembly.

## Documentation

- [Documentation site](https://co-creative.github.io/netdocs/): install, quick start, guide
- [Library usage](https://co-creative.github.io/netdocs/templating/library-usage.html)
- [Template format](https://co-creative.github.io/netdocs/templating/template-format.html)
- [Examples](https://co-creative.github.io/netdocs/EXAMPLES.html), with the PDFs they render
- [Playground](https://co-creative.github.io/netdocs/playground/): edit a template and see the PDF, in the browser

Formatting with a `culture` needs ICU culture data: don't enable invariant globalization in containers that render
such templates.
