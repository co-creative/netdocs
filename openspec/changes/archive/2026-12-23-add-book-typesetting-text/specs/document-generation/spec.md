## ADDED Requirements

### Requirement: Rendering without data
`netpdf template render`, `check`, `snapshot` and `layout` SHALL accept a missing `--data`, and then render one empty
record, as with the data `[{}]`.

#### Scenario: A book
- **WHEN** `netpdf template render --template book.md --output book.pdf` runs without `--data`
- **THEN** it writes book.pdf from one empty record and exits with 0
