# template-diagnostics Specification

## Purpose
TBD - created by archiving change template-diagnostics. Update Purpose after archive.
## Requirements
### Requirement: Template warnings
Parsing a template SHALL collect warnings for text that parses but probably doesn't mean what it looks like, each
with the template line, a stable code and a message that says what was read and what to write instead. Warnings
SHALL NOT fail parsing or rendering. The library SHALL expose them on the parsed template. At least these SHALL be
reported: a setext heading; an ordered list with one item whose start number isn't 1; an indented code block; a link
reference without a definition; and, with `markdown.blankLines: collapse`, more than one blank line between blocks.

#### Scenario: Divider meant, heading made
- **WHEN** a line `Total due` is directly followed by `---`
- **THEN** the template has a warning at the `---` line stating that it makes "Total due" a heading, and that a
  blank line before `---` makes a divider

#### Scenario: A year at the start of a line
- **WHEN** a block starts with the line `2026. A good year` (after a blank line or at the start of the body)
- **THEN** the template has a warning that the line starts an ordered list numbered from 2026, and that `2026\.`
  prints the text as written

#### Scenario: Accidental code block
- **WHEN** a paragraph after a blank line is indented by four spaces
- **THEN** the template has a warning that the text is a code block

#### Scenario: Undefined link reference
- **WHEN** a paragraph contains `[note]` and the template defines no link `[note]: ...`
- **THEN** the template has a warning that `[note]` prints as text

#### Scenario: Warnings don't fail
- **WHEN** a template with warnings is rendered
- **THEN** the PDF is produced as without warnings

### Requirement: Suggestions in errors
An error about an unknown directive, directive attribute, filter, front-matter key or record field SHALL name the
closest known name when one is close (same letters in another case, or at most two edits apart).

#### Scenario: Misspelt attribute
- **WHEN** a template uses `:::table rowsfrom=lines`
- **THEN** the error names `rowsfrom` and suggests `rowsFrom`

#### Scenario: Misspelt filter
- **WHEN** a template uses `{{ total | currncy:EUR }}`
- **THEN** the error names `currncy` and suggests `currency`

#### Scenario: Misspelt field
- **WHEN** a placeholder reads `{{ custmer.name }}` and the record has `customer`
- **THEN** the error for that record names `custmer` and suggests `customer`

#### Scenario: Nothing close
- **WHEN** a template uses the directive `:::banner`
- **THEN** the error lists the supported directives and suggests none

### Requirement: Warnings in the CLI
`template validate` SHALL print the warnings after its result and keep exit code 0 when there are no errors; with
`--warnings-as-errors` warnings SHALL make it exit with 1. `template render` SHALL print the warnings to stderr once
per run and render as usual.

#### Scenario: Validate with a warning
- **WHEN** `template validate` checks a template with one warning and no errors
- **THEN** it prints that the template is valid, then the warning with its line, and exits with 0

#### Scenario: Warnings as errors
- **WHEN** `template validate --warnings-as-errors` checks the same template
- **THEN** it prints the warning and exits with 1

### Requirement: Explain the body
`template explain --template <file>` SHALL print how the body was read: one line per block, indented by nesting,
with its template line and its kind (heading with level, paragraph, list with its type and number of items, list
item, quote, code block, thematic break, image, table with its columns and rows source, and each directive), followed
by the warnings. It SHALL exit with 1 and the error when the template doesn't parse.

#### Scenario: Explain a heading made by a dashed line
- **WHEN** `template explain` reads a template with `Total due` directly followed by `---`
- **THEN** the output shows a level-2 heading at that line and the warning about it

