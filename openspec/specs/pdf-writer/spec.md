# pdf-writer Specification

## Purpose
TBD - created by archiving change own-pdf-writer. Update Purpose after archive.
## Requirements
### Requirement: No third-party PDF dependency
The `Net.Code.Pdf.Templating` package SHALL NOT depend on a third-party PDF library.

#### Scenario: Package dependencies
- **WHEN** the package is packed
- **THEN** its dependency list contains no PDF library

### Requirement: Unlimited characters per embedded font
Text in a declared TrueType font SHALL render any number of distinct characters, including characters outside the
Basic Multilingual Plane that the font holds, embedding each font face once as a subset, and SHALL extract as the
original text.

#### Scenario: Many distinct characters
- **WHEN** a paragraph uses 600 distinct characters of one declared font
- **THEN** the PDF embeds that face once, and extracting the text gives the paragraph back

#### Scenario: Character outside the BMP
- **WHEN** the text holds U+1D400 and the declared font has a glyph for it
- **THEN** the character renders and extracts as U+1D400

### Requirement: WinAnsi in standard fonts
Text set in a standard font SHALL accept every character of the WinAnsi encoding and extract as the original text;
validation SHALL reject other characters, naming the field and character.

#### Scenario: Accents and euro sign in Helvetica
- **WHEN** a paragraph "Café – 12 €" is set in Helvetica
- **THEN** the PDF shows it and extracting the text gives "Café – 12 €"

