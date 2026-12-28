## ADDED Requirements

### Requirement: The splitRows attribute
`:::table` SHALL take `splitRows` with `true` or `false` (the default). Another value SHALL fail parsing with its line.

#### Scenario: Wrong value
- **WHEN** a template has `:::table splitRows=maybe`
- **THEN** parsing fails and names the line
