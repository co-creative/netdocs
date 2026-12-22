## MODIFIED Requirements

### Requirement: Layout report in the CLI
`template render --report <path>` SHALL write one report per output file, named after the PDF with `.layout.json`
(a file path for one record, a directory for several), under the same `--force` rule as the PDFs.
`template layout --template <t> --data <d> [--record <n>]` SHALL print the report of one record (the first by
default, `--record` counting from 1) to stdout and write no file. Both return exit code 1 with the message on stderr when rendering fails.

#### Scenario: Report next to the PDF
- **WHEN** `template render --template invoice.md --data one.json --output invoice.pdf --report invoice.layout.json`
  runs
- **THEN** both files are written and the command returns 0

#### Scenario: Existing report without force
- **WHEN** the report file already exists and `--force` is not given
- **THEN** the command writes nothing and returns 1

#### Scenario: Second record
- **WHEN** `template layout --template invoice.md --data invoices.json --record 2` runs
- **THEN** it prints the report of the second record

#### Scenario: Record outside the data
- **WHEN** `--record 0`, or a number above the number of records, is given
- **THEN** it returns 1 and names the number of records, counted from 1
