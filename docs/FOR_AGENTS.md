# For agents

How to write templates and render PDFs with Net.Code.Pdf.Templating {{version}}: the call for each task, the rules to follow, and the fix for each error.

This page is for coding agents, and for people who review their work. The tests of the library parse every template example on it. The other pages of this site give the details; the links lead to them. An agent that writes templates can also use the `netpdf mcp` server, which validates, fixes, lays out and checks templates for it: see [Agents (MCP)](agents.md).

## The call for each task

| Task | Call |
|---|---|
| Install | `dotnet add package Net.Code.Pdf.Templating --version {{version}}`. See [Install](INSTALL.md). |
| Load a template | `DocumentTemplate.Load(path)` (or `LoadAsync`), `DocumentTemplate.FromResource(assembly, "Quote.md")`, `DocumentTemplate.Parse(markdown, options)`. See [Library usage](templating/library-usage.md#parse-once-render-many). |
| Render one record | `template.Render(record)`: a `byte[]`. To a stream: `await template.RenderAsync(record, stream, settings, cancellationToken)`. See [Output](templating/library-usage.md#output). |
| Set the culture, creation date or record name | `new RenderSettings { Culture = ..., CreationDate = ..., RecordId = ... }`. See [Render settings](templating/library-usage.md#render-settings). |
| Write PDF/A, attach the source data | `RenderSettings.Conformance = PdfConformance.PdfA3B` and `Attachments = [new PdfAttachment(...)]`. See [Archiving and attachments](templating/library-usage.md#archiving-and-attachments). |
| Write an accessible PDF | `RenderSettings.Accessibility = PdfAccessibility.PdfUA1`, or `accessibility: pdfua-1` in the front matter. See [Accessibility](templating/template-format.md#accessibility). |
| Check sample records before rendering | `template.Validate(records)`: a `ValidationResult` with `IsValid` and `Errors`. See [Validation](templating/library-usage.md#validation). |
| Read the warnings of a template | `template.Warnings`, each with a `Code`, a range and `Fixes`. See [Warnings](templating/template-format.md#warnings). |
| See where text landed, what overflowed | `await template.LayoutAsync(record, settings, ct)`: a `LayoutReport`. See [Layout report](templating/layout-report.md). |
| Run the template's own checks | `await template.CheckAsync(record, settings, ct)`: a `CheckReport`. See [Checks](templating/template-format.md#checks). |
| Get the JSON Schema of a record | `template.DataSchema`. See [Data schema](templating/library-usage.md#data-schema). |
| Images and fonts from memory or resources | `TemplateOptions.Assets` = `InMemoryAssetProvider`, `EmbeddedResourceAssetProvider` or `DirectoryAssetProvider`. See [Assets](templating/library-usage.md#assets). |
| Render from the command line | `netpdf template render --template quote.md --data quote.json --output quote.pdf`. See [CLI reference](CLI.md). |

The types are in `Net.Code.Pdf.Templating` (`DocumentTemplate`, `DocumentTemplateException`), `Net.Code.Pdf.Templating.Abstractions` (options, settings, reports) and `Net.Code.Pdf.Templating.Assets` (asset providers). A parsed template is immutable and thread-safe.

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

## Rules

1. **Parse once, render many.** Parsing is the expensive part and checks everything that doesn't depend on a record. Keep one `DocumentTemplate` per template (a singleton) and render from any thread; don't parse per request.
2. **One record per call.** A record is one JSON object: a `JsonElement`, `JsonNode` or any object (serialised with camelCase names). Placeholders are case-insensitive. A JSON array of records is the CLI's contract, not the library's.
3. **Declare the data.** A `data` section in the front matter makes the template state the shape of its records: every placeholder must name a declared field, and each record is checked before it is bound, with all its problems in one error. See [Data declaration](templating/template-format.md#data-declaration).
4. **Write Markdown, not HTML.** Headings are levels 1 to 3; HTML other than `<br>`, images inside text and links other than `http:`, `https:` and `mailto:` fail. Use `:::` directives for what Markdown can't say. See [Template format](templating/template-format.md).
5. **Declare and embed fonts.** Fonts are `.ttf` files declared under `fonts:`, never read from the operating system. The standard fonts (Helvetica, Times, Courier) show WinAnsi characters only, and PDF/A and PDF/UA need an embedded font. See [Fonts](templating/template-format.md#fonts).
6. **Keep the output deterministic.** The same template, record, assets and settings give the same bytes, with a fixed creation date by default. Set `CreationDate` only when the PDF must carry the real date.
7. **Treat warnings as mistakes until shown otherwise.** A warning is text that parses but probably doesn't mean what it looks like, such as `---` under a line of text (a heading, not a divider). Apply a fix only when it says what you meant: no warning fix is marked safe.
8. **Let a person approve the pages.** Use `CheckAsync`, the layout report and the snapshot commands to find problems; a person decides what the document should look like.
9. **`RenderAsync` never closes the stream**, and writes nothing when rendering fails or is cancelled.

## Errors and their fixes

Every error is a `DocumentTemplateException` whose message names the template, the line and the record; `Line`, `Record`, `Errors` and, for a template that fails to parse, `Diagnostics` with their `Fixes` carry the same information. See [Errors](templating/library-usage.md#errors).

| Message (part) | Cause | Fix |
|---|---|---|
| `Field 'customer.vat' could not be resolved` | The record has no such field, and the data section doesn't declare it optional. | Add the field to the record, fix the name (the message suggests a close one), or declare it optional: `vat: string?`. |
| An unknown filter, or a filter on a value of the wrong type | `{{ total | currncy:EUR }}`, or `currency` on text. | Use a [filter](templating/template-format.md#formatting-values) that exists and suits the value; the diagnostic's safe fix corrects a misspelt name. |
| A character the standard font can't show | Text outside WinAnsi in Helvetica, Times or Courier. | Declare a TrueType font under `fonts:` and use it. |
| A standard font with a conformance level or `pdfua-1` | PDF/A and PDF/UA need every font embedded. | Declare a TrueType font and set `theme.fontName` to it. |
| `resolves outside the asset root` | An image path leaves the asset root (`..`, an absolute path). | Keep assets under the root, or choose a wider root with `DirectoryAssetProvider(root, baseDirectory)`. |
| A table row that doesn't fit on a page | One row is taller than the page. | Shorten the cell text or split the row. |
| `The template is empty.` | The body has no block. | Write the body below the front matter. |

Other exceptions: `ArgumentNullException` for a `null` argument, `OperationCanceledException` for a cancelled render, and the usual file errors from `Load`, `LoadAsync` and `FromResource`.
