## ADDED Requirements

### Requirement: Hyphenation settings
`theme.hyphenate` and `hyphenate` in every text style SHALL take `true` (the language of the culture), `false` or a
language with patterns: `nl`, `fr`, `de` or `en`, with or without a region. A style SHALL win over the theme, and
`true` in a style SHALL use the theme's language when the theme names one. The theme's value SHALL NOT apply to headings.
A brand file MAY set both keys. Another value, or `true` with a culture that has no patterns or without a culture, SHALL
fail with a message naming the key and the languages.

#### Scenario: Language of the culture
- **WHEN** `culture` is `nl-BE` and `theme.hyphenate` is `true`
- **THEN** paragraphs are hyphenated with the Dutch patterns

#### Scenario: Language without patterns
- **WHEN** `theme.hyphenate` is `es`
- **THEN** parsing fails with a message naming `theme.hyphenate`, its line and the languages

#### Scenario: No culture
- **WHEN** `theme.hyphenate` is `true` and neither the template nor the render settings set a culture
- **THEN** rendering fails with a message that asks for a culture or a language

#### Scenario: A style turns it off
- **WHEN** `theme.hyphenate` is `nl` and `styles.quote.hyphenate` is `false`
- **THEN** paragraphs are hyphenated and quotes are not
