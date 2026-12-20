## 1. Library

- [x] 1.1 SVG painter option for `data-line`/`data-path` attributes; test (`SvgPaintOptions.SourceAttributes`: `data-line` and `data-segments` = `[[offset, length, "data path"], ...]`; `SvgPreviewTests`)

## 2. SVG preview and source navigation

- [x] 2.0 SVG painter option for shared `@font-face` rules; the live preview shows SVG pages updated in place (scroll kept); PDF tab and Download render on demand; standard-font note (`SvgPaintOptions.SharedFonts` with stable `np-` family names and `SvgFontFaceCache`; `DocumentTemplate.Preview` gives pages, layout report and checks from one layout)
- [x] 2.1 Click to line, line to highlight in the preview (`preview.js`)
- [x] 2.2 Events and checks panel with navigation
- [x] 2.3 Pinned comments (draw box, capture lines and paths), in share links
- [x] 2.4 "Copy for agent" and "Download review.json" (owner supplied both; downloaded JSON matches the copied comment)
- [x] 2.5 `PlaygroundTests`: every sample renders in the SVG preview with the same page count and text per page as its PDF; comment round-trip through a share link

Checked by hand in Edge on Windows on the published playground (2026-12-19): in-place update with the scroll kept,
click to line, the PDF tab and Download, and "Copy for agent" work (2.0 done). The owner checked the rest on
2026-12-20: the cursor-line highlight (2.1), the events and checks panel (2.2), pinned comments with two clicks,
Escape and dragging, and the share-link round trip (2.3, F.1), and the preview latency (F.2). The comment badges'
numbers were drawn with the site theme's icon stroke; `app.css` now sets `stroke: none` on them
(`CommentBadge_DoesNotTakeTheThemesIconStroke`). The owner confirmed pinning works;
the earlier report that it was broken was mistaken. The Claude in Chrome extension can't reach `localhost` or the Pages site (organization policy), so these
checks are manual.

## Follow-ups

- [x] F.1 Two-click selection, Escape and dragging are implemented and covered by `preview.test.cjs`; verify them in a
  browser and check the share-link round trip (2.3). The owner supplied a matching `review.json` and copied comment.
- [x] F.2 Preview latency: reduced the fixed wait after typing from 400 ms to 150 ms. Measure the "N pages in X ms"
  status and re-check the perceived latency in the browser; investigate render time if it remains slow.
- [x] F.3 Fixed: the site theme's `svg { fill: none; stroke: currentColor; stroke-width: 2 }` outlined every glyph of the
  preview; `app.css` resets the sheet's paint (`PreviewSheet_ResetsTheThemesIconPaint`). Listed so the history is here.

Found while applying the other changes of this session (not part of this change; each needs its own fix or change):

- [x] F.4 Library bug: an empty value as the whole text of a `:::paragraph` is rejected ("blocks[n].text is required
  for paragraph blocks"); several examples record it in `*.known-cases.txt`.
  Fixed: such a paragraph draws nothing for that record, like a Markdown paragraph; a `:::paragraph` without text
  fails parsing. The examples' known cases now name the checks that catch the empty values.
- [x] F.5 `:::paragraph border=true padding=...` without a position validates but draws nothing; draw it or warn.
  Fixed: drawn in the flow at the full width, padded, framed on every page it spans.
- [x] F.6 Format gaps seen in the brand examples: one text font per document (no heading font), text always black,
  no letterhead repeated on later pages and no first-page-only header/footer, no centred headings or cells, no lists
  or paragraphs from data and no nested `rowsFrom`, no line breaks in table cells, `:::if` can't test a string.
  Fixed in the OpenSpec changes `extend-template-format` and `add-element-styles`: `theme.textColor`, element styles
  (heading font, colour, alignment and sizes per level), `pages=all|following`, `theme.firstPageHeaderText`/`firstPageFooterText`, `:::each`
  (with nested `rowsFrom`), `<br>` in cells, and string comparisons in conditions. Cells already align with the pipe
  table's `:-:` and `-:`.
- [x] F.7 Brand-file key completion (`CompleteBrand`) exists in the language service but no editor or MCP tool uses it.
  Fixed: the MCP `complete` tool uses it for `.yml`/`.yaml` files. The playground has no brand-file editor (brand
  files are assets there), so it has nothing to call it from.
- [x] F.8 `netpdf mcp` waits up to 30 s after stdin closes for requests that never get a response
  (`DrainingStreams`, a blocking read). Fixed: it tracks request ids (string or number only), settles them on a
  response or `notifications/cancelled`, and waits on a signal instead of polling; 30 s is only a safety net.
- [x] F.9 The playground download grew by about 2 MB with the brand examples' embedded fonts. Fixed: fonts (and their
  OFL licences) are served in `fonts/` and fetched on first use (`PlaygroundAssets.WithFontsAsync`); the app's
  assembly went from about 2.9 MB to 182 KB.
- [x] F.10 `template snapshot` doesn't report or clean up pages of records that left the data (only the current
  run's names are compared). Fixed: the approved folder belongs to one run; pages of other names are removed
  (`record: null`), deleted on approval (delta spec `page-snapshots`).

## 3. Docs

- [x] 3.1 Playground page and `reviewing.md`, release notes (`docs/templating/playground.md`, "Using the playground")
