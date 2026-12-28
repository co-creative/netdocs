## ADDED Requirements
### Requirement: Bounded allocations
What a render allocates SHALL be kept within a limit for a one-page invoice with embedded fonts, a report of about 20 pages and a table of
10,000 rows, checked by tests. Reducing it SHALL NOT change a byte of the output. Memory kept between renders SHALL be limited to what
belongs to the template and buffers of at most 1 MB each.

#### Scenario: More allocated than before
- **WHEN** a change makes the invoice allocate more than its limit
- **THEN** a test fails with the number of bytes and the limit

#### Scenario: Parallel renders
- **WHEN** 24 threads render different records with one `DocumentTemplate`
- **THEN** each PDF has the same bytes as when it is rendered alone
