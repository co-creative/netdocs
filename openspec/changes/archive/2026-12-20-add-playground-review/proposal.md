## Why

The person in the loop sees the result as pages, but gives feedback as text: "the total is too close to the table",
"this name is cut off on page 2". The agent then has to find which template line that is. The engine knows where
every piece of text came from (`add-layout-report`) and can draw pages as SVG (`add-page-snapshots`). The playground
can join the two: click on the page to see its source, pin a comment to a region, and hand the agent comments that
already name the line, data path and page.

The live preview itself also gets faster. Today every keystroke rebuilds a PDF and reloads the browser's PDF viewer,
which flickers and loses the scroll position. SVG pages come from the same layout as the PDF, skip the PDF writer and
update in place, so they make a better live preview, and the same view carries the source navigation.

## What Changes

- **SVG live preview:** the preview shows the record's pages as SVG, drawn from the same layout as the PDF, updated
  in place (pages that didn't change are left alone; the scroll position is kept). Declared fonts are embedded once
  and shared by every page. When the template uses standard fonts, a note says their glyph shapes are approximate in
  the preview (positions and widths are exact).
- **PDF on demand:** a "PDF" tab renders the PDF and shows it in the browser's viewer; Download renders the PDF of the
  current template and data. Neither runs on every keystroke.
- **Source navigation in the preview:** hovering text highlights it; clicking it moves the template editor to its
  line and shows its data path. Selecting a line in the editor highlights what it produced on the pages. There is no
  separate review mode: the live preview is the review view.
- **Layout and check panel:** the layout events and check results of the current record, each one clickable to its
  page region and template line.
- **Pinned comments:** the user clicks two corners of a box on a page (or drags it) and writes a comment. Escape cancels
  a draft. A comment stores the page, the box, and
  the template lines and data paths of the content inside it. Comments stay in the share link.
- **Hand-off:** "Copy for agent" copies the comments as a short Markdown list (one comment per item with page, lines,
  data paths and the user's text); "Download review.json" saves them as JSON, the same shape the CLI and MCP tools can
  read later.

**CLI surface:** none. **Template format:** unchanged. **Non-breaking.**

**Non-goals:** multi-user review, accounts or storage on a server (the playground stays static on GitHub Pages);
comments inside the PDF as annotations; an agent running inside the playground; review in desktop PDF viewers.

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `playground`: "Live rendering in the browser" and "Download" change (SVG live preview, PDF on demand); added
  requirements for source navigation, the events and checks panel, pinned comments and the hand-off.

## Impact

- `Net.Code.Pdf.Templating`: the SVG painter gets an option to write `data-line` and `data-path` attributes on text
  (off for snapshots, so their diffs stay small), and a way to write the `@font-face` data once for all pages instead of
  per page (the snapshot pages stay self-contained).
- `Net.Code.Pdf.Playground`: SVG preview replacing the live PDF preview (Blazor plus `wwwroot/js/preview.js` for
  in-place page updates, hit testing and drawing boxes), a PDF tab and Download that render on demand,
  events/checks panel, comments in the share-link state, copy and download.
- Docs: `docs/playground.md` (or the existing playground page), `reviewing.md`, release notes.
- No new dependencies.

## Order

After `add-layout-report` and `add-page-snapshots`; shows check results once `add-template-checks` is applied.
