## ADDED Requirements

### Requirement: Pair kerning
Text in a declared font SHALL be kerned with the pairs of the font's `GPOS` `kern` feature, or without one of its `kern` table. Measuring,
line breaking, the PDF and the SVG pages SHALL use the same values. A pair with a space, a fixed-pitch font, a pair over two faces and
the standard fonts SHALL NOT be kerned. A damaged table SHALL give no kerning and no error.

#### Scenario: A kerned word
- **WHEN** "AVATAR" is set in Lato
- **THEN** the `V` starts closer to the `A` than the `A`'s advance width, by the value in the font, and the extracted text is "AVATAR"

#### Scenario: Line breaking
- **WHEN** a word fits the line only with its kerning
- **THEN** it isn't broken
