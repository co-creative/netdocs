## ADDED Requirements

### Requirement: Running headers
A heading token in a band SHALL print the first heading of that level that starts on the page, else the last one
before it; a level-1 heading SHALL clear `{h2}`. The band SHALL reserve room for the widest heading of each level, so
the body has the same top on every page.

#### Scenario: Section cleared by a new chapter
- **WHEN** `theme.headerText` is `"{h2}"` and page 7 starts chapter 2 before any of its sections
- **THEN** page 7's header is empty

### Requirement: Mirrored margins
With facing pages, the flow content and the bands of every even page SHALL be shifted right by the difference
between the right and the left margin; positioned blocks SHALL keep their page coordinates.

#### Scenario: Inner margin
- **WHEN** `page.facingPages` is true, `marginLeftCm` is 2.5 and `marginRightCm` is 1.5
- **THEN** body text starts 2.5 cm from the left edge on page 1 and 1.5 cm from it on page 2
