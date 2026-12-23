## ADDED Requirements

### Requirement: Typesetting styles
The front matter SHALL accept `theme.lineHeight`, a multiple of the font size from 1 to 3, as the line height of
every heading, paragraph, list item, quote, caption, table of contents entry and note, and `lineHeight` on the styles
`heading`, `h1` to `h5`, `paragraph`, `list`, `quote` and `caption`, which wins over the theme's. `styles.paragraph`
SHALL accept `firstLineIndent` (cm, zero or more). `styles.quote` SHALL accept `background` and `borderColor`
(`#RRGGBB`), `border` (`left`, `box` or `none`) and `padding` (cm, zero or more). A value out of range SHALL fail
parsing with its line. Without these keys the output SHALL be unchanged.

#### Scenario: Book leading
- **WHEN** a template sets `theme.fontSize: 10` and `theme.lineHeight: 1.4`
- **THEN** consecutive lines of a paragraph are 14 pt apart

#### Scenario: Out of range
- **WHEN** a template sets `theme.lineHeight: 5`
- **THEN** parsing fails stating that lineHeight takes a number from 1 to 3

### Requirement: Image captions
An image written `![alt](path "Caption")` SHALL print its title as a caption under it, in the `caption` style (by
default 0.85 times the body size), on the same page as the image. The `styles` section SHALL accept `caption` with the
properties of `paragraph`. An image without a title SHALL print as before.

#### Scenario: Caption
- **WHEN** a template has `![Growth](growth.png "Figure 1. Growth since 1990")`
- **THEN** the PDF shows "Figure 1. Growth since 1990" directly under the image, smaller than the body text

#### Scenario: Caption keeps with its image
- **WHEN** an image with a caption fits at the bottom of a page but its caption doesn't
- **THEN** the image and the caption both start the next page
