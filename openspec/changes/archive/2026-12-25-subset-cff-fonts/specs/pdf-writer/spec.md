## MODIFIED Requirements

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
