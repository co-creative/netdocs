---
name: netdocs
description: "Use when writing, changing, checking or rendering a PDF template with Net.Code.Pdf.Templating or the netpdf command, or C# code that uses them: Markdown templates with front matter, ::: directives and {{ placeholders }}, DocumentTemplate, RenderSettings, PDF/A, PDF/UA, template checks and page snapshots, or a DocumentTemplateException. Gives the call for each task, the rules to follow, and the fix for each error."
---

<!-- Generated from docs/FOR_AGENTS.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# For agents

How to write templates and render PDFs with Net.Code.Pdf.Templating: the call for each task, the rules to follow, and the fix for each error.

This page is for coding agents, and for people who review their work. The tests of the library parse every template example on it. The other pages of this site give the details; the links lead to them. An agent that writes templates can also use the `netpdf mcp` server, which validates, fixes, lays out and checks templates for it: see [The netpdf MCP server](https://co-creative.github.io/netdocs/MCP.md).

## The call for each task

| Task | Call |
|---|---|
| Install | `dotnet add package Net.Code.Pdf.Templating`. See [Install](https://co-creative.github.io/netdocs/INSTALL.md). |
| Load a template | `DocumentTemplate.Load(path)` (or `LoadAsync`), `DocumentTemplate.FromResource(assembly, "Quote.md")`, `DocumentTemplate.Parse(markdown, options)`. See [Library usage](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#parse-once-render-many). |
| Render one record | `template.Render(record)`: a `byte[]`. To a stream: `await template.RenderAsync(record, stream, settings, cancellationToken)`. See [Output](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#output). |
| Render many records (a mail merge) | `foreach (var document in template.RenderAll(records, record => settings))`: one `document.Pdf` per record, with the template's images read once. See [A mail merge](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#a-mail-merge). |
| Render many records into one PDF to print | `template.RenderMerged(records, record => settings, new MergeSettings { DoubleSided = true })`: one `byte[]`, without PDF/A, tags, links or attachments. See [One PDF to print](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#one-pdf-to-print). |
| Set the culture, creation date or record name | `new RenderSettings { Culture = ..., CreationDate = ..., RecordId = ... }`. See [Render settings](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#render-settings). |
| Write PDF/A, attach the source data | `RenderSettings.Conformance = PdfConformance.PdfA3B` and `Attachments = [new PdfAttachment(...)]`. See [Archiving and attachments](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#archiving-and-attachments). |
| Write an accessible PDF | `RenderSettings.Accessibility = PdfAccessibility.PdfUA1`, or `accessibility: pdfua-1` in the front matter. See [Accessibility](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#accessibility). |
| Check sample records before rendering | `template.Validate(records)`: a `ValidationResult` with `IsValid` and `Errors`. See [Validation](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#validation). |
| Read the warnings of a template | `template.Warnings`, each with a `Code`, a range and `Fixes`. See [Warnings](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#warnings). |
| See where text landed, what overflowed | `await template.LayoutAsync(record, settings, ct)`: a `LayoutReport`. See [Layout report](https://co-creative.github.io/netdocs/LAYOUT_REPORT.md). |
| Run the template's own checks | `await template.CheckAsync(record, settings, ct)`: a `CheckReport`. See [Checks](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#checks). |
| Check it on difficult records | `template.GenerateEdgeCases(sample)`: a JSON array, each record named in `$case`; run `CheckAsync` on each. Command line: `netpdf template check --template quote.md --data quote.json --cases`. See [Edge cases](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#edge-cases). |
| See the pages as images | `await template.RenderSvgPagesAsync(record, settings, ct)`: one SVG per page. See [SVG pages](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#svg-pages). |
| Compare the pages with the approved ones | `netpdf template snapshot --template quote.md --data quote.json --approved snapshots`. See [Reviewing changes](https://co-creative.github.io/netdocs/REVIEWING.md). |
| Apply the safe fixes | `netpdf template fix --template quote.md`. See [The netpdf command](https://co-creative.github.io/netdocs/CLI.md). |
| Get the JSON Schema of a record | `template.DataSchema`. See [Data schema](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#data-schema). |
| Images and fonts from memory or resources | `TemplateOptions.Assets` = `InMemoryAssetProvider`, `EmbeddedResourceAssetProvider` or `DirectoryAssetProvider`. See [Assets](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#assets). |
| Render from the command line | `netpdf template render --template quote.md --data quote.json --output quote.pdf`. See [The netpdf command](https://co-creative.github.io/netdocs/CLI.md). |

Every type is in the namespace `Net.Code.Pdf.Templating`. A parsed template is immutable and thread-safe.

A template is Markdown with YAML front matter, `{{ placeholders }}` and `:::` directives:

```md
---
documentTitle: "Quote {{ number }}"
culture: en-GB
data:
  number: string
  lines[]:
    description: string
    amount: number
---

# Quote {{ number }}

:::table rowsFrom=lines
| Description | Amount |
|-------------|-------:|
| {{ description }} | {{ amount | currency:EUR }} |
:::
```

This program renders it:

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/quote.md");   // once: keep it

byte[] pdf = template.Render(new
{
    Number = "Q-1",
    Lines = new[] { new { Description = "Consultancy", Amount = 1234.5m } },
});
File.WriteAllBytes("quote.pdf", pdf);
```

## Run the netpdf command

When `netpdf` is not installed, run it from its package. This needs the .NET 11 SDK or later, and installs nothing:

```bash
dotnet dnx Net.Code.Pdf.Cli@1.6.0 --yes -- template validate --template quote.md --data quote.json --format json
```

What follows `--` is what follows `netpdf` in every command on this page.

## The loop for writing a template

A template that renders isn't finished. Work in this order, and go back when a step fails:

1. **Declare.** Write `data:` with every field, and `checks:` with what must be true of each document (page count, the fields that
   must be shown, no overflow).
2. **Write** the body. For a company's look use its [brand file](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#brand-files), not settings of
   your own.
3. **Validate**: `netpdf template validate --template quote.md --data quote.json --format json`. Fix every error, read every
   warning.
4. **Check on edge cases**: `netpdf template check --template quote.md --data quote.json --cases`. Fix what real data could contain;
   don't weaken a check to make a case pass. An unbroken word of 120 characters, an empty required field and Chinese
   text without a font for it can stay failing: say so.
5. **Look** at the layout report or the SVG pages of a failing record to find the line and field that cause it.
6. **Hand over**: say what changed on the pages, and which cases still fail and why. A person approves the pages.

Over MCP the same steps are the tools `validate`, `fix`, `check`, `layout` and `snapshot`: see [The netpdf MCP server](https://co-creative.github.io/netdocs/MCP.md).

## What to write for what

| You want | Write |
|---|---|
| A table with a row per item | `:::table rowsFrom=lines` around a pipe table with one body row. See [Table](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#table). |
| Any other block per item | `:::each`. See [Repeated blocks](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#repeated-blocks). |
| Text only for some records | `:::if condition="note"`. See [Conditional](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#conditional). |
| A total, a count, a computed value | A field in the record: templates don't calculate. |
| An amount, a date, a percentage | A filter and a `culture`: `{{ total | currency:EUR }}`. See [Formatting values](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#formatting-values). |
| Blocks next to each other | `:::columns` with a `:::column` each. See [Columns](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#columns). |
| Text at a fixed place, such as an address window | `:::paragraph` with a position. See [Paragraph](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#paragraph). |
| Another size, colour or space for an element | `styles:`, not a directive per block. See [Styles](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#styles). |
| A chapter on a new page | `styles.h1.pageBreakBefore`. See [Page breaks](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#page-breaks). |
| Header, footer, page numbers | `theme.headerText`, `theme.footerText`, `theme.pageNumberText: "Page {page} of {pages}"`. See [Front matter](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#front-matter). |
| Finer typesetting, for a book or a report | `styles.paragraph.alignment: justify` with `theme.hyphenate` and `theme.evenSpacing`; `theme.ligatures: true`; `splitRows=true` on a table with tall rows. See [Even spacing](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#even-spacing). |
| Notes at the bottom of the page, endnotes, or both | `[^label]` with `page.footnotes: page`, `end` or `marked`. See [Footnotes](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#footnotes). |
| An image or QR code to click on | `link="https://..."` on `:::image`, or `[![alt](qr.svg)](https://...)`. See [Image](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#image). |
| A note for the next author | `<!-- a comment -->`: it isn't printed. |

## Rules

1. **Parse once, render many.** Parsing is the expensive part and checks everything that doesn't depend on a record. Keep one `DocumentTemplate` per template (a singleton) and render from any thread; don't parse per request.
2. **One record per document.** `Render` takes one record and `RenderAll` a sequence of them. A record is one JSON object: a `JsonElement`, `JsonNode` or any object (serialised with camelCase names). Placeholders are case-insensitive. For a JSON array, pass `RootElement.EnumerateArray()` to `RenderAll`; only the CLI takes the array itself.
3. **Declare the data.** A `data` section in the front matter makes the template state the shape of its records: every placeholder must name a declared field, and each record is checked before it is bound, with all its problems in one error. See [Data declaration](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#data-declaration).
4. **Write Markdown, not HTML.** HTML other than `<br>` and `<!-- comments -->`, images inside text and links other than `http:`, `https:` and `mailto:` fail. Use `:::` directives for what Markdown can't say. See [Template format](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md).
5. **Declare and embed fonts.** Fonts are files (`.ttf`, `.otf`, `.woff`, `.woff2`) declared under `fonts:`, never read from the operating system. The standard fonts (Helvetica, Times, Courier) show WinAnsi characters only, and PDF/A and PDF/UA need an embedded font. For single characters the font lacks, add a declared family to `theme.fallbackFonts`. See [Fonts](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#fonts).
6. **Keep the output deterministic.** The same template, record, assets and settings give the same bytes, with a fixed creation date by default. Set `CreationDate` only when the PDF must carry the real date.
7. **Treat warnings as mistakes until shown otherwise.** A warning is text that parses but probably doesn't mean what it looks like, such as `---` under a line of text (a heading, not a divider). Apply a fix only when it says what you meant: no warning fix is marked safe.
8. **Let a person approve the pages.** Use `CheckAsync`, the layout report and the snapshot commands to find problems; a person decides what the document should look like.
9. **`RenderAsync` never closes the stream**, and writes nothing when rendering fails or is cancelled.
10. **Don't promise what it can't do.** No HTML or CSS, no calculations in templates, no forms, signatures or encryption, and no Arabic, Hebrew, Indic or Thai text. When a request needs one, say so instead of working around it. See [Why Net.Code.Pdf](https://co-creative.github.io/netdocs/WHY.md#when-to-choose-something-else).
11. **.NET 10 or later** for the library; the `netpdf` tool needs .NET 11.

## Errors and their fixes

Every error is a `DocumentTemplateException` whose message names the template, the line and the record; `Line`, `Record`, `Errors` and, for a template that fails to parse, `Diagnostics` with their `Fixes` carry the same information. See [Errors](https://co-creative.github.io/netdocs/LIBRARY_USAGE.md#errors).

| Message (part) | Cause | Fix |
|---|---|---|
| `Field 'customer.vat' could not be resolved` | The record has no such field, and the data section doesn't declare it optional. | Add the field to the record, fix the name (the message suggests a close one), or declare it optional: `vat: string?`. |
| An unknown filter, or a filter on a value of the wrong type | `{{ total | currncy:EUR }}`, or `currency` on text. | Use a [filter](https://co-creative.github.io/netdocs/TEMPLATE_FORMAT.md#formatting-values) that exists and suits the value; the diagnostic's safe fix corrects a misspelt name. |
| A character the standard font can't show | Text outside WinAnsi in Helvetica, Times or Courier. | Declare a font under `fonts:` and use it. |
| `has no glyph for` | The declared font lacks the character. | Add a family that has it to `theme.fallbackFonts`, or use another font. |
| `is Arabic text, which isn't supported` (or another script) | The layout can't set right-to-left or complex scripts. | No font helps: leave the text out, or tell the person that this document needs another tool. |
| A standard font with a conformance level or `pdfua-1` | PDF/A and PDF/UA need every font embedded. | Declare a font and set `theme.fontName` to it. |
| `resolves outside the asset root` | An image path leaves the asset root (`..`, an absolute path). | Keep assets under the root, or choose a wider root with `DirectoryAssetProvider(root, baseDirectory)`. |
| A table's header row, or a line of a row, that doesn't fit on a page | The page is very low, or the font size very large. | Use a higher page, a smaller font size or a shorter header. |
| `The template is empty.` | The body has no block. | Write the body below the front matter. |

Other exceptions: `ArgumentNullException` for a `null` argument, `OperationCanceledException` for a cancelled render, and the usual file errors from `Load`, `LoadAsync` and `FromResource`.
