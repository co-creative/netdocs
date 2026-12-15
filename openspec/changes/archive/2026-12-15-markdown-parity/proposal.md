## Why

The template format is "Markdown", but only two Markdown constructs work: ATX headings (`#`) and paragraphs.
Everything else prints literally. `**bold**` shows its asterisks, a `- item` list is a line of text, and
`[a link](https://…)` stays in brackets. Template authors expect Markdown to behave as it does everywhere else.
Our own syntax also duplicates Markdown where Markdown has a construct: `:::divider` for a thematic break, and a
YAML body for tables.

The library is in preview with no users yet, so the format can change without a compatibility layer.

## What Changes

The template body becomes **CommonMark 0.31.2, plus GitHub pipe tables, plus our directives** for what Markdown
can't express (data binding, positioning, page flow, conditions).

- **CommonMark parity.** The body is parsed as the CommonMark specification says, checked by its 652 examples.
  Every construct is then rendered or fails validation with a clear message. Nothing is silently dropped.
  - Rendered inline content: emphasis and strong emphasis, code spans, backslash escapes, entity and numeric
    character references, links and autolinks (clickable in the PDF), and hard and soft line breaks.
  - Rendered blocks: ATX and setext headings, paragraphs, thematic breaks, block quotes, bullet and ordered lists
    (nested, tight or loose, with a start number), fenced and indented code blocks, and images (`![alt](path)`,
    alone in a paragraph).
  - Rejected with a clear error: raw HTML (blocks and inline), images inside running text, and links to anything
    other than `http:`, `https:` or `mailto:` (for example `#anchors` or relative paths).
- **Placeholders come first.** `{{ … }}` and the existing `\{{`, `\}}` and `\\` escapes are read before Markdown,
  everywhere, code spans and code blocks included. Values from the record are never parsed as Markdown.
  `**{{ name }}**` is bold, but a `*` in a value prints as `*`.
- **Tables are GitHub pipe tables.** A pipe table alone is a static table; its cells may hold placeholders and
  inline Markdown, and the delimiter row sets each column's alignment. Wrapped in `:::table`, the directive adds
  what pipes can't express: `rowsFrom` (the single body row becomes the row template, repeated per item), `zebra`,
  `borders`, `header=false` and `widths`.
- **Directives only where Markdown has no equivalent.** `:::paragraph`, `:::image` (sized or positioned images),
  `:::spacer`, `:::pageBreak`, `:::if` and `:::table` stay. Directives are recognised at the top level and inside
  `:::if`; anywhere else, a directive line fails parsing.
- **BREAKING:**
  - The YAML table body (`columns:` and `cells:`) is replaced by pipe syntax.
  - `:::divider` is removed in favour of `---`, `***` or `___`.
  - Text that is literal today can take on a Markdown meaning: `*`, `_`, `` ` ``, `[`, `<`, `&` and `\`, and
    lines starting with `-`, `+`, `*`, `1.` or `>`, or indented four spaces. A line of `---` under a paragraph line
    makes that line a heading.
  - Removed syntax fails parsing with a message saying what to write instead.
  - The CLI's commands and options don't change.

Non-goals:
- GitHub extensions other than tables: strikethrough, task lists, extended autolinks, footnotes.
- Attribute syntax such as `{width=3}`.
- Images inside running text.
- Rendering HTML.
- Links within the document (`#anchors`).
- Syntax highlighting.
- Tagged PDF and accessibility structure (alt text).
- Markdown in record values.

## Capabilities

### New Capabilities

- `markdown-templates`: the template body syntax. It covers CommonMark conformance, the placeholder layer, the
  directives and where they may appear, pipe tables, and what fails validation (raw HTML, links and images that
  can't be rendered, removed syntax).

### Modified Capabilities

- `pdf-rendering`:
  - text layout with mixed styles within a line (bold, italic, code, links) and hard line breaks;
  - new requirements for lists, block quotes, code blocks, thematic breaks and links;
  - tables built from pipe syntax.
- `template-formatting`: the table header and border options move to the `:::table` directive around a pipe table.

## Impact

- **`Net.Code.Pdf.Templating`:**
  - a new CommonMark parser, own code with no package dependency, as with the PDF writer and the font subsetter;
  - the compiler from the syntax tree to blocks;
  - in the layout engine: styled inline runs, forced breaks, indented containers that split across pages, list
    markers and code blocks;
  - in the PDF writer: link annotations with URI actions;
  - an HTML5 entity table bundled as data.
- **PDF/A:** link annotations are allowed in PDF/A-2b and 3b (print flag set, no JavaScript). The veraPDF job gets
  a sample with lists, code and links.
- **Every template in the repository is migrated:** the examples, the playground samples, and the templates in
  tests and docs. Rendered output changes, so the byte-determinism tests get new expected PDFs.
- **Tests:** a CommonMark conformance suite, which runs the specification's examples through a test-only HTML
  serializer of our syntax tree, plus the pipe-table examples of the GitHub spec.
- **Docs:**
  - `template-format.md` rewritten around "CommonMark plus tables plus directives";
  - library usage, `QUICKSTART.md` and the examples;
  - release notes listing the breaking changes (no migration guide: there are no users yet).
- **Version:** the next preview, with the breaking changes listed.
