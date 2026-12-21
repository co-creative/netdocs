# Quick start

Render a quote from a template and a .NET object.

## 1. Write a template

`templates/quote.md`:

```md
---
documentTitle: "Quote {{ number }}"
culture: en-GB
theme:
  fontName: Helvetica
  pageNumberText: "Page {page} of {pages}"
---

# Quote {{ number }}

Date: {{ date | date:d MMMM yyyy }}

Thank you for your request. **Prices exclude VAT.**

:::table rowsFrom=lines
| Description | Amount |
|-------------|-------:|
| {{ description }} | {{ amount | currency:EUR }} |
:::

Valid for 30 days. Questions? Write to <sales@example.com>.
```

The front matter sets the document. The body is Markdown: a heading, paragraphs with bold text and a link, and a pipe
table; `:::table rowsFrom=lines` repeats its row for every item in `lines`. Placeholders (`{{ ... }}`) look up fields of the record, case-insensitively. [Try this template in
the playground](https://co-creative.github.io/netdocs/playground/?sample=quote): change it and watch the pages follow.

## 2. Render it

```csharp
using Net.Code.Pdf.Templating;

var template = DocumentTemplate.Load("templates/quote.md");

byte[] pdf = template.Render(new
{
    Number = "Q-1",
    Date = "2026-02-10",
    Lines = new[]
    {
        new { Description = "Consultancy", Amount = 1234.5m },
        new { Description = "Travel", Amount = 80m },
    },
});

File.WriteAllBytes("quote.pdf", pdf);
```

Load the template once and keep it: a parsed template is immutable and thread-safe, so a web application can render
from many requests at the same time. To write to a stream, use `RenderAsync`, which doesn't close the stream.

## 3. Or render it with the CLI

The CLI reads its data from a JSON file holding an array of records; one record gives one file. `quote.json`:

```json
[
  {
    "number": "Q-1",
    "date": "2026-02-10",
    "lines": [
      { "description": "Consultancy", "amount": 1234.5 },
      { "description": "Travel", "amount": 80 }
    ]
  }
]
```

```shell
netpdf template render --template templates/quote.md --data quote.json --output quote.pdf
```

The CLI isn't published as a package yet: `netpdf` here stands for `dotnet run --project Net.Code.Pdf --` in a
clone of the repository (see [install](INSTALL.md#the-command-line-tool)).

## Next

- Add your own font: [fonts](templating/template-format.md#fonts).
- Archive as PDF/A-3b with an XML attachment: [archiving and
  attachments](templating/library-usage.md#archiving-and-attachments).
- See complete templates in the [examples](EXAMPLES.md).
