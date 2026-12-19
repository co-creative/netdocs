## ADDED Requirements

### Requirement: Diagnostic ranges
Every template error and warning SHALL name a range in the template source: start line and column and end line and
column (1-based, columns in UTF-16 code units, end exclusive), covering the text the diagnostic is about. The line
SHALL stay the start line, as before.

#### Scenario: Misspelt placeholder
- **WHEN** line 12 reads `Dear {{ customer.nmae }},` with a declaration that has `customer.name`
- **THEN** the error's range covers `customer.nmae` on line 12

### Requirement: Fixes on diagnostics
A diagnostic SHALL carry zero or more fixes. A fix SHALL have a title, one or more text edits (range and new text)
on the template source, and a `safe` flag. A fix SHALL be safe only when it is a did-you-mean with one candidate within the suggestion
rule. Every other fix SHALL be unsafe: several candidates, and every fix of a warning (a warning means the author
probably meant something else, so a person or agent must choose).

#### Scenario: Two unsafe fixes for a setext heading
- **WHEN** a line of text is followed by `---`
- **THEN** the `SETEXT_HEADING` warning has two unsafe fixes: rewrite as an `##` heading, and insert a blank line so
  the `---` becomes a divider

#### Scenario: Safe fix for a misspelt filter
- **WHEN** a placeholder reads `{{ total | currncy:EUR }}`
- **THEN** the error has one safe fix replacing `currncy` with `currency`

#### Scenario: Unsafe fix for an indented code block
- **WHEN** a paragraph is indented by four spaces
- **THEN** the `INDENTED_CODE` warning has two unsafe fixes: remove the indentation, and wrap it in a fenced block

### Requirement: Diagnostics as JSON
`template validate --format json` SHALL print one JSON document with every error and warning: code, severity, range,
message and fixes. The exit code SHALL follow the same rules as the text output.

#### Scenario: JSON output
- **WHEN** `template validate --format json` runs on a template with one warning
- **THEN** stdout is a JSON document with that warning, its range and its fixes, and the exit code is 0

### Requirement: Fix command
`template fix --template <t>` SHALL apply the safe fixes of every diagnostic, parse again, and repeat until no fix
applies or after 10 rounds, then write the template in place and print each change with its line. With `--unsafe` it
SHALL also apply the first fix of each diagnostic that has only unsafe fixes. With `--dry-run` it SHALL print a unified
diff and write nothing. It SHALL return 0 when the result has no errors and 1 otherwise. Edits of one round SHALL NOT
overlap; overlapping edits SHALL be left to the next round.

#### Scenario: Two typos fixed
- **WHEN** a template has `rowsfrom` and `currncy` and `template fix` runs
- **THEN** both are corrected, the template validates and the exit code is 0

#### Scenario: Dry run
- **WHEN** `template fix --dry-run` runs
- **THEN** the diff is printed and the template file is unchanged
