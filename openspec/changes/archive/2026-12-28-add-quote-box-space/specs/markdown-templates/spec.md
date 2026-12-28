## ADDED Requirements

### Requirement: Space around a quote
`styles.quote` SHALL accept `boxSpaceBefore` and `boxSpaceAfter` (cm, zero or more): space above the first and below the
last block of every quote, whatever those blocks are, outside its background, border and padding, and added to the
blocks' own space. The space before SHALL be left out at the top of a page and SHALL stay when a floating figure before the
quote moves to a later page. Where a quote starts or ends together with the quote around it, only the outer one's space
SHALL count. Setting only these properties SHALL NOT turn the quote's rule into a box. Without them the output SHALL be
unchanged.

#### Scenario: A quote that starts with a heading
- **WHEN** `styles.quote` is `{ background: "#EEEEEE", padding: 0.2, boxSpaceBefore: 0.5 }` and a quote holds a heading and two paragraphs
- **THEN** the box starts 0.5 cm lower than without the property, and the blocks in it stand as close together as without it

#### Scenario: After a figure that floats away
- **WHEN** a floating figure between a paragraph and such a quote moves to the next page
- **THEN** 0.5 cm stays between the paragraph and the box

#### Scenario: Negative space
- **WHEN** `styles.quote.boxSpaceBefore` is `-1`
- **THEN** parsing fails with a message naming `styles.quote.boxSpaceBefore` and its line
