## ADDED Requirements

### Requirement: Target frameworks of the library
The package `Net.Code.Pdf.Templating` SHALL hold builds for .NET 10 and .NET 11 that render the same bytes for the same template,
record, assets and settings.

#### Scenario: An application on .NET 10
- **WHEN** the book example renders with the .NET 10 build on the .NET 10 runtime
- **THEN** the PDF equals the one of the .NET 11 build byte for byte
