<!-- Generated from docs/REVIEWING.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# Reviewing changes

When a template changes, by your hand or an agent's, the question is what the documents look like now. Reading the
template diff doesn't answer it, and opening PDFs one by one and comparing them with memory is slow. `template
snapshot` shows what changed, page by page, and lets you approve it.

## How it works

Every page is rendered as an SVG file from the same layout as the PDF (see
[SVG pages](LIBRARY_USAGE.md#svg-pages)). Rendering is deterministic, so a page that didn't change has exactly the
same bytes as before. The approved pages live in a folder in your repository, one file per page
(`<name>.page-<n>.svg`), and `template snapshot` compares the current pages with them:

- **unchanged**: the same bytes as the approved page;
- **changed**: different bytes;
- **added**: no approved page of that name (a new record, or a record that got longer);
- **removed**: an approved page that the record no longer has.

## The workflow

1. Approve the current pages once, and commit them:

   ```text
   netpdf template snapshot --template invoice.md --data invoices.json --approved snapshots --name "{invoiceNo}" --approve
   ```

2. Change the template (or let an agent change it), then compare:

   ```text
   netpdf template snapshot --template invoice.md --data invoices.json --approved snapshots --name "{invoiceNo}"
   changed   INV-2026-001.page-1.svg
   changed   INV-2026-002.page-1.svg
   2 page(s): 0 unchanged, 2 changed, 0 added, 0 removed.
   Review: /home/me/invoices/snapshots/review.html
   ```

   The command returns 1 because something changed. It wrote the new pages next to the approved ones as
   `*.received.svg`, and a review page.

3. Open `review.html` in a browser. Per changed page it shows the approved and the received page side by side, and an
   overlay of the two in which identical parts are black and differences light up (click it to see one page on the
   other). It lists the [layout events](LAYOUT_REPORT.md) of each changed page (an overflow, a page break, a widow),
   and the added and removed pages. Unchanged pages are listed, folded. The page needs no network.

4. If the change is what you meant, approve it and commit the new pages with the template change:

   ```text
   netpdf template snapshot --template invoice.md --data invoices.json --approved snapshots --name "{invoiceNo}" --approve
   ```

   The approved folder then holds the new pages only, and the received pages and `review.html` are gone. If it isn't
   what you meant, change the template and compare again: each run replaces the received pages and the review page.

Because the approved pages are committed, an approval is a reviewed commit: the pull request shows the SVG change
next to the template change. Run the comparison in CI so that an unreviewed visual change fails the build; CI never
approves. This repository does that for its own [examples](https://co-creative.github.io/netdocs/EXAMPLES.md) (`tools/snapshot-examples.sh`).

## Good to know

- **Use the data that matters.** The snapshots show the records you give them: include the edge cases (a long name,
  an empty list, a document that takes two pages). `--cases` generates them from the template's data shape, one
  variation of your sample per record, each page named after its case (`invoice.many-items.page-2.svg`):

  ```text
  netpdf template snapshot --template invoice.md --data one-invoice.json --cases --approved snapshots/cases
  ```

  Give the cases their own folder. `template check --cases` finds the same records' layout problems without looking
  at a page; see [Template cases](CLI.md#template-cases).
- **One folder per template and data file.** The folder belongs to one run: the pages of a record that left the data
  are reported as removed and deleted on approval, so another run's pages in the same folder would be too.
- **Line endings.** The comparison is byte for byte. Make Git check the pages out unchanged on every OS, for example
  with `snapshots/** text eol=lf` in `.gitattributes`, and ignore the working files (`*.received.svg`, `review.html`).
- **Standard fonts are approximate.** The PDF standard fonts (Helvetica, Times, Courier) come without glyph data, so
  the SVG names a generic family (`sans-serif`, `serif`, `monospace`) and the browser draws its own font. Positions
  and line widths are exact, glyph shapes are not. Declared fonts are embedded and look exactly as in the PDF.
- **Not a pixel comparison.** The comparison is of the SVG, not of an image: a change that moves text by a hundredth
  of a point is a change. The PDF itself isn't compared; it is painted from the same layout.
- **Size.** Each page embeds the declared fonts it uses, subset to its characters: a typical page is 20 to 80 KB.
- **In the playground.** The [playground](https://co-creative.github.io/netdocs/PLAYGROUND.md) shows the same SVG pages as you type, with each text linked to
  its template line and data path, and lets you pin comments to a region of a page and hand them to an agent as a
  Markdown list or `review.json`.
