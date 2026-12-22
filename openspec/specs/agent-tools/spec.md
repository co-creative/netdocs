# agent-tools Specification

## Purpose
TBD - created by archiving change add-agent-tools. Update Purpose after archive.

## Requirements

### Requirement: MCP server over stdio
`netpdf mcp [--root <dir>] [--allow-write]` SHALL run a Model Context Protocol server over stdin/stdout until stdin
closes, writing logs only to stderr. It SHALL list its tools with JSON input schemas and descriptions.

#### Scenario: Tools listed
- **WHEN** a client connects and lists tools
- **THEN** the list contains `validate`, `explain`, `fix`, `schema`, `cases`, `layout`, `check`, `render`,
  `snapshot`, `snippets`, `complete` and `review`, each with an input schema

### Requirement: Tools mirror the library
Each tool SHALL take the template as text or as a path, and data as JSON text or a path, and SHALL return structured
JSON results equal to the library's results for the same input (diagnostics with ranges and fixes, layout report,
check results, edge-case records, snapshot states). A template or data error SHALL be returned as a tool result with
the diagnostic, not as a protocol error.

#### Scenario: Validate text
- **WHEN** a client calls `validate` with template text that misspells a filter
- **THEN** the result holds the error with its range and a safe fix

#### Scenario: Check cases
- **WHEN** a client calls `check` with a template path and `cases: true`
- **THEN** the result holds the check results per case, as `template check --cases --format json` prints them

### Requirement: Confined file access
The server SHALL resolve every path against `--root` (default the current directory) and SHALL refuse a path that
resolves outside it, including through `..` or a symbolic link. Without `--allow-write` it SHALL write no file; the
`render` tool SHALL then fail stating that writing is disabled. With it, `render` SHALL not overwrite an existing file
unless its `force` argument is true. `snapshot` SHALL compare in memory and return the page states and the received
SVGs in its result, writing no file. No tool SHALL approve snapshots.

#### Scenario: Path outside the root
- **WHEN** `validate` is called with `../../secrets/template.md`
- **THEN** the call fails stating the path is outside the root, and nothing is read

#### Scenario: Read-only by default
- **WHEN** the server runs without `--allow-write` and `render` is called
- **THEN** it fails stating that writing is disabled, and no file is written

### Requirement: Resources and authoring prompt
The server SHALL offer the template-format reference, the checks reference and the layout-report format as
resources, and a prompt `author-template`, whose text SHALL also be the resource `netpdf://docs/author-template`, that describes the authoring loop: declare the data and the checks, write
the body, validate and fix, check with cases, then render snapshots for a person to approve. The prompt SHALL also say
how to work through a person's review with the `review` tool, and that edge cases that can't pass are reported to the
person with the reason instead of weakening a check.

#### Scenario: Prompt available
- **WHEN** a client lists prompts
- **THEN** `author-template` is listed and its text names the tools in the order of the loop

#### Scenario: Prompt covers a review
- **WHEN** a client gets the prompt `author-template`
- **THEN** its text tells the agent to call `review`, change the template for each comment and check it again

### Requirement: Review tool
The `review` tool SHALL take a playground review (`review.json`, `reviewVersion` 1) as JSON or as a path, and SHALL
return its fields, with `record` as the `layout` tool takes it. When a template is given, each comment SHALL also
hold the text of each of its template lines, or `null` for a line the template doesn't have. The tool SHALL be
read-only. A review it can't read completely SHALL give a tool error naming the field, or every missing field, never a partial result. The tool's description SHALL show a complete
review.

#### Scenario: Comments with their template lines
- **WHEN** `review` is called with a `reviewPath` whose comment names line 59 and record 1, and a `templatePath`
- **THEN** the result holds `record` 1 and the comment with its page, box, data paths and text
- **AND** the comment's `source` holds line 59 with its text in the template

#### Scenario: Line past the end
- **WHEN** a comment names line 80 and the given template has 60 lines
- **THEN** that line's `text` is `null` and the call succeeds

#### Scenario: Unsupported version
- **WHEN** the review has `reviewVersion` 2
- **THEN** the call returns a tool error naming `reviewVersion` and the supported version

#### Scenario: Invalid comment
- **WHEN** the third comment has no `page`
- **THEN** the call returns a tool error naming `comments[2].page`, and no comments

#### Scenario: Review outside the root
- **WHEN** `review` is called with `reviewPath` `../review.json`
- **THEN** the call fails stating the path is outside the root, and nothing is read

### Requirement: Small results
`check` SHALL take `failuresOnly`, which keeps only the records or cases that fail and their failed checks and leaves the
summary as it is without it. `cases` and `layout` SHALL take the name of a `case` and return that case, or its layout;
an unknown name SHALL give an error that suggests the closest one. `snapshot` SHALL take `statesOnly`, which leaves out
the SVGs.

#### Scenario: Failures only
- **WHEN** `check` is called with `cases: true` and `failuresOnly: true`
- **THEN** every returned record has `passed` false, its results are the failed ones, and the summary counts all cases

#### Scenario: Layout of a case
- **WHEN** `layout` is called with `case` `unbroken customer.name` and `eventsOnly: true`
- **THEN** the result holds that case's events, without a call to `cases`

### Requirement: Record numbers
Every tool SHALL count records from 1 and name the number `record`, in arguments, results and messages.

Edge cases SHALL be counted among all cases, valid or not, and carry their name as `case` in the results of `check`,
`layout` and `snapshot`.

#### Scenario: From a failed check to its layout
- **WHEN** `check` reports a failure for `record` 3 and `layout` is called with `record` 3 and the same data
- **THEN** the layout is that of the failing record

### Requirement: Unknown arguments
A tool SHALL refuse an argument that isn't in its schema, with an error naming the closest argument or the ones it
takes, and SHALL not run.

#### Scenario: Old argument
- **WHEN** `layout` is called with `index` 2
- **THEN** the call fails, naming `index` and the tool's arguments

### Requirement: Name patterns
The `name` of `render` and `snapshot` SHALL replace `{field}` and `{{ field }}` with the record's value.

#### Scenario: Pattern as in a template
- **WHEN** `render` is called for two records with `name` `invoice-{{ invoiceNo }}.pdf`
- **THEN** it writes one PDF per record, each named after its `invoiceNo`

### Requirement: Messages an agent can act on
A character that a font can't write SHALL give an error naming the character, the font, the template line, the remedy
and, when it comes from the data, its data path. A field that isn't declared SHALL give a diagnostic whose range is the field's name and which suggests the
closest declared field, or else lists the declared ones. Messages about template text given without a path SHALL call
it `template.md`, without a folder.

`validate` with data SHALL find such a character in every record, also when the font is a declared one.

#### Scenario: Character a declared font lacks
- **WHEN** `validate` is called with data whose second record holds a character the declared font has no glyph for
- **THEN** the result has `valid` false and a diagnostic with the character, the data path and the record

#### Scenario: Undeclared field
- **WHEN** `validate` is called with a template that uses `customer.zzz`, which nothing declared resembles
- **THEN** the diagnostic's range covers `customer.zzz` and its message lists the fields of `customer`
