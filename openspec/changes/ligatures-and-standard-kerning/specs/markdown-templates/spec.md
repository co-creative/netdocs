## ADDED Requirements

### Requirement: Settings for ligatures and kerning
`theme.ligatures` and `theme.kernStandardFonts` SHALL take `true` or `false`, with `false` as the default. A brand file SHALL be able to set
them.

#### Scenario: Default
- **WHEN** a template sets neither
- **THEN** its PDF has the same bytes as before
