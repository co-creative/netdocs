# template-checks Specification

## Purpose
TBD - created by archiving change add-template-checks. Update Purpose after archive.

## Requirements

### Requirement: Checks declared in the front matter
The front matter SHALL accept a `checks:` list. Each item SHALL have exactly one kind (`pages`, `onPage`, `shown`,
`noEvents`, `allFieldsShown`) and MAY have `name:` and `when:`. `when:` SHALL accept `field`, `not field` and
`{ count: <array path>, max: n }` or `{ count: <array path>, min: n }`. An unknown kind, a missing argument, an
unknown event code or a field path that the `data:` declaration doesn't have SHALL fail parsing naming the line,
with the closest known name suggested.

#### Scenario: Valid checks
- **WHEN** the front matter has `checks:` with `- pages: { max: 1 }` and `when: { count: lines, max: 15 }`, and
  `- onPage: { field: total, page: last }`
- **THEN** the template parses with two checks

#### Scenario: Misspelt kind
- **WHEN** a check reads `- onpage: { field: total, page: 1 }`
- **THEN** parsing fails naming the line and suggesting `onPage`

### Requirement: Checks evaluated against the layout
Each check SHALL be evaluated on the layout of one record (the layout report), with no PDF written: `pages` against
the page count; `onPage` and `shown` against the text carrying the field's data path; `noEvents` against the
report's events; `allFieldsShown` against the template: every field of the data shape (declared, or inferred) SHALL
be referenced by a placeholder, condition or `rowsFrom`, so it gives the same result for every record. A check
whose `when` is false SHALL be skipped. A failure SHALL name the record, the check (its `name` or its kind), and the
page, template line and data path that caused it.

#### Scenario: Too many pages
- **WHEN** a record with 12 lines lays out on 2 pages and the check is `pages: { max: 1 }` with
  `when: { count: lines, max: 15 }`
- **THEN** the check fails stating 2 pages, max 1

#### Scenario: Skipped check
- **WHEN** the same record has 20 lines
- **THEN** the check is skipped

#### Scenario: Overflow found
- **WHEN** the check is `noEvents: [OVERFLOW]` and `customer.name` overflows its column on page 1
- **THEN** the check fails naming page 1, the table's line and `customer.name`

#### Scenario: Field never shown
- **WHEN** `allFieldsShown: true` is declared and `customer.vatNumber` is declared but never bound
- **THEN** the check fails naming `customer.vatNumber`

#### Scenario: Undeclared record fields don't count
- **WHEN** `allFieldsShown: true` is declared and a record has an extra field `$case` or `internalId`
- **THEN** the extra field doesn't make the check fail

### Requirement: Check command
`template check --template <t> --data <d>` SHALL evaluate every check on every record of the JSON array and print to
stdout one line per failed check, then a summary (records, checks passed, failed, skipped). `--format json` SHALL print the
results as JSON instead, with `checkVersion` 2: each record has its number `record`, counted from 1, and its `case`, the
name of its edge case or `null`. It SHALL return 0 when no check fails and 1 otherwise, and write no file.
`template render --check` SHALL run the checks on every record first and render nothing when one fails.

#### Scenario: All checks pass
- **WHEN** `template check` runs on the invoice example with its batch data
- **THEN** it prints the summary and returns 0

#### Scenario: Render refuses on a failing check
- **WHEN** `template render --check` runs and record 3 fails a check
- **THEN** no PDF is written, the failure is on stderr and the exit code is 1

#### Scenario: Record numbers in JSON
- **WHEN** `template check --format json` runs and the third record fails
- **THEN** that record has `record` 3 and `case` `null`

### Requirement: No expressions in templates
The template format SHALL NOT gain arithmetic, function calls or user-defined logic through checks or `when`; values
that need computing SHALL come from the data.

#### Scenario: Expression rejected
- **WHEN** a check reads `when: lines.count * 2 > 10`
- **THEN** parsing fails stating the accepted `when` forms
