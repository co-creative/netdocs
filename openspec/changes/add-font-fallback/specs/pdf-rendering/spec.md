## ADDED Requirements

### Requirement: Per-character font fallback
A character the face of its text has no glyph for SHALL be set in the first family of `theme.fallbackFonts` that
has it, in the same bold and italic; the other characters SHALL keep their face. This SHALL hold for all text,
including headers, footers, page numbers, the table of contents, list markers and code blocks. Spaces, tabs, line
breaks and soft hyphens SHALL stay in the text's face. The line height SHALL NOT change because of a fallback glyph.

#### Scenario: Subscript from a fallback font
- **WHEN** the body font lacks `₂`, `theme.fallbackFonts` is `[IBM Plex Sans]`, and a paragraph contains `CO₂`
- **THEN** `CO` is written in the body font and `₂` in IBM Plex Sans, and the text reads `CO₂`

#### Scenario: No font has the character
- **WHEN** neither the body font nor any fallback has a character of a data value
- **THEN** rendering fails with the template line and the data path of the value

#### Scenario: Standard body font
- **WHEN** the body font is Helvetica, `theme.fallbackFonts` is `[IBM Plex Sans]`, and the text contains `≈`
- **THEN** validation passes and `≈` is written in IBM Plex Sans
