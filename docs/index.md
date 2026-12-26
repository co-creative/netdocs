# Net.Code.Pdf

Render PDFs in-process from Markdown templates and JSON data or .NET objects: quotes, invoices, letters,
certificates. Parse a template once, then render any number of records to a `byte[]` or a `Stream`.

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/invoice.md");   // parse once; thread-safe
byte[] pdf = template.Render(new { InvoiceNo = "INV-1", Total = 1234.5m });
```

The package is `Net.Code.Pdf.Templating` (preview, MIT). The `netpdf` [command-line tool](INSTALL.md#the-command-line-tool) renders the same templates
from JSON files, and also splits and merges PDFs.

## What it does

- **Templates:** CommonMark Markdown with pipe tables: headings, bold, italic, code, clickable links, lists, block
  quotes, code blocks, dividers and images. `:::` directives add positioned text, sized images, tables with rows
  from the data, conditionals, spacers and page breaks. Headings stay with the block after them and no line is left alone. For books: page
  sizes, links to headings, bookmarks, a table of contents and footnotes.
- **Formatting:** `{{ value | number:2 }}`, `currency:EUR`, `percent`, `date:d MMMM yyyy`, `default:"-"` in the
  template's culture.
- **Fonts:** fonts declared in the template (`.ttf`, `.otf`, `.woff`, `.woff2`) are embedded, so the output is the
  same on Windows, Linux, macOS and in containers. Without a declared font, the PDF standard fonts Helvetica, Times and Courier.
- **Images:** PNG and JPEG from files, memory, embedded resources or `data:` URIs; SVG drawn as vectors, gradients
  included.
- **Archiving:** PDF/A-2b and PDF/A-3b, with file attachments (for example the UBL XML of an invoice) and custom
  XMP metadata.
- **Deterministic:** the same template, record, assets and settings give byte-identical PDFs.
- **No dependencies:** its own layout engine and PDF writer; no third-party PDF library, no native or HTML engine.
  It runs on Windows, Linux, macOS and, from `0.1.0-preview.4`, in the browser with Blazor WebAssembly.

## Where next

- Try it without installing anything: the [playground](https://co-creative.github.io/netdocs/playground/) renders a
  template in your browser while you edit it, completes keys, directives, fields and filters (Ctrl+Space), marks
  errors at their line, and inserts tables, conditions and other blocks from its Insert menu.
- [Install](INSTALL.md) the package, then follow the [quick start](QUICKSTART.md).
- Browse the [examples](EXAMPLES.md): their PDFs are rendered from the templates every time this site is built.
- The [template format](templating/template-format.md) describes every directive and option; [library
  usage](templating/library-usage.md) the API.
