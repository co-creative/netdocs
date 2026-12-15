## Context

The body is parsed by our own CommonMark 0.31.2 parser (`Markdown/MdBlockParser`, `MdInlineParser`) and compiled by
`MarkdownBodyCompiler` into template nodes with spans. A soft line break becomes a space span today; a hard break
(`\` or two spaces at the end of a line) becomes a `LineBreak` span, which the `TextLayouter` already handles,
including leaving the line before it unstretched in justified text. Blank lines leave no trace in the tree, but
every `MdNode` has `StartLine` and `EndLine`.

## Goals / Non-Goals

**Goals:**
- Newlines and blank lines render as typed by default; one front-matter section restores CommonMark rendering.
- The parser and its conformance suite stay untouched.
- Output stays byte-deterministic.

**Non-Goals:**
- Per-block overrides, a "keep one blank line" mode, changes inside code blocks or tables.

## Decisions

### Front matter

```yaml
markdown:
  breaks: true        # default; false: a newline is a space (CommonMark)
  blankLines: space   # default; collapse: blank lines are one gap (CommonMark)
```

A section rather than two top-level keys, so later Markdown options have a home. Values are checked when the
template is parsed (template-level errors, once per batch). `breaks` takes `true`/`false` like the other booleans;
`blankLines` takes `space`/`collapse`.

### Line breaks: in the compiler

`MarkdownBodyCompiler.CompileInline` emits a `LineBreak` span for `MdKind.SoftBreak` when `breaks` is on, and the
space it emits today when it is off. Everything after it (binding, layout, justification, links over several lines)
already works for hard breaks. Alternative considered: turning soft breaks into hard breaks in the parser. Rejected:
it would change the syntax tree the conformance suite checks.

Soft breaks occur in paragraphs, headings (setext headings with several lines), `:::paragraph` bodies and, through
them, list items and quotes. Code spans turn newlines into spaces before inline parsing (CommonMark), so they keep
doing that.

### Lines that bind to nothing

With `breaks: true`, an address written as `{{ street }}` / `{{ street2 }}` / `{{ city }}` would print an empty line
when `street2` is empty. The binder drops a source line that holds only placeholders (and whitespace) and binds to
empty text, together with the line break that ends it. A line with any literal text is kept. With `breaks: false`
nothing changes (the soft break was a space). Alternative considered: keep the empty line and let authors write
`:::if`. Rejected: optional address and reference lines are the most common case this change is for.

### Blank lines: counted between sibling blocks

The compiler gives each block the number of blank lines before it: for two consecutive blocks in the same container
(the document, a quote, a list item, a `:::if`), the longest run of consecutive source lines between
`previous.EndLine` and `next.StartLine` that are empty or whitespace only (inside a quote, after its `>` markers).
Lines that produce no block, such as link reference definitions, are not blank and split the run, so blank line,
definition, blank line adds nothing. Directive opening and closing lines are part of the directive
block, so they don't count as blank. A block's `ExtraSpaceLines` is
`max(0, blankLines - 1)` with `blankLines: space`, and 0 with `collapse`. List items follow the same rule between
items; a blank line still makes a list loose, as CommonMark says.

The layout engine adds `ExtraSpaceLines × lineHeight(regular face, theme.fontSize)` before the block, unless the
cursor is at the top of a page (or before the first block), and the space never pushes a block to a new page on its
own: when the space doesn't fit, the page ends and the block starts at the top of the next one. Alternative
considered: inserting `:::spacer` blocks. Rejected: a spacer is kept at the top of a page, and it would add blocks
that error messages and the "heading stays with the next block" rule would have to skip.

Position-independent blocks (positioned `:::paragraph`, `:::image`) don't move the cursor, so their extra space is
ignored.

### Migration of the repository's templates

Templates whose prose is wrapped over several source lines are joined to one line per paragraph, except the docs'
snippets that show CommonMark behaviour, which set `breaks: false`. Every example is rendered before and after and
compared word by word and line by line (the PdfPig comparison used for markdown-parity), so each change in the line
structure is a deliberate one.

## Risks / Trade-offs

- [Prose wrapped in the source now prints ragged] → The docs say so next to the setting, `example/markdown` shows
  `breaks: false` in a comment, and `template-diagnostics` can later warn about long wrapped paragraphs.
- [Differs from every other Markdown renderer by default] → It matches what GitHub does in comments and
  issues; the CommonMark mode is one line away, and the docs name it.
- [Dropping a line the author wanted empty] → Only lines made of placeholders that bind to nothing are dropped; a
  line with literal text stays. With `breaks: true` a hard break (`\`) and a newline are the same line break, so a
  placeholder-only line ending in `\` is dropped too; deliberate space is a blank line or `:::spacer`.
- [Blank lines inside a list item's content] → Counted the same way inside the item's container; tests cover a loose
  list with extra blank lines.

## Migration Plan

One commit with the switches, the new defaults and the migrated templates and docs, after rendering every example
before and after (only `example/markdown` wrapped prose; once joined, every example renders identically). Rollback: set both keys in the affected templates.

## Open Questions

- None.
