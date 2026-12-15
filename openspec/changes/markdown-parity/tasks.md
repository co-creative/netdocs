## 0. Decisions

- [x] 0.1 Owner: licence of the conformance data (CC-BY-SA 4.0 test data, not packed) and source of the HTML5 entity table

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

- [ ] 3.1 Indented containers in the layout engine, split across pages; headings stay with the next block inside them
- [ ] 3.2 Lists: markers, ordered numbering column, nesting, tight and loose spacing
- [ ] 3.3 Block quotes with the left rule on every page part
- [ ] 3.4 Code blocks: kept spaces, background, character breaks
- [ ] 3.5 Thematic breaks as dividers; setext headings; `![alt](path)` paragraphs as flow images

## 4. Tables

- [ ] 4.1 Pipe tables to the table block: header, alignment, inline cells, static rows
- [ ] 4.2 `:::table` around a pipe table: `rowsFrom` with one template row, `zebra`, `borders`, `header=false`, `widths`

## 5. Removal and migration

- [ ] 5.1 `:::divider` and the YAML table body fail with migration hints
- [ ] 5.2 Migrate the examples, the playground samples, and the templates in tests and docs; review rendered PDFs for meaning changes

## 6. Docs and release

- [ ] 6.1 `template-format.md` rewritten (CommonMark plus tables plus directives, rendering choices, migration); library usage, `QUICKSTART.md`, examples
- [ ] 6.2 A veraPDF sample with lists, code and links; release notes with a migration section
