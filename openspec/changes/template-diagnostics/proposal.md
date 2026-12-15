## Why

Markdown gives meaning to text that looks plain: `---` under a line makes it a heading, `2026. A good year`
starts an ordered list, four spaces of indentation start a code block, and `[note]` without a definition prints as
text. Each is correct CommonMark, and each surprises an author who sees the PDF without knowing why. Typing errors
(`rowsfrom`, `currncy`, a misspelt field) fail with a message that doesn't say what was meant. Authors need to see
how the body was read and what probably went wrong.

## What Changes

- **Warnings:** the library reports template warnings: text that parses but probably doesn't mean what it looks
  like. A warning never fails parsing or rendering. The first set:
  - a setext heading (a `---` or `===` line directly under text);
  - an ordered list with one item and a start number other than 1 (a year or an amount at the start of a line);
  - an indented code block (four spaces of indentation);
  - a link reference (`[text]` or `[text][label]`) without a definition, which prints as plain text;
  - with `markdown.blankLines: collapse`, more than one blank line between blocks (they have no effect).
- **Did you mean:** errors about an unknown directive, directive attribute, filter, filter argument, front-matter
  key or record field name the closest known name when there is one.
- **API:** `DocumentTemplate.Warnings`, a list of warnings with the template line, a stable code and a message.
- **CLI:**
  - `template validate` prints the warnings after the result (exit code unchanged); `--warnings-as-errors` makes
    them fail the command (exit 1).
  - `template render` prints the warnings to stderr once per batch and still renders.
  - New `template explain --template <file>`: prints how the body was read, one line per block with its template
    line (heading level, paragraph, list with its items, quote, code block, table with its columns, directives), and
    the warnings.

**CLI surface:** one new command and one new option; nothing removed. **Template format:** warnings don't change what
renders. One breaking change: directive attribute names become case-sensitive, so `:::table rowsfrom=lines` fails
with a suggestion (the "Misspelt attribute" scenario) instead of being accepted.

**Non-goals:** fixing templates automatically; warnings for the data (that is `template-data-schema`); a
configurable list of warnings or suppression comments; editor integration (that is `playground-editor`).

## Capabilities

### New Capabilities

- `template-diagnostics`: template warnings, suggestions in errors, and the `template explain` outline, in the
  library and the CLI.

### Modified Capabilities

(none: errors keep naming template, line and record as `document-generation` requires; the suggestion is added text)

## Impact

- `Net.Code.Pdf.Templating`: a warning collector in `MarkdownBodyCompiler` (it sees the syntax tree), a public
  `TemplateWarning` record and `DocumentTemplate.Warnings`, a small edit-distance helper used by the error sites.
- `Net.Code.Pdf`: `template validate --warnings-as-errors`, warnings in `template render`, the `template explain`
  command (System.CommandLine).
- Docs: `CLI.md`, `template-format.md` (a "Warnings" part under Validation), `library-usage.md`, release notes.
- No new dependencies.

## Order

Apply in this order: `markdown-line-layout`, `template-diagnostics`, `template-data-schema`, `playground-editor`.
Each later change builds on the earlier ones (blank-line counts, warnings and suggestions, data shapes).
