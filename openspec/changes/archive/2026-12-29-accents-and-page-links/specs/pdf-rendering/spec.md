## ADDED Requirements
### Requirement: Characters written in parts
Text with a character written as a base character and combining marks SHALL be laid out, measured and written as the composed character of Unicode's
normalization form C when the font of the text has a glyph for it. When the font has the parts but not the composed character, the parts SHALL be
kept. When it has neither, the composed character SHALL be taken from a fallback font that has it.

#### Scenario: Name from macOS
- **WHEN** a record has the name `Zoe` followed by U+0308
- **THEN** the PDF has the same bytes as with the name `Zoë`, also in tables, code, headers and the text of an SVG

#### Scenario: Font with only the parts
- **WHEN** the font has glyphs for `e` and U+0301 but not for `é`
- **THEN** the document renders with both glyphs, as before

#### Scenario: No composed character
- **WHEN** the text has `q` followed by U+0303 and the font has no glyph for U+0303
- **THEN** the error names U+0303 and the field
