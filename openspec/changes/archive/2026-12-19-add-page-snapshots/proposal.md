## Why

Checks (`add-template-checks`) catch what can be stated. The rest, whether the document *looks* right, still needs
a person. Today that person opens PDFs one by one and compares them with memory. When an agent changes a template,
the person should see **what changed**, page by page, and approve it, without reading the template diff.

Rendering is byte-deterministic, so "nothing changed" is exact. What's missing is a page format that is easy to diff
and view without a PDF rasteriser (we accept no native dependencies), and a command that compares with approved pages.

## What Changes

- **SVG pages:** the library writes each laid-out page as a self-contained SVG: text as `<text>` with exact
  positions, declared fonts embedded as subset `@font-face` data, images inline, lines and rectangles as shapes.
  Built from the same `LaidOutDocument` as the PDF.
- **Snapshots:** `template snapshot --template <t> --data <d> --approved <dir>` renders every record's pages as SVG
  and compares them with the approved ones in `<dir>` (`<name>.page-<n>.svg`). It writes the new ones next to them as
  `*.received.svg` and an HTML review page (`review.html`): per changed page, approved and received side by side and
  an overlay that shows differences; unchanged pages are listed but folded. Exit code 0 when nothing changed, 1 when
  anything changed, was added or removed.
- **Approve:** `template snapshot ... --approve` replaces the approved pages with the received ones (and removes
  approved pages that are gone). It is the only command that writes into the approved folder.
- **Library:** `DocumentTemplate.RenderSvgPagesAsync(record, ...)` returns the pages as SVG strings.

- **Output safety:** `snapshot` writes only `*.received.svg` and `review.html`, both its own working files, which it
  replaces on every run without `--force`; it never touches an approved page without `--approve`. `--approve`
  replaces and deletes approved pages: that is its purpose, so it needs no `--force`. Both are all or nothing.

**CLI surface:** one new command. **Template format:** unchanged. **Non-breaking.** Results (one line per page that is
not unchanged, then a summary) go to stdout; errors that stop the command go to stderr.

**Non-goals:** pixel-level comparison or raster images (no rasteriser); SVG as a general output format with its own
guarantees (it is a review format; the PDF stays the product); rendering standard-font glyphs exactly (no glyph data
for the standard fonts; see design); a hosted review service.

## Capabilities

### New Capabilities

- `page-snapshots`: SVG pages from the layout, snapshot comparison with approved pages, the review page and approval.

### Modified Capabilities

- `output-safety`: an exception to "No overwrite without force" for a command's own working files and for approval.

## Impact

- `Net.Code.Pdf.Templating`: `Rendering/Svg/SvgPainter` next to `PdfPainter`; the TrueType subsetter reused for
  `@font-face` data; public `RenderSvgPagesAsync`.
- `Net.Code.Pdf`: `template snapshot` (compare, review page, `--approve`); the review page is a static HTML file with
  inline CSS and a few lines of script, no external resources.
- Examples: approved snapshots for each example under `example/<name>/snapshots/`; CI runs `template snapshot` on
  them, so an unreviewed visual change fails the build.
- Docs: `CLI.md`, a page `docs/templating/reviewing.md`, release notes.
- No new dependencies.

## Order

After `add-layout-report` (it uses the same laid-out pages; the review page shows the layout events). Before
`add-playground-review`.
