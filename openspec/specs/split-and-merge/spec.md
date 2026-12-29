# split-and-merge Specification

## Purpose
What `netpdf merge` and `netpdf split` keep of the PDFs they copy pages from.

## Requirements

### Requirement: Shared objects once
`netpdf merge` SHALL write objects with the same content, such as a logo or a font subset, once for all inputs, and SHALL accept documents in which
several pages show the same content.

#### Scenario: The same logo
- **WHEN** 500 invoices with the same logo are merged
- **THEN** the output has the image once and the pages look the same

### Requirement: Links of copied pages
`netpdf merge` and `netpdf split` SHALL keep links to the web and links to a page. A link to a page SHALL go to the copy of that page from the same
input. When that page isn't in the output, the link SHALL be left out, and no part of that page SHALL be in the output.

#### Scenario: Merge
- **WHEN** two documents of three pages are merged and page 1 of the second links to its page 2
- **THEN** page 4 of the output links to page 5

#### Scenario: Split
- **WHEN** page 1 links to page 3 and is split off alone
- **THEN** the output has one page object and no link to a page
