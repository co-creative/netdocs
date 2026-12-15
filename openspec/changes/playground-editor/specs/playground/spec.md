## ADDED Requirements

### Requirement: Completion in the template editor
The template editor SHALL offer completions, on request (Ctrl+Space) and while typing, for front-matter keys and
their known values, directive names after `:::`, the attributes of the directive on the current line and their
known values, field paths inside `{{ }}`, in `rowsFrom` and in `:::if` conditions, and filter names after `|` with
their arguments. Field paths SHALL come from the template's `data:` declaration when it has one, else from the
first record of the sample data, else from the shape inferred from the template; inside a data-driven table the
item's fields SHALL come first. A bare `:::` line inside an open directive closes it: while typing it SHALL offer
nothing, so Enter ends the line; on request it SHALL offer the directive names.

#### Scenario: Directive names
- **WHEN** the user types `:::` at the start of a line in the body
- **THEN** the editor offers `paragraph`, `image`, `table`, `if`, `spacer` and `pageBreak`

#### Scenario: Closing line while typing
- **WHEN** a `:::if` block is open and the user types `:::` at the start of a line
- **THEN** the editor offers nothing, and Enter ends the line

#### Scenario: Closing line on request
- **WHEN** a `:::if` block is open, a line reads `:::` and the user presses Ctrl+Space at its end
- **THEN** the editor offers `paragraph`, `image`, `table`, `if`, `spacer` and `pageBreak`

#### Scenario: Fields from the sample data
- **WHEN** the sample data's first record has `customer` with `name` and the user types `{{ customer.`
- **THEN** the editor offers `name`

#### Scenario: Row fields first
- **WHEN** the cursor is in the body row of a `:::table rowsFrom=lines` and the user types `{{ `
- **THEN** the fields of the items of `lines` are offered before the record's fields

#### Scenario: Filters
- **WHEN** the user types `{{ total | `
- **THEN** the editor offers `number`, `currency`, `percent`, `date` and `default`

### Requirement: Inline diagnostics
The editors SHALL mark errors and warnings at their line as the user types, with the message on hover and in a
list under the editors: template errors and warnings in the template editor; invalid JSON, and records that fail the
template's `data:` declaration, in the data editor. The preview SHALL keep rendering as before.

#### Scenario: Misspelt directive attribute
- **WHEN** the template has `:::table rowsfrom=lines`
- **THEN** that line is marked, and its message suggests `rowsFrom`

#### Scenario: Invalid JSON
- **WHEN** the data lacks a closing bracket
- **THEN** the data editor marks the line where the JSON stops being valid

### Requirement: Snippets
The playground SHALL offer an Insert menu, and matching snippet completions, that insert a data-driven table, a
static table, a `:::if` block, an image, a positioned paragraph, a spacer, a page break, a list, a code block, a link
and a `data:` declaration at the cursor, with the parts to fill in selected in turn by Tab.

#### Scenario: Insert a data-driven table
- **WHEN** the user picks "Table from data" in the Insert menu
- **THEN** a `:::table rowsFrom=...` block with a header row, a delimiter row and one row is inserted, and the
  array name is selected for typing

### Requirement: Editor bundle
The editor code SHALL be served from the site itself (no CDN), as a prebuilt bundle committed with the licence files
of the packages it contains, and the repository SHALL hold the pinned package list and the script that rebuilds it.

#### Scenario: Offline after load
- **WHEN** the playground is opened and the network then goes away
- **THEN** editing, completion and rendering keep working
