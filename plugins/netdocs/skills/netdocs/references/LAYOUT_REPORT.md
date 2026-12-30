<!-- Generated from docs/LAYOUT_REPORT.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# Layout report

A layout report describes the laid-out pages of one record: per page, the blocks with their kind, box, template line,
data paths and text, and the layout events (a word broken because it didn't fit, page breaks, a repeated table
header, a widow or an orphan). Read it instead of looking at the PDF: an agent can check it, and a person finds the
template line and the data field behind a problem without searching.

The report is built from the same layout that is painted, so its pages, boxes and text are those of the PDF. It is
never embedded in the PDF: asking for it doesn't change the PDF's bytes.

## Getting a report

From the library ([Library usage](LIBRARY_USAGE.md#layout-report)):

```csharp
LayoutReport report = await template.LayoutAsync(record);               // no PDF is written
string json = report.ToJson();

RenderedDocument rendered = template.RenderDocument(record, new RenderSettings { IncludeLayoutReport = true });
byte[] pdf = rendered.Pdf;                                               // the same bytes as Render(record)
LayoutReport? sameReport = rendered.LayoutReport;
```

From the command line ([The netpdf command](CLI.md#template-layout)):

```text
netpdf template render --template invoice.md --data one.json --output invoice.pdf --report invoice.layout.json
netpdf template layout --template invoice.md --data invoices.json --record 2 > invoice-2.layout.json
```

## Format

The JSON uses camelCase names, a fixed order of properties and items, and numbers in points rounded to two decimals,
with `\n` line ends. The same template, data and assets give the same bytes on every OS and in the browser.
`reportVersion` rises with every breaking change of this format; new properties may be added without one.

```json
{
  "reportVersion": 1,
  "template": "invoice.md",
  "record": null,
  "pageSize": { "width": 595.28, "height": 841.89 },
  "pages": [
    {
      "number": 1,
      "blocks": [
        {
          "kind": "paragraph",
          "line": 12,
          "box": { "x": 51.02, "y": 164.75, "width": 493.23, "height": 12 },
          "text": "Dear Alice,",
          "dataPaths": [ "customer.name" ],
          "runs": [
            {
              "text": "Dear Alice,",
              "box": { "x": 51.02, "y": 164.75, "width": 52.8, "height": 12 },
              "fontSize": 10,
              "bold": false,
              "italic": false,
              "code": false,
              "segments": [ { "offset": 5, "length": 5, "dataPath": "customer.name" } ]
            }
          ]
        }
      ]
    }
  ],
  "events": []
}
```

The real file is indented one property per line.

### Top level

| Property | Meaning |
| --- | --- |
| `reportVersion` | The version of this format: `1`. |
| `template` | The template's file name (without its folder, so the report doesn't depend on where it lies). |
| `record` | The record's identifier (`RenderSettings.RecordId`), or `null`. |
| `pageSize` | `width` and `height` of every page, in points. |
| `pages` | The pages in order. |
| `events` | The layout events in the order layout met them. |

### Pages and blocks

A page has its `number` (from 1) and its `blocks` in reading order: the body first, then the header and the footer
band. A block that continues on the next page appears on both pages, each part with its own box and text.

| Property | Meaning |
| --- | --- |
| `kind` | `heading`, `paragraph`, `listItem`, `quote`, `code`, `table`, `tableRow`, `image`, `caption` (of an image), `divider`, `header`, `footer`, `footnote` (a note at the bottom of a page, `page.footnotes`) or `tableOfContents` (a [`:::toc`](TEMPLATE_FORMAT.md#table-of-contents); its text holds the entries). Endnotes are a `divider` and `listItem`s. |
| `line` | The template line the block comes from, counted from the top of the file (front matter included), as in error messages; `null` for `header` and `footer`. |
| `row` | Only on `tableRow`: the body row, counted from 0, or `null` for the header row. |
| `box` | The block's part on this page: `x`, `y` (the top-left corner, from the top-left corner of the page, y downwards), `width` and `height`, in points. |
| `text` | The text of its runs: runs that continue each other are joined as they are, a run further along the same line after a space, each new line after `\n`. |
| `dataPaths` | The distinct data paths its content came from, in order (for an image: the paths in its image path). |
| `runs` | The text as written in the PDF. |

Kinds:

- A paragraph directly in a list item is a `listItem` (its marker, `•` or `1.`, is its first run); an empty list item
  is one too. A paragraph directly in a block quote is a `quote`. A heading or a code block in a list or quote keeps
  its own kind.
- A table appears as a `table` block per page part (its box covers its rows on that page, it has no runs), followed by
  a `tableRow` block per row. The header row comes first, again on every page the table continues on.
- A positioned `:::paragraph` is a `paragraph` whose box is its frame.
- Spacers and page breaks have no block.

### Runs and segments

A run is text written on one baseline in one face. Its `box` gives its start and width and the top and height of its
line; `fontSize`, `bold`, `italic` and `code` give the face.

`segments` are the ranges of the run's text that a placeholder produced, each with the `dataPath` it was bound from.
`offset` and `length` count UTF-16 code units of the run's `text`. Fixed template text is outside every segment.
Runs are never split for segments: `Dear {{ customer.name }},` is one run `Dear Alice,` with one segment.

Data paths use the record's own JSON names, `.` between members and `[n]` for array indexes, resolved for the record:
the third row of `:::table rowsFrom=lines` gives `lines[2].description`. A placeholder in a row that reads the
record (`{{ record.title }}`, or a field the row's item doesn't have) gives the record's path (`title`). A value
broken over lines gives each line its part; the hyphen added where a word breaks is outside the
segment. Two placeholders with the same path right next to each other give one segment.

### Events

| Property | Meaning |
| --- | --- |
| `type` | One of the types below. |
| `page` | The page it happened on (for `PAGE_BREAK`: the page that starts). |
| `line` | The template line of the block concerned, or `null`. |
| `box` | The box concerned, or `null`. |
| `dataPath` | The data path of the content concerned, when it came from a placeholder; else `null`. |
| `cause` | Only on `PAGE_BREAK`: `content`, `explicit` or `keepWithNext`. |
| `message` | What happened, in words, for people. |

Types:

- `OVERFLOW`: content wider or taller than its box. A word broken because it didn't fit its line or table column
  (one event per word, with the line's box, or the cell's box in a table); a line with a glyph wider than the
  line; text taller than the `height` of its `:::paragraph` frame; a positioned frame or image that reaches past the
  edge of the page. A code block wrapping a long line at a character is how code blocks work, not an overflow, and
  a flow image wider than the text is scaled down, not overflowing.
- `PAGE_BREAK`: a page ended. `content`: the next line, row, image or block didn't fit. `explicit`: a
  `:::pageBreak`. `keepWithNext`: a heading, or another block that [stays with the next](TEMPLATE_FORMAT.md#page-breaks),
  would have fit but moved to stay with the start of the block after it.
- `HEADER_REPEATED`: a table's header row is repeated at the top of a page; `box` is the repeated row.
- `ORPHAN`: the first line of a paragraph of several lines is alone at the bottom of a page; `box` is that line. The layout
  avoids it, and a widow, unless a page has no room for two lines.
- `WIDOW`: the last line of a paragraph of several lines is alone at the top of a page; `box` is that line.

Events describe what layout did; they don't change it, and they don't fail a render. The examples have no `OVERFLOW`.
