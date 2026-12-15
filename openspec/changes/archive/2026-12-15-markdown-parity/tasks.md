## 0. Decisions

- [x] 0.1 Owner: licence of the conformance data (CC-BY-SA 4.0 test data, not packed) and source of the HTML5 entity table

- Owner (2026-12-15): no user-facing migration guidance: there are no users yet. Removed syntax fails with a plain
  message naming what to write instead; 6.1 and 6.2 get no migration sections.

## 1. Parser and conformance

- [x] 1.1 Pin the CommonMark 0.31.2 examples and the GitHub pipe-table examples as test data, with their licence
- [x] 1.2 Placeholder layer: placeholders and escapes read first, as opaque tokens
- [x] 1.3 Block parser: containers (block quotes, list items), leaf blocks, directives at the top level and in `:::if`, pipe tables
- [x] 1.4 Inline parser: delimiter runs for emphasis, code spans, escapes, entities (HTML5 table), links and reference definitions, autolinks, raw HTML, line breaks
- [x] 1.5 Test-only HTML serializer; the conformance suite passes every example
- [x] 1.6 Compiler: syntax tree to blocks; errors for raw HTML, inline images and unsupported link schemes
  - Directives in the block parser (left out of 1.3) landed here: leaf directives keep their raw body, `:::if` holds
    blocks. `:::table` stays a raw (YAML) body until 4.2; lists, quotes, code, breaks, pipe tables and image
    paragraphs fail as "not supported yet" until phases 3 and 4. Links with a scheme from the data carry
    `SchemeFromData` for the check after binding (2.4).

## 2. Inline rendering

- [x] 2.1 Styled spans through binding (values as literal text) into the layout
  - The parser and compiler take an internal `commonMarkBody` switch until 2.5, so the binding is tested end to end.
  - The scheme check after binding (from 2.4) landed here, with the binding of link destinations.
  - A `{{` or `}}` left in the body after the placeholder layer is a malformed placeholder, as before (literal braces
    are `\{{`, `\}}` or entities for both braces).
- [x] 2.2 `TextLayouter` over styled spans: words across spans, per-face measurement, hard breaks, justification over runs
- [x] 2.3 Code font (`theme.codeFontName`, default Courier)
- [x] 2.4 Link annotations in the PDF writer (URI action, print flag, one per line); scheme check after binding; a linked PDF/A sample in the veraPDF job
  - Annotations, the accent colour and the scheme check (in 2.1) are done; URIs are percent-encoded to 7-bit ASCII and
    a bound destination is limited to 8,000 characters. The linked PDF/A sample is the typography example (a linked
    paragraph in all four variants; the Lato one is validated as PDF/A-3b), added with the wiring.
- [x] 2.5 Wire the parser into templates (phase 1 is internal until here); docs for inline Markdown in the same push
  - `:::paragraph` bodies are inline Markdown (the block parser gives the directive a paragraph child). The block
    parser stops at the `:::if` nesting limit itself; opening 100,000 nested blocks first took minutes.
  - Until phases 3 and 4, lists, quotes, code blocks, thematic breaks, image paragraphs and pipe tables fail as "not
    supported yet", and the docs say so.

## 3. Blocks

- [x] 3.1 Indented containers in the layout engine, split across pages; headings stay with the next block inside them
  - Blocks stay a flat list: each carries its containers (quotes, list items), outermost first, so validation, error
    lines and the walkers over `spec.Blocks` are unchanged. The layout gives each block a frame (left, width); a block
    whose containers leave less than 1 cm of width fails naming the block.
  - Lists, quotes and `:::if` count together toward the nesting limit of 64, checked in the block parser itself
    (100,000 nested `>` took minutes before failing) and in the compiler. `MdNode.Descendants` no longer recurses
    (deep nesting overflowed the stack).
- [x] 3.2 Lists: markers, ordered numbering column, nesting, tight and loose spacing
  - The bullet alternates with the nesting among all lists (an ordered list counts as a level). Markers are in the
    regular face at the base size, on the baseline of the item's first line, whatever block starts it. An item without
    content (or whose content binds to nothing) is an `EmptyItem` block: one line with the marker.
  - Tight: no space after a paragraph directly in an item, none between items. Loose: the paragraph gap between items.
    A list ends with the paragraph gap.
- [x] 3.3 Block quotes with the left rule on every page part
  - The rule runs from the top of the quote's first content to the bottom of its last on each page, not over the
    space after it.
- [x] 3.4 Code blocks: kept spaces, background, character breaks
  - At the body size, 0.15 cm padding, background `#F2F2F2`; tabs stop every 4 characters; the info string is
    ignored. `\r\n` and `\r` in bound values end a line. The final line break is dropped; an empty code block still shows its box. Placeholder values print
    literally and may add lines. Code blocks count as code for PDF/A (`theme.codeFontName` must be declared) and are
    checked against the code family for standard-font characters.
