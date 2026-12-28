## ADDED Requirements

### Requirement: Marks that fit their page
The layout SHALL give two different notes on one page different marks, also when a note starts on the page after its reference, and the
same note one mark on a page. The marks in a repeated table header SHALL NOT be used for other notes on its page. When a longer mark moves its reference to another page, the document SHALL be laid out again until the marks
fit their pages, in a limited number of layouts.

#### Scenario: A mark that moves its own line
- **WHEN** the second mark of a page moves its line to the next page, where one asterisk would let it move back
- **THEN** the layout ends, and no page has two notes with the same mark
