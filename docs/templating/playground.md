# Playground

The [playground](https://co-creative.github.io/netdocs/playground/) runs the library in your browser: edit a template and its JSON data on the left,
see the pages on the right. Nothing is sent to a server.

## The preview

The **Pages** tab shows the record's pages as SVG, drawn from the same layout as the PDF: line breaks, page breaks
and positions are the same. It renders again a moment after you stop typing, replaces only the pages that changed
and keeps your scroll position. While the text has an error, the message names the line and the last pages that
rendered stay, dimmed.

Declared fonts are the same glyphs as in the PDF, loaded once for all pages. The PDF standard fonts (Helvetica,
Times, Courier) have no glyph data, so the preview draws them with a font of your browser and shows a note: glyph
shapes are approximate, positions and widths are exact.

The **PDF** tab renders the PDF when you open it and shows it in the browser's viewer. When you edit the text while
it is open, it says the PDF is out of date and offers to render it again; it isn't rendered on every edit.
**Download PDF** renders the PDF of the template and data the preview shows and saves it.

## From the page to the source and back

- **Click a text** on a page: the template editor moves to the line it came from and, for a placeholder, to the
  placeholder of its data path (for a table row, the cell's `{{ description }}`). The line under the preview shows the
  page, template line and data path, such as `Page 1 · template line 59 · data customer.name`.
- **Move the cursor** in the template: everything the block on that line produced is highlighted on every page; on
  any line of a table, all its rows.

Each text in the preview carries its template line (`data-line`) and the placeholder ranges with their data paths
(`data-segments`, a JSON array of `[offset, length, "data path"]`). They are only written for the preview: the
approved snapshots of [Reviewing changes](reviewing.md) stay without them.

## Layout and checks

Under the preview, **Layout and checks** lists the record's [layout events](layout-report.md) (`OVERFLOW`,
`PAGE_BREAK`, `HEADER_REPEATED`, `WIDOW`, `ORPHAN`) and, when the template has `checks:`, the failed checks. Click an
item to scroll to its box on its page and move the editor to its line. The preview, the events and the checks come
from one layout.

## Comments for an agent

Click **Comment**, then click two corners of a box on a page (or drag a box). Press Escape to cancel. Write what is wrong and pin it. A comment keeps the page, the box in
points, the template lines and data paths of the texts the box touches, and your text, so it still points at the right
place after you keep editing. Comments are numbered on the pages and listed under the preview; **Copy link** keeps
them with the template and data.

To hand them to an agent:

- **Copy for agent** copies a Markdown list, one item per comment:

  ```markdown
  - Page 2, template lines 66, 72, data paths `items[3].description`, `totals[0].amount`: The total is too close to the table
  - Page 1, template line 59, data path `customer.name`: Name is cut off
  ```

- **Download review.json** saves the same fields as JSON:

  ```json
  {
    "reviewVersion": 1,
    "template": "template.md",
    "sample": "invoice",
    "record": 1,
    "comments": [
      {
        "page": 2,
        "box": { "x": 56.7, "y": 120.25, "width": 300, "height": 40.5 },
        "lines": [66, 72],
        "dataPaths": ["items[3].description", "totals[0].amount"],
        "text": "The total is too close to the table"
      }
    ]
  }
  ```

  `sample` is `null` when you edited the sample; `record` counts from 1.

  Save it in the folder an agent's [`netpdf mcp`](../agents.md) server reads, with the template, and ask the agent to
  work through it: its `review` tool returns each comment with the text of its template lines. The file doesn't hold
  the template, so hand over the template you reviewed (**Copy link** keeps both).
