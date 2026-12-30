<!-- Generated from docs/WHY.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# Why Net.Code.Pdf

Many libraries write PDFs. This one is built around a different question: **how do you know that the document is right,
for the record you haven't seen yet?** Your templates are files you can check, test and review, like code.

## What makes it different

### 1. Templates you can test

A template states what must be true of every document it renders, in its own front matter:

```yaml
checks:
  - name: fits one page
    pages: { max: 1 }
    when: { count: lines, max: 15 }
  - name: total on the last page
    onPage: { field: total, page: last }
  - name: no layout problems
    noEvents: all
```

The library then makes the difficult records itself: a very long name, a word that can't break, no lines, 200 lines, a missing
field, a huge amount, a leap day, Chinese text. Each one varies a single field, so a failure names its cause:

```text
case "unbroken customer.name", check "no layout problems": OVERFLOW ...
```

One command, `netpdf template check --cases`, runs them all; the library does the same in a unit test. See
[Checks](TEMPLATE_FORMAT.md#checks) and [Edge cases](LIBRARY_USAGE.md#edge-cases).

### 2. It can tell you where every text landed, and why

The [layout report](LAYOUT_REPORT.md) lists, as JSON, each page, block and piece of text with its position, **the
template line it comes from and the data field that filled it**, and every overflow, page break and line left alone. No need to parse
the PDF to test it.

### 3. Every visual change is reviewed

Each page is also available as SVG that is byte-identical when nothing changed. `netpdf template snapshot` compares the pages
with the approved ones in your repository and builds a side-by-side review page; in CI, a change that nobody approved fails
the build. See [Reviewing changes](REVIEWING.md).

### 4. Made for coding agents

`netpdf mcp` gives an agent the same tools: validate with fixes, run the edge cases, read the layout, compare pages. It is
confined to one folder, reads only unless you allow writing, and can't approve pages: a person does. See
[The netpdf MCP server](MCP.md).

### 5. Errors instead of wrong documents

A misspelt field, a missing value, a character the font doesn't have, text in a script the layout can't set: each stops the
render, with the template, line, field and record in the message. Nothing is written when a render fails.

### 6. Only .NET code, no dependencies

Its own layout engine and PDF writer, in one MIT-licensed package without dependencies: no browser to install, no native
library per platform, no fonts taken from the machine. The same template, record and settings give the same bytes on
Windows, Linux, macOS and in the browser, where the [playground](https://co-creative.github.io/netdocs/playground/) runs
the real library.

### 7. Archiving and accessibility built in

PDF/A-2b and PDF/A-3b with attachments (such as the XML of an e-invoice) and PDF/UA-1, together in one file if you want. The project's CI
validates sample documents with [veraPDF](https://verapdf.org/). The PDF's structure for screen readers comes from the Markdown: a heading is a
heading.

## What you write

A template is a Markdown file that a colleague who doesn't program can read and change. It handles letters, quotes, invoices and
reports, and also [books](https://co-creative.github.io/netdocs/EXAMPLES.md): page sizes, running headers, footnotes, a table of contents, hyphenation, floating
figures.

## When to choose something else

| You need | Then |
|---|---|
| To print an existing web page, or a design made in HTML and CSS | A headless browser (Playwright, Puppeteer). There is no HTML or CSS here. |
| Full control over every element, in C# | A library with a layout API in code. Here the layout lives in a template with a fixed set of blocks. |
| Arabic, Hebrew, Thai or Indic text | Another library: these scripts [fail with an error](TEMPLATE_FORMAT.md#scripts-that-arent-supported) here. |
| To fill in, sign, encrypt or edit existing PDFs | A PDF toolkit. The `netpdf` tool splits and merges PDFs, and that is all. |
| Charts drawn from data | Draw the chart as SVG first; the template can print it, sharp at every size. |
| Very long reports (tens of thousands of rows) in little memory | A library that streams pages. A render here is held in memory until it is complete. |
| .NET 8 or .NET Framework | Another library. This one needs .NET 10 or later. |

The [roadmap](https://github.com/co-creative/netdocs/blob/master/ROADMAP.md) says which of these may change.

## Where to go next

[Try it in the playground](https://co-creative.github.io/netdocs/playground/), or follow the [quickstart](https://co-creative.github.io/netdocs/QUICKSTART.md).
