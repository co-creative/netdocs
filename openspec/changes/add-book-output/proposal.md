## Why

Issue #3: a book of about 25,000 words (12 chapters, 20 images, 300 source references), converted from the site
hoe-economie-werkt.be to Markdown, must render to a PDF for Leanpub or another self-publishing platform. A plain
document already works; a book also needs a trim size, notes, cross-references, a table of contents, bookmarks and
the fonts as they are distributed (`.otf`, `.woff2`).

## What Changes

- **Page size:** `page.size` also takes `A3`, `A5`, `A6`, `B5`, `Legal` and `Executive`; `page.widthCm` and
  `page.heightCm` set any size (both or neither).
- **Heading ids and internal links:** every heading gets an id, from its text (GitHub style) or written as
  `{#id}` at its end. `[text](#id)` links to the heading inside the PDF. A link to an id no heading has fails,
  naming the line.
- **Outline:** `outline: true` (or a number of levels, `outline: 2`) writes PDF bookmarks from the headings; the
  viewer opens with the outline shown.
- **Table of contents:** `:::toc levels=2` lists the headings after it, indented by level, each with its page number
  right-aligned and linked to the heading.
- **Footnotes:** `text[^1]` with `[^1]: note`, as in GitHub. A reference prints a superscript number, linked to its
  note; notes are numbered in the order of their first reference. They print where `:::footnotes` stands (all notes
  referenced since the previous one, so a chapter can end with its notes) and the rest at the end of the document,
  in a smaller size, as a numbered list.
- **Fonts:** a declared font may be OpenType with CFF outlines (`.otf`, embedded whole), WOFF (`.woff`) or WOFF2
  (`.woff2`), next to TrueType (`.ttf`). WOFF2 needs Brotli, which .NET lacks in the browser: in the playground a
  WOFF2 font fails with a message to convert it.
- Docs: a book is rendered with `[{}]` as its data (one empty record).

**PDF output of existing templates:** unchanged, byte for byte: none of the new objects (outline, destinations,
GoTo links) is written unless a template uses the feature.

**Non-goals** (the issue's nice-to-haves, for a later change): running headers with the chapter title, no header or
footer on chosen pages, facing pages, a line-height setting, rendering without `--data`. Footnotes at the bottom of
the page (the issue accepts notes per chapter or document); a back-link from a note to its reference; dot leaders in
the table of contents; subsetting CFF fonts; variable fonts and font collections.

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `markdown-templates`: heading ids, internal links, footnotes, `:::toc`, `:::footnotes`, page size and outline keys.
- `pdf-rendering`: page sizes, internal links, table of contents, footnote layout, OpenType and WOFF fonts.
- `pdf-writer`: the outline, GoTo destinations, CFF font embedding.

## Impact

- `Net.Code.Pdf.Templating`: Markdown parser (footnotes), body and document compilers, validator, layout (anchors,
  superscript, toc), PDF writer (outline, destinations, CFF), fonts (WOFF/WOFF2 decoding, CFF), language service
  (page sizes, font extensions, snippets), formatter.
- Docs (`template-format.md`, release notes), a new `example/book` with checks and snapshots.
- **Dependencies, cost, security:** none. WOFF2 uses `System.IO.Compression.BrotliDecoder` from the .NET runtime;
  WOFF uses `ZLibStream`.
