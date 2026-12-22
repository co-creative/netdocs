# page-snapshots Specification

## Purpose
TBD - created by archiving change add-page-snapshots. Update Purpose after archive.

## Requirements

### Requirement: SVG pages
The library SHALL write each laid-out page of a record as a self-contained SVG document of the page's size in points,
from the same layout as the PDF: text runs as `<text>` at their positions with their font, size and colour; declared
TrueType fonts embedded as `@font-face` data of the glyphs used; standard fonts named by a generic family (`sans-serif`,
`serif`, `monospace`); images embedded inline; lines and rectangles as shapes; link areas as `<a>`. The SVG SHALL
reference no external file and be byte-deterministic.

#### Scenario: Same text as the PDF
- **WHEN** a record renders to two pages
- **THEN** there are two SVG pages, and each page's `<text>` content equals the text PdfPig reads from the same PDF
  page

#### Scenario: Deterministic SVG
- **WHEN** the same record is rendered to SVG on Windows and on Linux
- **THEN** the SVG pages are byte-identical

### Requirement: Snapshot comparison
`template snapshot --template <t> --data <d> --approved <dir>` SHALL render every record's pages as SVG, name them
`<name>.page-<n>.svg` (name from `--name`, as for `render`; without `--name` the template's file
name, followed by `-<record>` when there are several records), and compare each with the file of that name in `<dir>`.
Each page SHALL be unchanged (identical bytes), changed, added (no approved file) or removed (an approved file of
that record with no page). For changed and added pages it SHALL write `<name>.page-<n>.received.svg` in `<dir>`,
replacing an earlier one; it SHALL write no other file there except `review.html`, and SHALL delete received files
left from an earlier run for pages that are now unchanged. It SHALL return 0 when every page is unchanged and 1 otherwise,
printing one line per page that is not unchanged.

#### Scenario: Nothing changed
- **WHEN** the snapshots of the invoice example are approved and the template is unchanged
- **THEN** the command prints a summary, writes no file and returns 0

#### Scenario: A change in the footer
- **WHEN** the footer text changes
- **THEN** every page is reported changed, a `.received.svg` is written for each, `review.html` is written and the exit
  code is 1

#### Scenario: Several records without a name
- **WHEN** `template snapshot` runs on two records without `--name`
- **THEN** the pages are named `invoice-1.page-1.svg` and `invoice-2.page-1.svg`

### Requirement: Review page
When any page is not unchanged, the command SHALL write `review.html` in the approved folder: a static page with no
external resources that shows, per changed page, the approved and received page side by side and an overlay of the
two, lists added and removed pages, and folds unchanged pages. It SHALL list the layout events of each changed page
when `add-layout-report` is available.

#### Scenario: Review page opens offline
- **WHEN** `review.html` is opened in a browser with no network
- **THEN** all pages show, with the declared fonts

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
