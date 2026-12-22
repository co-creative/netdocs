## MODIFIED Requirements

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
