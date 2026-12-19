## 1. Library

- [x] 1.1 SVG painter option for `data-line`/`data-path` attributes; test (`SvgPaintOptions.SourceAttributes`: `data-line` and `data-segments` = `[[offset, length, "data path"], ...]`; `SvgPreviewTests`)

## 2. SVG preview and source navigation

- [x] 2.0 SVG painter option for shared `@font-face` rules; the live preview shows SVG pages updated in place (scroll kept); PDF tab and Download render on demand; standard-font note (`SvgPaintOptions.SharedFonts` with stable `np-` family names and `SvgFontFaceCache`; `DocumentTemplate.Preview` gives pages, layout report and checks from one layout)
- [ ] 2.1 Click to line, line to highlight in the preview (`preview.js`)
- [ ] 2.2 Events and checks panel with navigation
- [ ] 2.3 Pinned comments (draw box, capture lines and paths), in share links
- [ ] 2.4 "Copy for agent" and "Download review.json"
- [x] 2.5 `PlaygroundTests`: every sample renders in the SVG preview with the same page count and text per page as its PDF; comment round-trip through a share link

Checked by hand in Edge on Windows on the published playground (2026-12-19): in-place update with the scroll kept,
click to line, the PDF tab and Download, and "Copy for agent" work (2.0 done). Still to check: the cursor-line
highlight (2.1), the events and checks panel (2.2), "Download review.json" (2.4). Pinning comments is broken (2.3, see
follow-ups). The Claude in Chrome extension can't reach `localhost` or the Pages site (organization policy), so these
checks are manual.

## Follow-ups

- [ ] F.1 Pinning comments doesn't work in Edge (it did once, before `fix(playground): reset the theme's icon stroke`,
  which only changes paint, so probably unrelated). Find out which step fails (does "Commenting…" show, does the
  dashed box appear while dragging, does the Pin form open, console errors), fix it, then re-check 2.3 and the
  `review.json` download.
- [ ] F.2 Preview latency is about 1 s after an edit: a fixed 400 ms wait (`Task.Delay(400)` in `App.razor`) plus the
  render in interpreted WebAssembly. Read the "N pages in X ms" status first; then shorten the wait (about 150 ms) if a
  render stays well under it, and consider `RunAOTCompilation` for the playground (needs the `wasm-tools` workload in
  `pages.yml`; larger download, slower build), or skip checks while typing.
- [ ] F.3 Fixed: the site theme's `svg { fill: none; stroke: currentColor; stroke-width: 2 }` outlined every glyph of the
  preview; `app.css` resets the sheet's paint (`PreviewSheet_ResetsTheThemesIconPaint`). Listed so the history is here.

Found while applying the other changes of this session (not part of this change; each needs its own fix or change):

- [ ] F.4 Library bug: an empty value as the whole text of a `:::paragraph` is rejected ("blocks[n].text is required
  for paragraph blocks"); several examples record it in `*.known-cases.txt`.
- [ ] F.5 `:::paragraph border=true padding=...` without a position validates but draws nothing; draw it or warn.
- [ ] F.6 Format gaps seen in the brand examples: one text font per document (no heading font), text always black,
  no letterhead repeated on later pages and no first-page-only header/footer, no centred headings or cells, no lists
  or paragraphs from data and no nested `rowsFrom`, no line breaks in table cells, `:::if` can't test a string.
- [ ] F.7 Brand-file key completion (`CompleteBrand`) exists in the language service but no editor or MCP tool uses it.
- [ ] F.8 `netpdf mcp` waits up to 30 s after stdin closes for requests that never get a response
  (`DrainingStreams`, a blocking read).
- [ ] F.9 The playground download grew by about 2 MB with the brand examples' embedded fonts.
- [ ] F.10 `template snapshot` doesn't report or clean up pages of records that left the data (only the current
  run's names are compared).

## 3. Docs

- [x] 3.1 Playground page and `reviewing.md`, release notes (`docs/templating/playground.md`, "Using the playground")
