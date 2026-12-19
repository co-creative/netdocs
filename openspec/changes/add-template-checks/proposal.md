## Why

The person who asks for a document knows what must be true about it: the total is on the first page, an invoice with
up to 15 lines fits on one page, nothing overflows, every field in the data is shown. Today that knowledge lives in
their head or in a ticket. An agent that edits the template can't verify it, and the person has to check every PDF by
eye.

With the layout report (`add-layout-report`) the engine knows these facts exactly. This change lets the template
**declare** them as checks, so intent becomes something the engine verifies for every record, in CI and in the agent's
loop. A person then reviews a short list of checks instead of a template.

## What Changes

- **`checks:` front matter:** a list of checks, each from a small fixed vocabulary (not free text, not an expression
  language):
  - `pages: { max: n }` / `pages: { exactly: n }`: the record renders to at most / exactly n pages;
  - `onPage: { field: <path>, page: first|last|n }`: the field's value is printed on that page;
  - `shown: [<path>, ...]`: each field's value appears in the document;
  - `noEvents: [OVERFLOW, WIDOW, ORPHAN, FONT_FALLBACK, ...]`: the layout report has none of these events
    (`noEvents: all` for every event except `PAGE_BREAK` and `HEADER_REPEATED`);
  - `allFieldsShown: true`: every field of the data shape (declared, or inferred when there is no `data:` section)
    is referenced in the template by a placeholder, condition or `rowsFrom` (a template-level check, the same for
    every record);
  - an optional `when:` on any check, limited to the template's condition forms (`field`, `not field`) plus
    `{ count: <array>, max|min: n }`;
  - an optional `name:` shown in results.
- **Results:** a check passes, fails (with the page, line, data path and a message from the layout report) or is
  skipped (`when` false). Failed checks are errors, never warnings.
- **Library:** `DocumentTemplate.CheckAsync(record, ...)` returns a `CheckReport` (results per check) and lays out
  without writing a PDF. Checks are validated when the template is parsed (unknown kind, unknown field, did-you-mean).
- **CLI:** new `template check --template <t> --data <d> [--format text|json]`: runs every check on every record, prints
  one line per failure (`record 17, check "fits one page": 2 pages, max 1`), exit 1 when any check fails.
  `template render` does **not** run checks (rendering stays fast and unchanged); `--check` makes it run them first
  and render nothing when one fails.

**CLI surface:** one new command, one new option. **Template format:** one new optional front-matter key; templates
without it are unchanged. **Non-breaking.**

**Non-goals:** a general expression or scripting language in templates (computed values belong in the data, so a
template stays readable in a minute); checks on pixels or colours; natural-language checks interpreted by a model;
fixing failures automatically; a check that table rows don't split (`pdf-rendering` already guarantees it).

**Output:** failures and the summary go to stdout (they are the command's result); errors that stop the command
(unreadable files, template errors) go to stderr, as for the other commands.

## Capabilities

### New Capabilities

- `template-checks`: the `checks:` front matter, its validation, running checks against the layout report, and
  `template check`.

### Modified Capabilities

(none)

## Impact

- `Net.Code.Pdf.Templating`: front-matter parser for `checks:`, a `Checks/` folder (one evaluator per kind over
  `LayoutReport`), public `CheckReport`, `CheckAsync`; the language service gets completions and diagnostics for
  `checks:`.
- `Net.Code.Pdf`: `template check`, `template render --check`.
- Examples: the invoice and letterhead examples get checks; CI runs `template check` on every example.
- Docs: `template-format.md` (Checks), `CLI.md`, `library-usage.md`, release notes.
- No new dependencies.

## Order

After `add-layout-report`. `add-edge-case-records` and `add-agent-tools` use it.
