## MODIFIED Requirements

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
