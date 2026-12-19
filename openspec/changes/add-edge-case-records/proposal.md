## Why

Templates are tested with the sample data they were written with: short names, three invoice lines, every optional
field filled. Documents break on the other records: a company name of 80 characters, an invoice with 140 lines, no
lines at all, a missing optional address, an amount of 1,234,567,890.12, a name with characters the font lacks. Agents
in particular test the happy path. The template already knows the data's shape (`template-data-schema`: declared or
inferred), so the engine can generate those records itself.

## What Changes

- **Edge-case records:** from the template's data shape (the `data:` declaration, or the inferred shape), and
  optionally a sample record as the base, the library generates a deterministic list of records, each varying one
  thing from the base:
  - strings: very long with spaces, very long without spaces, empty (when allowed), with accented and non-Latin
    characters;
  - arrays: empty, one item, many items (enough for several pages; `--many <n>`, default 200);
  - optional fields and objects: missing, `null`;
  - numbers: 0, negative, large, many decimals; integers: 0 and large;
  - dates and date-times: first and last day of a year, a leap day.
  Each record carries its case name in a `$case` field (undeclared fields are allowed).
- **Library:** `DocumentTemplate.GenerateEdgeCases(sample?, EdgeCaseOptions)` returns the records as JSON.
- **CLI:**
  - new `template cases --template <t> [--sample <json>] --output <file> [--many n]` writes the records as a JSON array
    (the input format of `render`, `check` and `snapshot`);
  - `template check --cases` and `template snapshot --cases` generate the records in memory and run on them; results
    name the case (`case "long customer.name": OVERFLOW on page 1, line 40`).
- A record that fails *data validation* (for example characters outside WinAnsi with standard fonts) is reported as a
  finding for that case, not as a crash.

**CLI surface:** one new command, one new option on two commands from earlier changes. **Template format:**
unchanged. **Non-breaking.**

**Non-goals:** random or property-based fuzzing (cases are deterministic and named, so results are reproducible and
reviewable); generating realistic business data; combinations of variations (one variation per record keeps the
list short and every failure attributable).

## Capabilities

### New Capabilities

- `edge-case-records`: generating named edge-case records from the data shape, and running checks and snapshots on
  them.

### Modified Capabilities

(none; `template-checks` and `page-snapshots` are new in earlier changes and get `--cases` here as added
requirements of this capability)

## Impact

- `Net.Code.Pdf.Templating`: `DataShape/EdgeCaseGenerator` over the data schema already built by
  `template-data-schema`; public `GenerateEdgeCases`, `EdgeCaseOptions`.
- `Net.Code.Pdf`: `template cases`; `--cases` on `check` and `snapshot`.
- Examples: CI runs `template check --cases` on every example with checks; failures found get fixed in the
  examples or recorded as known limits.
- Docs: `CLI.md`, `template-format.md` (a note under Checks), `reviewing.md`, release notes.
- No new dependencies.

## Order

After `add-template-checks` (and `add-page-snapshots` for `snapshot --cases`).
