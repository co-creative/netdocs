## Why

Template authors expect the body to print the way they typed it. Today a newline inside a paragraph prints as a
space, so `{{ invoice.Number }}` and `{{ invoice.Date }}` on two lines end up on one, and two or three blank lines
give the same gap as one. Both are CommonMark rules, but they surprise people who write addresses, invoice headers
and letters, which is most of what this library renders. There are no users yet, so the default can still change.

## What Changes

- **BREAKING:** a newline inside a paragraph (a soft line break) renders as a line break by default, in paragraphs,
  headings, `:::paragraph` bodies, list items and quotes.
- **BREAKING:** each blank line beyond the first between two blocks adds one body line of vertical space by default.
- New front-matter section `markdown:` to choose per template:
  - `breaks: true|false` (default `true`; `false` is CommonMark: a newline is a space);
  - `blankLines: space|collapse` (default `space`; `collapse` is CommonMark: any number of blank lines is one gap).
- Parsing stays CommonMark 0.31.2 (the conformance suite is unchanged); only rendering changes.
- The repository's templates, examples, playground samples and docs whose paragraphs are wrapped over several
  source lines are joined or set to `breaks: false`, and the rendered PDFs are reviewed for changes in meaning.

**CLI surface:** none (the switch is in the template). **Template format:** breaking for templates that wrap prose
over several lines or rely on blank lines collapsing; one front-matter line restores the old behaviour.

**Non-goals:** a per-block override (`:::paragraph breaks=false`); a third mode that keeps a single blank line out
of the gap; changes to code blocks, code spans or table cells (they have no soft breaks to change); any change to how
the body is parsed.

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `markdown-templates`: adds the requirement that line breaks and blank lines render as typed, with the
  `markdown:` front-matter switch.

## Impact

- `Net.Code.Pdf.Templating`: front-matter parser (`markdown.breaks`, `markdown.blankLines`), `MarkdownBodyCompiler`
  (soft break as a line break; blank-line counts from the block parser's line numbers), the layout engine (the
  extra space).
- Tests that assert a soft break prints as a space, and templates in tests, examples (`example/markdown` wraps its
  prose), playground samples and docs.
- Docs: `template-format.md` (Markdown section, front matter), release notes.
- No new dependencies.

## Order

Apply in this order: `markdown-line-layout`, `template-diagnostics`, `template-data-schema`, `playground-editor`.
Each later change builds on the earlier ones (blank-line counts, warnings and suggestions, data shapes).
