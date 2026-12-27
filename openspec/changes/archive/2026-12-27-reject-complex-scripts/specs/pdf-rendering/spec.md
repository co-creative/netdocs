## ADDED Requirements

### Requirement: Scripts the layout can't set
Text in a script that runs from right to left or needs shaping (Hebrew, Arabic, Syriac, Thaana, N'Ko, the Indic scripts, Thai,
Lao, Tibetan, Myanmar, Khmer, Mongolian and the like) SHALL fail validation or rendering with an error naming the
script, the character, the template line and the field, also when a declared or fallback font has the glyphs. Currency signs
SHALL be accepted wherever they are encoded.

#### Scenario: Arabic from the data
- **WHEN** a declared font has Arabic letters and the field `name` holds an Arabic word
- **THEN** rendering fails with "in 'name' is Arabic text, which isn't supported" and the line of the placeholder

#### Scenario: Baht sign
- **WHEN** a declared font has `฿` and a field holds "฿ 100"
- **THEN** the document renders
