## ADDED Requirements

### Requirement: First-line indent
A paragraph SHALL indent its first line by `styles.paragraph.firstLineIndent` when it directly follows another
paragraph in the same containers; the first paragraph after a heading, list, quote, image, table, code block, divider
or directive SHALL NOT be indented.

#### Scenario: Book paragraphs
- **WHEN** `styles.paragraph.firstLineIndent` is 0.5 and a heading is followed by two paragraphs
- **THEN** the first paragraph starts at the margin and the second paragraph's first line starts 0.5 cm in

### Requirement: Boxed quotes
A block quote SHALL be drawn with the left rule by default. With `styles.quote.background` it SHALL be filled behind
its text; with `border: box` framed on four sides, with `border: none` drawn without a rule; `borderColor` SHALL set
the colour of the rule or frame (the accent colour by default) and `padding` the space between the text and the box.
A quote split over pages SHALL get its box on each page.

#### Scenario: Side note
- **WHEN** `styles.quote` sets `background: "#F4EEF6"`, `border: none` and `padding: 0.3`
- **THEN** each block quote prints on a filled box with 0.3 cm between the box's edges and the text
