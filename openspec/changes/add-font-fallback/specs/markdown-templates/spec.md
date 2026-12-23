## ADDED Requirements

### Requirement: Fallback fonts
`theme.fallbackFonts` SHALL take a list of declared font families (`[Name, "Other Name"]`, or one name). A name that
is not a declared family SHALL fail validation with its index. A brand file MAY set it; the template's list SHALL
replace the brand's.

#### Scenario: Unknown fallback
- **WHEN** `theme.fallbackFonts` is `[Missing]` and no family `Missing` is declared
- **THEN** validation fails with a message naming `theme.fallbackFonts[0]` and `Missing`

#### Scenario: Standard font as fallback
- **WHEN** `theme.fallbackFonts` is `[Times]`
- **THEN** validation fails: a fallback must be a declared family
