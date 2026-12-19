## 1. Library

- [x] 1.1 SVG painter option for `data-line`/`data-path` attributes; test (`SvgPaintOptions.SourceAttributes`: `data-line` and `data-segments` = `[[offset, length, "data path"], ...]`; `SvgPreviewTests`)

## 2. SVG preview and source navigation

- [ ] 2.0 SVG painter option for shared `@font-face` rules; the live preview shows SVG pages updated in place (scroll kept); PDF tab and Download render on demand; standard-font note (`SvgPaintOptions.SharedFonts` with stable `np-` family names and `SvgFontFaceCache`; `DocumentTemplate.Preview` gives pages, layout report and checks from one layout)
- [ ] 2.1 Click to line, line to highlight in the preview (`preview.js`)
- [ ] 2.2 Events and checks panel with navigation
- [ ] 2.3 Pinned comments (draw box, capture lines and paths), in share links
- [ ] 2.4 "Copy for agent" and "Download review.json"
- [x] 2.5 `PlaygroundTests`: every sample renders in the SVG preview with the same page count and text per page as its PDF; comment round-trip through a share link

2.0 to 2.4 are implemented (commits c47e37f and the fix after it) and their .NET side is tested, but they stay open until
checked in a browser. Not verified in a browser: the Claude in Chrome extension's organization policy blocks `localhost`/`127.0.0.1`, so
the DOM behaviour of `preview.js` (in-place update and scroll, click to line, cursor highlight, drawing boxes,
clipboard and downloads) is covered only by the .NET tests of its data (pages, sources, comments, link, Markdown,
`review.json`) and a syntax check. Check it by hand on the published playground before relying on it.

## 3. Docs

- [x] 3.1 Playground page and `reviewing.md`, release notes (`docs/templating/playground.md`, "Using the playground")
