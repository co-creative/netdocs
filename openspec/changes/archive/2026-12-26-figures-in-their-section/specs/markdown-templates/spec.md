## ADDED Requirements

### Requirement: Figures in their section
`:::image float=section` SHALL float as `float=true` does, but SHALL be placed before the next heading of the level of the section it
is in, or of a higher level; a deeper heading SHALL NOT wait for it. `float` on an image that a `:::group` or `:::column` keeps with
other blocks SHALL give a `FLOAT_IGNORED` warning.

#### Scenario: Next section
- **WHEN** a figure under `## One` doesn't fit on the page and `## Two` follows
- **THEN** the figure is at the top of the next page and "Two" is below it

#### Scenario: Subsection
- **WHEN** `### Detail` follows the figure first
- **THEN** "Detail" fills the page before the figure

### Requirement: Image style
`styles.image` SHALL set the `alignment`, `spaceBefore` and `spaceAfter` of images in the flow, and `:::image` SHALL take the same
properties over it. The space after a figure with a caption SHALL be below the caption.

#### Scenario: Figure without a caption
- **WHEN** the style is `image: { spaceAfter: 0.6 }` and an image has no caption
- **THEN** the block after it starts 0.6 cm below the image

### Requirement: One block that differs from its style
`:::divider` SHALL draw a divider with the properties of `styles.divider` it sets over that style. `:::paragraph` SHALL take
`firstLineIndent` over the paragraph style's.

#### Scenario: No indent
- **WHEN** the paragraph style has `firstLineIndent: 0.5` and a `:::paragraph firstLineIndent=0` follows a paragraph
- **THEN** its first line starts at the margin

### Requirement: A page with a positioned block isn't empty
A heading with `pageBreakBefore` SHALL start a new page when the current page holds a block at a fixed position, unless that block
repeats on every page.

#### Scenario: Title page
- **WHEN** a page holds only a title in a positioned `:::paragraph`, and `# Contents` has `pageBreakBefore: true`
- **THEN** "Contents" is on the next page
