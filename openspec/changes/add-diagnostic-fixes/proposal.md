## Why

The diagnostics already know the likely fix: an error says "did you mean `customer.name`?", a setext-heading warning
knows the `#` form, an indented code block knows the fenced form. But the fix is only in the message text. An agent
has to parse prose and edit the right column by hand; a person has to retype it. When diagnostics carry the fix as
data, an agent loop becomes "validate, apply the fixes, validate again", and the playground can offer a one-click
fix.

Diagnostics also only reach a caller as text (`validate` prints lines). Agents need them as structured output.

## What Changes

- **Fixes on diagnostics:** errors and warnings get zero or more fixes. A fix has a title and a list of text edits
  (start line and column, end line and column, new text) on the template source, and a `safe` flag: safe when it is
  the only candidate and keeps meaning (a single did-you-mean within the distance rule), unsafe when a person or agent
  should choose (several candidates; every warning fix, because a warning means the author probably meant something
  else: a setext heading becomes an `##` heading or a paragraph followed by a divider).
- **Columns:** diagnostics name a column range as well as the line, so fixes and editor markers point at the exact
  text.
- **Library:** `TemplateWarning` gets `Column`, `EndLine`, `EndColumn` and `Fixes`; parse errors
  (`DocumentTemplateException`) get the same through a `Diagnostic` property. Existing members stay.
- **CLI:**
  - `template validate --format json` prints every diagnostic (errors and warnings) with ranges and fixes;
  - new `template fix --template <t> [--unsafe] [--dry-run]` applies the safe fixes (with `--unsafe`, the first fix of
    each diagnostic too), repeats until no fix applies (at most 10 rounds), writes the template in place, and prints
    what it changed; `--dry-run` prints a unified diff and writes nothing.
- **Playground:** markers offer the fixes as quick actions.

**Output safety:** `template fix` rewrites the template it is given: that is its purpose. It prints every change, and
`--dry-run` writes nothing. `add-page-snapshots` added the exceptions for its own working files and approval to the
`output-safety` spec but not this one: this change must add the `template fix` exception to the "No overwrite without
force" requirement itself (a MODIFIED delta of `output-safety`).

**CLI surface:** one new command, one new option. **Template format:** unchanged. **API:** additive (new members on a
public record). **Non-breaking.**

**Non-goals:** fixes that rewrite layout or content choices; fixing data files; formatting or reflowing templates.

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `template-diagnostics`: diagnostics gain ranges and machine-applicable fixes; JSON output and `template fix`.

## Impact

- `Net.Code.Pdf.Templating`: ranges from the Markdown parser and the front-matter reader; a `TemplateFix` /
  `TextEdit` model; fixes built where suggestions are built today; the language service passes them on.
- `Net.Code.Pdf`: `validate --format json`, `template fix`.
- `Net.Code.Pdf.Playground`: quick actions in `editors.js` (CodeMirror lint actions).
- Docs: `CLI.md`, `template-format.md` (Warnings), `library-usage.md`, release notes.
- No new dependencies.

## Order

Independent of the layout changes; before `add-agent-tools`, which exposes the fixes to agents.
