## MODIFIED Requirements

### Requirement: MCP server over stdio
`netpdf mcp [--root <dir>] [--allow-write]` SHALL run a Model Context Protocol server over stdin/stdout until stdin
closes, writing logs only to stderr. It SHALL list its tools with JSON input schemas and descriptions.

#### Scenario: Tools listed
- **WHEN** a client connects and lists tools
- **THEN** the list contains `validate`, `explain`, `fix`, `schema`, `cases`, `layout`, `check`, `render`,
  `snapshot`, `snippets`, `complete` and `review`, each with an input schema

### Requirement: Resources and authoring prompt
The server SHALL offer the template-format reference, the checks reference and the layout-report format as
resources, and a prompt `author-template` that describes the authoring loop: declare the data and the checks, write
the body, validate and fix, check with cases, then render snapshots for a person to approve. The prompt SHALL also say
how to work through a person's review with the `review` tool.

#### Scenario: Prompt available
- **WHEN** a client lists prompts
- **THEN** `author-template` is listed and its text names the tools in the order of the loop

#### Scenario: Prompt covers a review
- **WHEN** a client gets the prompt `author-template`
- **THEN** its text tells the agent to call `review`, change the template for each comment and check it again

## ADDED Requirements

### Requirement: Review tool
The `review` tool SHALL take a playground review (`review.json`, `reviewVersion` 1) as JSON or as a path, and SHALL
return its fields and the zero-based `index` of the reviewed record. When a template is given, each comment SHALL also
hold the text of each of its template lines, or `null` for a line the template doesn't have. The tool SHALL be
read-only. A review it can't read completely SHALL give a tool error naming the field, never a partial result.

#### Scenario: Comments with their template lines
- **WHEN** `review` is called with a `reviewPath` whose comment names line 59 and record 1, and a `templatePath`
- **THEN** the result holds `index` 0 and the comment with its page, box, data paths and text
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
