## Why

The person in the loop sees the result as pages, but gives feedback as text: "the total is too close to the table",
"this name is cut off on page 2". The agent then has to find which template line that is. The engine knows where
every piece of text came from (`add-layout-report`) and can draw pages as SVG (`add-page-snapshots`). The playground
can join the two: click on the page to see its source, pin a comment to a region, and hand the agent comments that
already name the line, data path and page.

## What Changes

- **Review mode in the playground:** next to the PDF preview, a page view drawn from the SVG pages. Hovering text
  highlights it; clicking it moves the template editor to its line and shows its data path. Selecting a line in the
  editor highlights what it produced on the pages.
- **Layout and check panel:** the layout events and check results of the current record, each one clickable to its
  page region and template line.
- **Pinned comments:** the user drags a box on a page and writes a comment. A comment stores the page, the box, and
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

- `playground`: review mode (source navigation, events and checks panel, pinned comments, hand-off). Existing
  requirements are unchanged; this adds requirements.

## Impact

- `Net.Code.Pdf.Templating`: the SVG painter gets an option to write `data-line` and `data-path` attributes on text
  (off for snapshots, so their diffs stay small).
- `Net.Code.Pdf.Playground`: review view (Blazor plus `wwwroot/js/review.js` for hit testing and drawing boxes),
  events/checks panel, comments in the share-link state, copy and download.
- Docs: `docs/playground.md` (or the existing playground page), `reviewing.md`, release notes.
- No new dependencies.

## Order

After `add-layout-report` and `add-page-snapshots`; shows check results once `add-template-checks` is applied.
