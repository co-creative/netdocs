## MODIFIED Requirements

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
