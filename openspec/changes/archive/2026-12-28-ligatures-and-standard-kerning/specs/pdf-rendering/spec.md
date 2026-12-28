## MODIFIED Requirements

### Requirement: Pair kerning
Text in a declared font SHALL be kerned with the pairs of the font's `GPOS` `kern` feature, or without one of its `kern` table. With
`theme.kernStandardFonts` Helvetica and Times SHALL be kerned with the pairs of Adobe's font metrics; without it the standard fonts SHALL
NOT be kerned. Measuring, line breaking, the PDF and the SVG pages SHALL use the same values. A pair with a space, a fixed-pitch font and a
pair over two faces SHALL NOT be kerned. A damaged table SHALL give no kerning and no error.

#### Scenario: A kerned word
- **WHEN** "AVATAR" is set in Lato
- **THEN** the `V` starts closer to the `A` than the `A`'s advance width, by the value in the font, and the extracted text is "AVATAR"

#### Scenario: Line breaking
- **WHEN** a word fits the line only with its kerning
- **THEN** it isn't broken

#### Scenario: A standard font
- **WHEN** "AVATAR" is set in Helvetica with `kernStandardFonts: true`
- **THEN** its width is smaller by the pairs in Adobe's metrics, and the extracted text is "AVATAR"

## ADDED Requirements

### Requirement: Ligatures
With `theme.ligatures` text in a declared font SHALL use the Latin ligatures of the font's `GSUB` `liga` feature, in measuring, line breaking,
the PDF and the SVG pages alike. Code, fixed-pitch fonts and letters in two styles SHALL NOT be joined. The extracted text SHALL have the
letters. A damaged table SHALL give no ligatures and no error.

#### Scenario: A ligature
- **WHEN** "office" is set with `ligatures: true` in a font with an `ffi` ligature
- **THEN** the PDF shows one glyph for `ffi` and the extracted text is "office"

#### Scenario: A break inside
- **WHEN** a soft hyphen in "of-fice" breaks the word
- **THEN** the lines are "of-" and "fice", each with its own letters
