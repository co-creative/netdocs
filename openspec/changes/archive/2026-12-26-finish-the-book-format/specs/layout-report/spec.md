## ADDED Requirements

### Requirement: Caption kind
An image's caption SHALL be a block of kind `caption` in the layout report.

#### Scenario: Captioned image
- **WHEN** a template has a `:::image` with a body
- **THEN** the report lists an `image` and a `caption`
