## Context

Today `MarkdownTemplateParser` reads front matter, `:::` directives and ATX headings, and joins every other run of
lines into a paragraph. The layout engine lays out a paragraph in one font style (`TextLayouter` gives lines of
segments; a `TextRun` has one `FontStyle`). Tables come from a YAML body in `:::table`. The library has no package
dependencies and runs in the browser. Output is byte-deterministic, and PDF/A-2b and 3b must keep passing veraPDF.

References:
- CommonMark 0.31.2 (https://spec.commonmark.org/0.31.2/): 652 examples.
- GitHub Flavored Markdown 0.29-gfm, section "Tables (extension)": its pipe-table examples.

## Goals / Non-Goals

**Goals:**
- Parse the template body exactly as CommonMark 0.31.2 does; the conformance suite passes every example.
- Render every construct, or reject it with a message naming the template line.
- Pipe tables as the only table syntax; directives only for what Markdown can't say.
- No new package dependency; browser support and determinism kept.

**Non-Goals:** see the proposal. In short: no other GitHub extensions, no HTML rendering, no inline images, no
anchors, no tagged PDF.

## Decisions

### Pipeline

1. **Front matter.** Unchanged: a `---` block on line 1.
2. **Placeholder layer.** The body is scanned for `{{ … }}` and our escapes (`\{{`, `\}}`, `\\` before braces)
   before any Markdown parsing. Each placeholder becomes an opaque token and each escape a literal brace token.
   - Markdown parsing treats a placeholder token like a run of ordinary characters, so it can sit inside
     emphasis, links (as text or destination), table cells, code spans and code blocks.
   - This is the only deviation from CommonMark, and it concerns syntax CommonMark doesn't have.
   - Our escapes agree with CommonMark's: `\{` is already an escaped `{`, and `\\` is an escaped `\`.
3. **Block parsing.** CommonMark's two-phase algorithm: containers (block quotes, list items) and leaf blocks
   first, then inline parsing of paragraphs and headings. Two additions:
   - A line starting with `:::` at the top level, or inside `:::if`, opens or closes a directive, and it
     interrupts a paragraph. Inside a list item or a block quote, a `:::` line fails parsing ("directives can't
     be nested in lists or quotes").
   - Pipe tables, per the GitHub spec: a header row, then a delimiter row, then body rows, ended by a blank line
     or another block start. `\|` escapes a pipe in a cell.
4. **Inline parsing.** CommonMark's delimiter-run algorithm for `*` and `_`. Link reference definitions are
   collected over the whole body. Entity references use the full HTML5 table.
5. **Compile.** The syntax tree becomes the existing `Document*Spec` blocks, extended with inline spans, list,
   quote and code blocks, plus a list of errors for constructs that can't be rendered (raw HTML, inline images,
   unsupported links). Binding substitutes placeholder values as literal text inside their span, so a value's
   characters are never Markdown.

**Own parser, not Markdig.** Markdig (BSD-2) would fit the licence rules, but the library has no package
dependencies by choice, as with the own PDF writer and font subsetter. Markdig's syntax tree would also have to be
bent around placeholders and directives. The CommonMark reference implementations are about 3,000 lines, and the
spec's examples make our own parser testable to the same standard.

### Conformance suite

- The spec's examples run through the parser and a test-only HTML serializer of our syntax tree, and the output is
  compared after the spec's own normalisation. The same goes for the GitHub pipe-table examples.
- Raw-HTML examples pass at the parser level (the serializer writes the HTML node). Rendering rejects them.
- The examples are pinned in `Net.Code.Pdf.UnitTests/CommonMark/` (`spec-0.31.2.json`). A list of known
  exceptions is allowed only with a reason per example; the target is none.

### Rendering

| Construct | Rendering |
|---|---|
| `*em*`, `**strong**` | The italic, bold or bold-italic face of the paragraph's font family. A declared family without that style falls back to regular, as today. |
| Code span | `theme.codeFontName` (new, default `Courier`), at the paragraph's size |
| Link | Accent colour. One link annotation per line the link covers (URI action; `/F 4`, no border). Only `http:`, `https:` and `mailto:`. |
| Hard line break | A forced line break. In justified text, the line before it is not stretched. |
| Thematic break | The existing divider |
| Block quote | Content indented 0.6 cm, with a 1.5 pt accent-coloured rule on its left over the full height of each page's part. Nestable. |
| Bullet list | Marker `•` (level 1), `–` (level 2), then alternating. The content is indented by the marker width plus 0.25 cm, and continuation lines hang under the text. |
| Ordered list | The source delimiter (`1.` or `1)`) and start number, with the numbers right-aligned in a column sized for the widest number |
| Tight and loose lists | Tight: no gap between items. Loose: the paragraph gap. |
| Code block | Code font, whitespace kept, a light grey background, no justification. A line too long breaks at the character that no longer fits, with no hyphen. |
| Image paragraph | `![alt](path)` alone in a paragraph is a flow image at its natural size, left-aligned; `:::image` stays for sized or positioned images |
| Pipe table | The existing table renderer: alignment from the delimiter row, widths from `widths=` (cm; `*` or a missing entry shares the rest) |

The bullet `•` and the en dash `–` are in WinAnsi, so the standard fonts can show them. A declared font that lacks
them fails validation, as any missing glyph does.

**Layout.**
- `TextLayouter` lays out a sequence of styled spans. A word may cross spans (`**foo**bar`), and each piece is
  measured in its own face.
- Lines hold several `TextRun`s; justification spreads space over the runs of a line.
- Every line of a text block has the same height and ascent: the largest over the faces its spans use, so lines
  mixing faces never overlap and stay evenly spaced. Text in one face keeps that face's metrics.
- Containers (quote, list item) lay out their children in a narrower box and split between lines across pages, the
  way paragraphs do. A list marker stays with the first line of its item.
- "Headings stay with the following block" applies inside containers too.

### Tables

```md
:::table rowsFrom=lines zebra=true widths="2 * 3"
| Qty | Description | Amount |
|----:|:------------|-------:|
| {{ qty }} | {{ description }} | **{{ amount | currency:EUR }}** |
:::
```

- Without `rowsFrom`, the pipe table's rows are static (they may hold placeholders).
- With `rowsFrom`, the table must have exactly one body row, which is repeated per item.
- `header=false` hides the header row, whose cells may then be empty.
- A `:::table` without a pipe table inside, or with a YAML body, fails with a message to write a pipe table.

### Removed syntax

- `:::divider` fails parsing with a hint to write `---`.
- A YAML table body fails with a hint to rewrite it as a pipe table.

There is no compatibility mode: there are no users yet.

## Risks / Trade-offs

- **Silent meaning changes in existing text.** Examples: `* prices excl. VAT` becomes a list, `Total\n---`
  becomes a heading, and four-space indentation becomes a code block. Mitigation: every repository template is
  migrated and reviewed. Validation can't detect intent. (No migration notes: there are no users yet.)
- **Parser correctness.** CommonMark's emphasis and list rules are subtle. Mitigation: the full conformance suite
  from the first commit; no construct is rendered before its examples pass.
- **Layout complexity.** Styled runs and containers touch the core of the layout engine. Mitigation: implement
  them in phases (inline before blocks), with layout tests that don't write a PDF.
- **Byte changes.** Every rendered example changes once. The determinism tests compare two renders, not stored
  bytes, so they stay valid.

## Migration Plan

Phases, each one buildable, tested and pushed:
1. Parser and conformance suite. The compiler at first maps only the constructs that are rendered today.
2. Inline rendering.
3. Blocks.
4. Pipe tables and the reworked `:::table`.
5. Removal of `:::divider` and the YAML table, then migration of examples, samples and docs.
6. The veraPDF sample and release notes.

The next preview version carries the whole change.

## Decisions taken with the owner

- **Conformance data.** The CommonMark 0.31.2 `spec.txt` and the eight pipe-table examples of the GitHub spec 0.29
  (both CC-BY-SA 4.0) are committed as test data in `Net.Code.Pdf.UnitTests/CommonMark/`, with the licence next to
  them. They are never packed.
- **Entity table.** `entities.json` of the `entities` package 2.2.0 (BSD-2-Clause, the table commonmark.js uses):
  2,125 names, all ending in a semicolon, which is what CommonMark recognises. It is embedded in the library, and
  its notice (`ENTITIES-NOTICE.txt`) is packed next to it like the other bundled data.

## Scope notes

- **Inline-only bodies.** `:::paragraph` bodies, table cells and header cells, and heading text are inline Markdown.
  Front-matter text (`documentTitle`, `headerText`, `footerText`, `pageNumberText`) is not Markdown.
- **Placeholder token class.** For the emphasis rules, a placeholder counts as an ordinary character (neither
  whitespace nor punctuation), so `a**{{ x }}**b` is bold. Placeholders are read before block parsing, so the `|`
  of a filter (`{{ amount | currency:EUR }}`) never splits a table cell.
- **Code and PDF/A.** Courier is a standard font and isn't embedded. A template with code spans or code blocks
  therefore fails PDF/A validation unless `theme.codeFontName` names a declared TrueType font, just as body text
  in a standard font fails today. The veraPDF sample uses a declared monospace font: a new OFL font in
  `example/fonts` with its licence file.
- **veraPDF timing.** Links get a veraPDF sample in the phase that adds annotations (phase 2), not at the end.
- **Rollout.** The parser lands first as an internal component that templates don't use yet, so `master`, the
  playground and the docs never show a half-supported format. It is wired in when inline rendering lands, with the
  docs in the same push.
