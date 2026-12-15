## MODIFIED Requirements

### Requirement: Table header and borders
The `:::table` directive around a pipe table SHALL accept `header=false` to hide the header row (whose cells may
then be empty) and `borders=grid|rows|none` (default `grid`). These options SHALL apply to static and data-driven
tables alike.

#### Scenario: Totals block
- **WHEN** `:::table header=false borders=none` wraps a two-column pipe table with an empty header row and the rows
  subtotal, VAT and total
- **THEN** the PDF shows the rows without a header row and without cell borders
