## Why

An agent wrote a template with nothing but the published MCP tools and reported what stopped it. The results of
`check` with cases are too long to read (117 KB for the invoice example); the prompt asks for every edge case to pass
while some can't; the `name` pattern is documented in a form that doesn't work; and records count from 0 in some
tools and from 1 in others.

## What Changes

- **Smaller results:** `check` takes `failuresOnly`, `cases` and `layout` take the name of a `case`, `snapshot` takes
  `statesOnly`.
- **BREAKING: one way to count.** A record's number counts from 1 and is called `record`: `template layout --index`
  becomes `--record`, as does the `layout` tool's argument; the check JSON has `record` (the number) and `case` (the
  name) instead of `index` and `record`, with `checkVersion` 2; `review` no longer returns `index`.
- **Name patterns** take `{{ field }}` as well as `{field}`, and `snapshot` names several records after the template
  with a number when there is no pattern.
- **Edge cases:** the CJK characters leave `non-ASCII` and become their own case, so a font with Latin, Greek and
  Cyrillic passes the first. The prompt says which cases can't pass and to report them.
- **Messages:** a missing glyph names the template line and the remedy; an undeclared field is marked where it is
  written and lists the declared ones; inline template text is called `template.md`, without a path.
- **The prompt as a resource,** `netpdf://docs/author-template`.

**Template format:** unchanged. **PDF output:** unchanged by this change.

**Non-goals:** paging of results; a file with known limits for the tools (the examples keep theirs in
`tools/check-example-cases.sh`); options on the CLI for what only an agent needs.

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `agent-tools`: smaller results, record numbers, the resource, the prompt's text on cases that can't pass.
- `edge-case-records`: the CJK case, `case` in the JSON.
- `layout-report`: `--record`.
- `page-snapshots`: default names for several records.
- `template-checks`: the check JSON's `record` and `case`.

## Impact

- `Net.Code.Pdf.Templating` (names, checks JSON, cases, messages), `Net.Code.Pdf` (CLI and MCP), docs, examples'
  known limits, tests, release notes. The library's public API only changes the value of `CheckReport.Version`.
- **Dependencies, cost, security:** none; confinement and the read-only default stay as they are.
