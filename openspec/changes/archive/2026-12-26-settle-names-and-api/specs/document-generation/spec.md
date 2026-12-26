## ADDED Requirements

### Requirement: Public API shape
Every public type SHALL be in the namespace `Net.Code.Pdf.Templating`. Types that only the library produces (reports, diagnostics,
warnings, fixes, validation results, rendered documents) SHALL have no public constructor, so that a property can be added
without breaking callers.

#### Scenario: One using line
- **WHEN** a program uses `DocumentTemplate`, `RenderSettings` and `DirectoryAssetProvider`
- **THEN** `using Net.Code.Pdf.Templating;` is enough

### Requirement: Validation diagnostics
`DocumentTemplate.Validate` SHALL give each error both as text and as a diagnostic with its code, message and template line.

#### Scenario: Missing field
- **WHEN** a sample record lacks a required field used on line 12
- **THEN** the result has a diagnostic with line 12 and the message
