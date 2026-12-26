## ADDED Requirements

### Requirement: Page break settings
The styles `paragraph`, `list`, `quote` and `code` and the directives `:::paragraph` and `:::table` SHALL accept `keepTogether`
(`true` or `false`), and `:::paragraph` and `:::image` SHALL accept `keepWithNext`; neither directive attribute SHALL be accepted with a fixed
position. The styles `heading` and `h1` to `h5` SHALL accept `pageBreakBefore`: `true` starts a new page, `right` a right-hand (odd)
page and `left` a left-hand (even) one, with a blank page without bands in between where needed, and `false`, the default,
nothing. A heading at the top of an empty page on the right side SHALL NOT start another one, and `spaceBefore` SHALL
count at the top of the page such a heading starts.

#### Scenario: Chapters
- **WHEN** `styles.h1` sets `pageBreakBefore: right` and `spaceBefore: 4` and the chapter before ends on page 3
- **THEN** page 4 is blank and the heading is on page 5, 4 cm below the top margin

#### Scenario: First chapter
- **WHEN** the document starts with such a heading
- **THEN** it is on page 1

#### Scenario: Unknown side
- **WHEN** a template sets `styles.h1.pageBreakBefore: odd`
- **THEN** parsing fails, naming the key and the values
