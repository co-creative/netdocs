## ADDED Requirements

### Requirement: Even spacing
With `evenSpacing` the lines of a justified paragraph SHALL be broken so that the sum of the squared stretch per space, with a cost for
each hyphen and without the last line, is the smallest possible. The rules for hyphenation SHALL stay the same. Without it the breaks
SHALL be those of filling line by line.

#### Scenario: A wide gap spread out
- **WHEN** filling line by line gives a tight line followed by one with wide gaps, and moving a word down evens them
- **THEN** with `evenSpacing` the word is on the next line

#### Scenario: Off by default
- **WHEN** a template doesn't set `evenSpacing`
- **THEN** its PDF has the same bytes as before
