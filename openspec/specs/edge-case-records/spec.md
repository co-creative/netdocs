# edge-case-records Specification

## Purpose
Generating named, deterministic edge-case records from a template's data shape (one variation of a base record per
record) and running checks and page snapshots on them, so layout and data failures show on records nobody wrote.

## Requirements

### Requirement: Edge-case records from the data shape
The library SHALL generate a list of records from the template's data shape (declared, or inferred when there is no
declaration). The base record SHALL be the given sample record, or else a record with the shortest valid value for
each required field. Each generated record SHALL differ from the base in one variation and carry its case name in a
`$case` string field. The list SHALL cover, for each field of the shape: strings long with spaces, long without
spaces, empty (unless the field is used under a `currency`, `number`, `percent` or `date` filter) and with
characters outside ASCII (Latin, Greek and Cyrillic in one case, Chinese and Japanese characters in another, `CJK
<field>`); arrays empty, with one item and with many items; optional fields missing and `null`;
numbers 0, negative, large and with many decimals; integers 0 and large; dates and date-times at the start and end
of a year and on 29 February. The list SHALL be deterministic: the same template and sample give the same records in
the same order.

#### Scenario: Cases for an invoice
- **WHEN** the declaration has `customer:` with `name: string` and `items[]:` with `amount: number`
- **THEN** the cases include `long customer.name`, `unbroken customer.name`, `empty items`, `many items` and
  `negative items[].amount`, each a record that otherwise equals the base

#### Scenario: Deterministic list
- **WHEN** cases are generated twice for the same template and sample
- **THEN** the two JSON arrays are byte-identical

### Requirement: Cases command
`template cases --template <t> [--sample <json>] --output <file> [--many n]` SHALL write the generated records as a
JSON array (the first record of `--sample` as the base when given), under the `--force` rule, and print the number of
cases. `--many` SHALL set the item count of the many-items case (default 200).

#### Scenario: Write cases
- **WHEN** `template cases --template invoice.md --sample one.json --output cases.json` runs
- **THEN** `cases.json` holds a JSON array that `template render` accepts, and the command returns 0

### Requirement: Checks and snapshots on generated cases
`template check --cases` and `template snapshot --cases` SHALL generate the cases in memory (with `--data` as the
sample when given) and run on them. Results SHALL name each case by its `$case` value. A case that fails data or
font validation SHALL be reported as a failure of that case naming the problem, and the run SHALL continue with the
next case.

#### Scenario: Overflow found by a case
- **WHEN** `template check --cases` runs on a template with `noEvents: [OVERFLOW]` and a narrow name column
- **THEN** the output names case `unbroken customer.name`, the page, the line and `customer.name`, and the exit code
  is 1

#### Scenario: Character outside the font
- **WHEN** the template uses standard fonts and the case `non-ASCII customer.name` contains a character outside
  WinAnsi
- **THEN** that case is reported as failing validation with the character, and the other cases still run

### Requirement: Invalid cases in the results
With `--cases`, `--data` SHALL be optional (its first record is the base when given); without `--data` and without
`--cases`, `check` and `snapshot` SHALL fail with an error naming `--data`. A case that can't be rendered SHALL be
printed as `case "<name>": invalid: <problem>` and make the command return 1. In `check --format json` every record
SHALL have an `error` (`null`, or the problem of an invalid case, which then has `pages` 0, `passed` false and no
results) and the summary SHALL count them in `errors`. Without `--cases`, a record that
doesn't bind SHALL still stop the command with the error on stderr.

#### Scenario: Invalid case in JSON
- **WHEN** `template check --cases --format json` runs and case `non-ASCII customer.name` can't be written
- **THEN** that record has `case` `"non-ASCII customer.name"`, `passed` false and an `error` naming the character,
  `summary.errors` counts it, and the exit code is 1

### Requirement: Snapshot pages of cases
With `snapshot --cases` and no `--name`, each case's pages SHALL be named `<template>.<case>`, the case name lower-cased,
`[]` dropped and every run of characters other than ASCII letters, digits and dots made one `-`; a name already taken
SHALL get `-2`, `-3`, ... An invalid case SHALL have no pages, leave its approved pages unchanged and make the command
return 1, also with `--approve`, which still approves the other cases. Name patterns SHALL accept `{$case}`.

#### Scenario: Case page names
- **WHEN** `template snapshot --template invoice.md --cases --approved snapshots --approve` runs
- **THEN** case `negative items[].amount` is approved as `invoice.negative-items.amount.page-1.svg`