- [x] 3.5 Thematic breaks as dividers; setext headings; `![alt](path)` paragraphs as flow images
  - A thematic break spans its frame (a list item's or quote's width). `:::divider` stays until 5.1.
  - An image paragraph binds its destination like a `:::image` path (placeholders, `data:` URIs, the asset rules) and
    goes through the same per-record image checks; the alt text and the title are ignored. Setext headings were
    already parsed; they now have a rendering test.

- Open (older than this phase): a declared font without a glyph (a list marker as any body character) fails at
  render naming the font, the character and the record, but not the template line.

## 4. Tables

- [x] 4.1 Pipe tables to the table block: header, alignment, inline cells, static rows
  - Table blocks keep the cells' plain text (`Header`, `Rows`) next to their spans (`HeaderSpans`, `CellSpans`), as
    paragraphs keep `Text` next to `Spans`; the YAML table has no spans until it goes in 5.1. A row's lines share the
    largest line height over the faces it uses. Links in body cells are in the accent colour; in the header row they
    stay white (the header is filled with the accent colour).
  - An empty header cell and a table without rows fail at the table's line (the message names no `header=false`
    yet: 4.2 adds it). Columns share the width equally until `widths` (4.2).
- [x] 4.2 `:::table` around a pipe table: `rowsFrom` with one template row, `zebra`, `borders`, `header=false`, `widths`
  - The block parser parses a `:::table` body as blocks (with the document's link references); it must be exactly one
    pipe table. A body starting with `columns:` or `cells:` is still the YAML table until 5.1. A `:::` line in the body
    fails before the nested parse (each would nest one more parser).
  - Without `rowsFrom` the rows are static. With it, a table with more or fewer than one body row fails at the second
    row's line (or the table's). Header placeholders bind to the record; row placeholders to the item, then the record.
  - `widths` (cm, separated by spaces; `*` or a missing entry shares the rest) fails on more entries than columns and
    on a width that isn't a number greater than 0.
  - The empty-header-cell message and the message for a header cell that binds to empty name `header=false` (done
    from 4.1's open item).

## 5. Removal and migration

- [x] 5.1 `:::divider` and the YAML table body fail, naming what to write instead (no migration guide)
  - Both fail in the block parser at their line: `:::divider` names `---` (after a blank line, since `---` under a
    paragraph line is a setext heading); a YAML body names the pipe table and `widths`. The YAML table parser, its
    model (`MarkdownTableTemplate`) and the compiler's YAML and divider branches are removed.
- [x] 5.2 Migrate the examples, the playground samples, and the templates in tests and docs; review rendered PDFs for meaning changes
  - Done before 5.1, so every push stays green. Tables became pipe tables in `:::table` (`widths` for `widthCm`),
    `:::divider` became `---`. A test that needed an invalid column `align` (a pipe table can't hold one) now uses an
    image `width=0` as its record-independent block error.
  - Review: every example rendered at `v0.1.0-preview.4` and after the migration, compared word by word with PdfPig.
    The invoices have the same words at the same positions; the typography samples differ only by the linked
    paragraph that 2.4 added (one page more for Lato and Helvetica).

## 6. Docs and release

- [x] 6.1 `template-format.md` rewritten (CommonMark plus tables plus directives, rendering choices); library usage, `QUICKSTART.md`, examples
  - `template-format.md`: an overview with a complete template, then Markdown (with a table of how each construct
    renders), directives (with an overview table), formatting, fonts, rendering and validation (the Markdown rules
    added). The quick start and the playground's quote use bold text, a link and a pipe table; the feature lists of
    the site, the package README and the root README name the Markdown. `library-usage.md` holds no template syntax.
  - `DocsSnippetTests` parses every `md` snippet of the user docs, so a snippet can't keep removed syntax.
- [x] 6.2 A veraPDF sample with lists, code and links; release notes (no migration section)
  - `example/markdown/`: a release note with headings, emphasis, inline code, links (one from the data), a nested
    list, an ordered list with code blocks, a quote, a data-driven pipe table, a thematic break and the letterhead's
    SVG. Code is in JetBrains Mono 2.305 (SIL OFL 1.1, static TrueType, `example/fonts/JetBrainsMono` with its
    `OFL.txt`). CI validates it as PDF/A-2b with veraPDF; it is on the site, in `EXAMPLES.md` and a playground sample
    (rendered as PDF/A-2b and 3b in `PlaygroundTests`). The playground now embeds the fonts' OFL texts with them.
  - Not checked here: how the note looks. PdfPig confirms the words, fonts, positions and links; no rasteriser was
    available locally. Look at the site's PDF once.
  - Validated locally too, with the pinned veraPDF image run through `wslc`: all six PDF/A samples pass.
