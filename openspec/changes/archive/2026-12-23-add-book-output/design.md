## Context

The pipeline is Markdown → template nodes (`MarkdownBodyCompiler`) → bound blocks per record
(`MarkdownTemplateDocumentCompiler`) → layout blocks → laid-out pages (`LayoutEngine`, one pass) → PDF
(`PdfPainter`, one pass). Page numbers are known only after layout; the footer's `{pages}` is filled in
`Finish()`. Existing output must stay byte for byte the same.

## Decisions

### Heading ids are given to bound blocks
A heading's text may hold placeholders, so ids are computed after binding, in document order: an explicit `{#id}`
(letters, digits, `-`, `_`, `.`, `:`; stripped from the text at compile time), else GitHub's rule: lower case, keep
letters, digits, `-`, `_` and spaces, spaces become `-`; an empty result becomes `section`. A repeated generated id
gets `-1`, `-2`, ...; two equal explicit ids fail. A link whose destination starts with `#` is internal; after
binding every internal link must name an id, else a `DocumentTemplateException` naming the link's line (and the
record). This is a bind-time check, so `template validate` with data and `render` find it.

### Destinations are laid-out items
Layout records an anchor `(Id, Page, X, Top)` where a block with an id (a heading, a note) places its first line,
so it moves with a heading that is pushed to the next page. Anchors are a list on the laid-out document, not page
items, so no consumer of items has to skip them. `LinkItem` with `#id` becomes a link annotation with a
`/Dest [page /XYZ x y null]`.

The painter allocates all page objects first only when the document has an internal link or an outline (a
destination names a page that may come later). Every heading has an anchor, so allocating for anchors alone would
change the bytes of every document with headings; without internal links and outline the object order, and so the
bytes, are as before.

### The outline and the table of contents use the heading list
The laid-out document carries the headings (level, text, id). The outline nests them by level (a level skip nests
under the nearest shallower item), titles as PDF text strings (UTF-16BE for non-ASCII), all items open, and the
catalog's `/PageMode /UseOutlines`. Opt-in with `outline: true` (all levels) or `outline: n`.

`:::toc levels=n` (default 3) becomes a block holding the headings bound after it, levels 1..n. Each entry is a
line in the body style, indented 0.5 cm per level below 1, the title wrapped in the width minus a number column
(the width of the widest page number, 5 digits), the page number right-aligned on the entry's last line, the whole
entry linked to the heading. The page numbers are written in `Finish()`, once every heading's page is known, as
`{pages}` is: one layout pass, as the toc's height never depends on its numbers.

### Footnotes are endnotes per `:::footnotes`
The block parser reads `[^label]: text` (continuation lines indented by at least one space, or lazy paragraph
lines) as a definition before link reference definitions; the inline parser reads `[^label]` as a reference when a
definition with that label exists (case-insensitive, as GitHub). Without a definition it stays text, as in
CommonMark. A definition without references prints nothing, as on GitHub.

At compile time a reference becomes a superscript span with the note's number (first-reference order), linked to
`#fn-N`. Notes print as a tight numbered list in the `list` style, each item anchoring `fn-N`, at each `:::footnotes`
directive (the notes referenced since the previous one) and at the end of the document (the rest), after a divider.
A note is one paragraph and holds no reference. (A `footnote` style of its own, smaller than the body, is left for
later: it needs a new style key.) A note's text is inline Markdown (links, emphasis).

Bottom-of-page notes need layout to reserve space below the body while placing lines, splitting long notes across
pages: a later change.

Superscript is a property of a styled span: measured and drawn at 0.65 × the size, the baseline raised by 0.35 ×
the size.

### Fonts: decode containers, embed CFF whole
`FontRegistry` reads the file's signature: `wOFF` is unpacked (zlib per table, `ZLibStream`), `wOF2` is unpacked
(one Brotli stream, `BrotliDecoder`, and the `glyf`/`loca` and `hmtx` transforms reversed) to a plain sfnt; then
`OTTO` (CFF) or TrueType. The validator accepts the extensions `.ttf`, `.otf`, `.woff` and `.woff2` (completion offers
them); the content decides how the file is read.

A CFF face keeps the metrics path (`cmap`, `hmtx`, `head`, `hhea`, `OS/2`), and is embedded as a CIDFontType0
descendant of the Type 0 font, Identity-H, the whole OpenType file as `FontFile3 /Subtype /OpenType` (PDF 1.6),
CIDs equal to glyph ids (the CFF is name-keyed; a CID-keyed CFF maps CIDs through its charset, which for the
Identity mapping must equal GIDs, so CID-keyed fonts are rejected for now). Not subset: Inter's regular face is
about 300 KB. In the review page (SVG) a CFF face is embedded whole too.

`BrotliDecoder` is unsupported in the browser: there, a WOFF2 font fails with "convert it to .ttf, .otf or .woff".
A CID-keyed CFF font (its Top DICT has `ROS`) fails validation: use the `.ttf` version.

### Page size
Named sizes in mm (ISO 216: A3 297×420, A4, A5 148×210, A6 105×148, B5 176×250; Letter, Legal 8.5×14 in, Executive
7.25×10.5 in), case-insensitive. `page.widthCm`/`page.heightCm` (both, positive, at least 5 cm and at most 200 cm)
win over `page.size`. Brand files carry them like `page.size`.

## Risks

- Whole CFF embedding makes files larger; acceptable for books, documented.
- `/OpenType` FontFile3 requires PDF 1.6; the writer's header version is checked and raised if needed.
- veraPDF judges GoTo links and outlines under PDF/A-2b; checked locally with the pinned image if Docker is there,
  else by `conformance.yml` after the push.
