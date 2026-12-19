## 1. SVG painter

- [x] 1.1 `SvgPainter` over `LaidOutDocument`: text runs with `textLength`, lines, rectangles, links
- [x] 1.2 Declared fonts as subset `@font-face` data; standard fonts as generic families
- [x] 1.3 Images inline (PNG, JPEG as data URIs; SVG images inline after sanitising)
- [x] 1.4 Public `RenderSvgPagesAsync`; tests: text per page equals PdfPig's, determinism

## 2. Snapshot command

- [x] 2.1 `template snapshot`: naming, comparison states, `.received.svg`, exit codes
- [x] 2.2 `review.html`: side by side, overlay, added/removed, folded unchanged, layout events; offline
- [x] 2.3 `--approve`; tests with a `TempDirectory`

## 3. Examples, CI, docs

- [x] 3.1 Approved snapshots for each example; CI step runs `template snapshot` on them
- [ ] 3.2 Docs: `reviewing.md` (workflow, standard-font note), `CLI.md`, `docs/site.json`, release notes
