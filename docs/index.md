# Net.Code.Pdf

PDF templates you can test. Write a document as Markdown, render it in-process from JSON or .NET objects, and check it like
code before anyone receives it: quotes, invoices, letters, reports, books.

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/invoice.md");   // parse once; thread-safe
byte[] pdf = template.Render(new { InvoiceNo = "INV-1", Total = 1234.5m });
```

The package is `Net.Code.Pdf.Templating` (MIT). The `netpdf` [command-line tool](INSTALL.md#the-command-line-tool) renders the same templates
from JSON files, and also splits and merges PDFs.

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

[Why Net.Code.Pdf](WHY.md) shows each of these, and says when to choose something else.

## What it does

- **Templates:** CommonMark Markdown with pipe tables: headings, bold, italic, code, clickable links, lists, block
  quotes, code blocks, dividers and images. `:::` directives add positioned text, sized images, tables with rows
  from the data, conditionals, spacers and page breaks. Headings stay with the block after them and no line is left alone. For books: page
  sizes, links to headings, bookmarks, a table of contents and footnotes.
- **Formatting:** `{{ value | number:2 }}`, `currency:EUR`, `percent`, `date:d MMMM yyyy`, `default:"-"` in the
  template's culture.
- **Fonts:** fonts declared in the template (`.ttf`, `.otf`, `.woff`, `.woff2`) are embedded, so the output is the
  same on Windows, Linux, macOS and in containers, and kerned. Without a declared font, the PDF standard fonts Helvetica, Times and Courier.
- **Images:** PNG and JPEG from files, memory, embedded resources or `data:` URIs; SVG drawn as vectors, gradients
  included.
- **Archiving:** PDF/A-2b and PDF/A-3b, with file attachments (for example the UBL XML of an invoice) and custom
  XMP metadata.
- **Accessibility:** tagged PDF and PDF/UA-1, with the structure read from the Markdown.

## Where next

- Try it without installing anything: the [playground](https://co-creative.github.io/netdocs/playground/) renders a
  template in your browser while you edit it, completes keys, directives, fields and filters (Ctrl+Space), marks
  errors at their line, and inserts tables, conditions and other blocks from its Insert menu.
- [Install](INSTALL.md) the package, then follow the [quick start](QUICKSTART.md).
- Browse the [examples](EXAMPLES.md): their PDFs are rendered from the templates every time this site is built.
- The [template format](templating/template-format.md) describes every directive and option; [library
  usage](templating/library-usage.md) the API.
