# template-strictness Specification

## Purpose
TBD - created by archiving change strict-templates. Update Purpose after archive.
## Requirements
### Requirement: Conditions on missing fields fail
A `::: if` condition on a field that is missing from the record SHALL fail with a `DocumentTemplateException`
naming the template, line, record and field. An array field SHALL be true when it has at least one element.

#### Scenario: Missing field
- **WHEN** a template has `::: if discount` and a record has no `discount` field
- **THEN** rendering fails naming the line, the record and `discount`

#### Scenario: Empty array
- **WHEN** a template has `::: if items` and the record has `"items": []`
- **THEN** the block is left out

### Requirement: Data-driven asset paths stay inside the asset root
An image path taken from record data SHALL resolve inside the asset root; a path that escapes it SHALL fail
validation naming the record and the path.

#### Scenario: Path escaping the root
- **WHEN** a record sets `"logo": "../../secret.png"` and the template uses it as an image source
- **THEN** validation fails naming the record and the path

### Requirement: Headings stay with the following block
A heading SHALL NOT be the last item on a page when the first line of the block after it fits on the next page.

#### Scenario: Heading at the bottom of a page
- **WHEN** a heading fits on a page but the first line of the paragraph after it doesn't
- **THEN** the heading moves to the next page with the paragraph

