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

### Requirement: Document outline
With headings for the outline, the writer SHALL write an `/Outlines` tree, items nested by level, each with its
title as a text string and a destination at its heading, and the catalog SHALL ask the viewer to show the outline
(`/PageMode /UseOutlines`).

#### Scenario: Non-ASCII titles
- **WHEN** a heading in the outline is "Geld én krediet"
- **THEN** the outline item's title reads "Geld én krediet" in a PDF reader

### Requirement: CFF font embedding
An OpenType font with CFF outlines SHALL be embedded as a `FontFile3` of subtype `OpenType` under a CIDFontType0
descendant with Identity-H, CIDs equal to glyph ids, with widths and a `ToUnicode` map as for TrueType. It SHALL be a
subset with only the outlines and subroutines the document uses, its name preceded by a subset tag. A font that forbids
subsetting, or whose used outlines can't be followed with certainty, SHALL be embedded whole.

#### Scenario: Text extraction
- **WHEN** a document in a CFF font is read back
- **THEN** the extracted text equals the input

#### Scenario: Subset
- **WHEN** a document uses three letters of a CFF font
- **THEN** the embedded program has the outlines of those letters and `.notdef`, and the page looks as with the whole font

#### Scenario: Subsetting forbidden
- **WHEN** the font's OS/2 `fsType` forbids subsetting
- **THEN** the font is embedded whole, without a subset tag
