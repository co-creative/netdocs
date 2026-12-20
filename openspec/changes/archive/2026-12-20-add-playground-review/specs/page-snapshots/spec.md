## MODIFIED Requirements

### Requirement: Approval
`template snapshot ... --approve` SHALL replace each approved page with its received page, add added pages, delete
removed pages and delete every `.received.svg` in the approved folder and `review.html`, then return 0. Without
`--approve` the command SHALL never change an approved file. The approved folder belongs to one snapshot run (one
template and data): an approved page of a name the run doesn't render, a record that left the data, SHALL be reported
as removed and deleted on approval. Files that aren't pages (`<name>.page-<n>.svg` or `.received.svg`) SHALL stay.

#### Scenario: Approve a change
- **WHEN** a change is reviewed and `--approve` is given
- **THEN** the approved folder holds the new pages only, and a second run without `--approve` returns 0

#### Scenario: A record leaves the data
- **WHEN** the pages of records R1 and R2 are approved and R2 is removed from the data
- **THEN** a run reports `R2.page-1.svg` as removed and returns 1, and `--approve` deletes it
