## ADDED Requirements

### Requirement: Default space before headings
Without `spaceBefore` in its styles a heading SHALL have 0.5 cm before it for `h1`, 0.4 cm for `h2`, 0.3 cm for `h3` and 0.2 cm for `h4`
to `h6`, left out at the top of a page, also when the heading starts the page with `pageBreakBefore`.

#### Scenario: A heading below a paragraph
- **WHEN** a `##` heading follows a paragraph and no style sets its space
- **THEN** 0.4 cm is added to the space after the paragraph

#### Scenario: The old look
- **WHEN** `styles.heading.spaceBefore` is 0
- **THEN** no space is added
