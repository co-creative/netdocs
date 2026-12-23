## ADDED Requirements

### Requirement: Document outline
With headings for the outline, the writer SHALL write an `/Outlines` tree, items nested by level, each with its
title as a text string and a destination at its heading, and the catalog SHALL ask the viewer to show the outline
(`/PageMode /UseOutlines`).

#### Scenario: Non-ASCII titles
- **WHEN** a heading in the outline is "Geld én krediet"
- **THEN** the outline item's title reads "Geld én krediet" in a PDF reader

### Requirement: CFF font embedding
An OpenType font with CFF outlines SHALL be embedded whole as a `FontFile3` of subtype `OpenType` under a
CIDFontType0 descendant with Identity-H, CIDs equal to glyph ids, with widths and a `ToUnicode` map as for TrueType.

#### Scenario: Text extraction
- **WHEN** a document in a CFF font is read back
- **THEN** the extracted text equals the input
