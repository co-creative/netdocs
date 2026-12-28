---
title: Net.Code.Pdf
layout: home
description: PDF templates you can test. Render PDFs in .NET from Markdown and JSON or .NET objects, with checks, edge cases, page snapshots, PDF/A and PDF/UA, and no dependencies.
---

<div class="home">
<section class="hero">
<div class="wrap">
<div>
<span class="badge"><b>{{version}}</b> · .NET 10 · .NET 11 · MIT</span>
<h1>PDF templates <em>you can test</em>.</h1>
<p>Write a document as Markdown, render it in-process from JSON or .NET objects, and check it like code before anyone receives it: quotes, invoices, letters, reports, books.</p>
<div class="actions">
<a class="button primary large" href="QUICKSTART.html">Get started</a>
<a class="button large" href="INSTALL.html">Install</a>
<a class="button large" href="playground/">Try it in the browser</a>
</div>
<div class="install code-block"><code>dotnet add package Net.Code.Pdf.Templating</code><button type="button" class="copy" aria-label="Copy command">Copy</button></div>
</div>
<div>

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/invoice.md");   // parse once; thread-safe
byte[] pdf = template.Render(new { InvoiceNo = "INV-1", Total = 1234.5m });
```

</div>
</div>
</section>

<section>
<div class="wrap">
<h2>Pick your way in</h2>
<p class="lead">A template is a Markdown file. The library renders it in your application; the <code>netpdf</code> command renders the same file from JSON, and also splits and merges PDFs.</p>
<div class="cards">
<a class="card" href="TEMPLATE_FORMAT.html"><span class="eyebrow">Write</span><h3>Template format</h3><p>Front matter, Markdown, tables with rows from the data, conditions, fonts, brand files and checks.</p><span class="more">Write a template →</span></a>
<a class="card" href="LIBRARY_USAGE.html"><span class="eyebrow">Render</span><h3>Library usage</h3><p>Parse once and render many: assets, settings, PDF/A, attachments, accessibility and errors.</p><span class="more">Use the library →</span></a>
<a class="card" href="REVIEWING.html"><span class="eyebrow">Approve</span><h3>Reviewing changes</h3><p>Pages as snapshots, compared with the approved ones, so that a visual change fails CI until a person approves it.</p><span class="more">Review pages →</span></a>
<a class="card" href="CLI.html"><span class="eyebrow">From a terminal</span><h3>The netpdf command</h3><p>Validate, fix, render and check templates, and split and merge PDFs.</p><span class="more">See the commands →</span></a>
<a class="card" href="EXAMPLES.html"><span class="eyebrow">See it</span><h3>Examples</h3><p>Complete templates, with their PDFs rendered every time this site is built.</p><span class="more">Browse the examples →</span></a>
<a class="card" href="MCP.html"><span class="eyebrow">For agents</span><h3>The netpdf MCP server</h3><p>Validation, fixes, checks, layout and page comparison as tools for a coding agent.</p><span class="more">Connect an agent →</span></a>
</div>
</div>
</section>

<section class="band">
<div class="wrap">
<h2>What makes it different</h2>

- **Checks in the template**: "fits one page", "the total is on the last page", "nothing overflows".
- **Edge cases made for you**: records with very long names, no lines, 200 lines, missing fields and huge amounts, each run through those checks.
- **A layout report**: the page, position, template line and data field of every text, without parsing the PDF.
- **Approved pages**: a visual change fails CI until a person approves it.
- **Ready for coding agents**: an MCP server with validation, fixes, checks and page comparison.
- **Errors instead of wrong documents**, naming the template, line, field and record.
- **No dependencies**: its own layout engine and PDF writer, all .NET, MIT. The same bytes on Windows, Linux, macOS and in the browser.
- **PDF/A and PDF/UA**, validated with veraPDF in CI.

<p><a href="WHY.html">Why Net.Code.Pdf</a> shows each of these, and says when to choose something else.</p>
</div>
</section>

<section>
<div class="wrap">
<h2>What it does</h2>

- **Templates:** CommonMark Markdown with pipe tables: headings, bold, italic, code, clickable links, lists, block quotes, code blocks, dividers and images. `:::` directives add positioned text, sized images, tables with rows from the data, conditionals, spacers and page breaks. Headings stay with the block after them and no line is left alone. For books: page sizes, links to headings, bookmarks, a table of contents and footnotes.
- **Formatting:** `{{ value | number:2 }}`, `currency:EUR`, `percent`, `date:d MMMM yyyy`, `default:"-"` in the template's culture.
- **Fonts:** fonts declared in the template (`.ttf`, `.otf`, `.woff`, `.woff2`) are embedded, so the output is the same on Windows, Linux, macOS and in containers, and kerned. Without a declared font, the PDF standard fonts Helvetica, Times and Courier.
- **Images:** PNG and JPEG from files, memory, embedded resources or `data:` URIs; SVG drawn as vectors, gradients included.
- **Archiving:** PDF/A-2b and PDF/A-3b, with file attachments (for example the UBL XML of an invoice) and custom XMP metadata.
- **Accessibility:** tagged PDF and PDF/UA-1, with the structure read from the Markdown.

</div>
</section>
</div>
