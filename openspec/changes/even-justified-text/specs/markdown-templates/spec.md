## ADDED Requirements

### Requirement: The evenSpacing property
`theme.evenSpacing` and `evenSpacing` in the styles of headings, paragraphs, quotes, lists, captions and notes SHALL take `true` or `false`;
the style SHALL win over the theme. The default SHALL be `false`.

#### Scenario: A style without it
- **WHEN** the theme sets `evenSpacing: true` and `styles.quote` sets it to `false`
- **THEN** quotes are filled line by line
