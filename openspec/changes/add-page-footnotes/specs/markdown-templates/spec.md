## ADDED Requirements

### Requirement: Footnotes at the bottom of the page
With `page.footnotes: true` every note SHALL print at the bottom of the page instead of as an endnote, and a
`:::footnotes` directive SHALL fail with its line. A brand file MAY set the key.

#### Scenario: Directive without purpose
- **WHEN** `page.footnotes` is `true` and the body has `:::footnotes`
- **THEN** parsing fails with a message naming `page.footnotes` and the directive's line

### Requirement: Footnote style
`styles.footnote` SHALL take the text properties and set the look of every note and its number. Without it a note at the
bottom of the page SHALL be 0.85 times the paragraph size, and endnotes SHALL keep the `list` style.

#### Scenario: Smaller endnotes
- **WHEN** `styles.footnote.fontSize` is 8 and `page.footnotes` is not set
- **THEN** the endnotes and their numbers print at 8 pt
