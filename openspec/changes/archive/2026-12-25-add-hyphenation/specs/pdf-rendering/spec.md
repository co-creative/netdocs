## ADDED Requirements

### Requirement: Automatic hyphenation
In hyphenated text, a word that doesn't fit on its line SHALL break, with a hyphen, at the last point the language's
patterns allow that fits, with at least two letters before and three after it. A word with a soft hyphen SHALL break only
there. Words with characters other than letters, apostrophes and hyphens between their first and last letter, parts with
a capital after the first letter, and words with a code span SHALL NOT be hyphenated. No more than three lines in a row
SHALL end in an automatic hyphen, unless a word is wider than its line. Table cells, code blocks, the table of contents,
headers and footers SHALL NOT be hyphenated. Without the setting the output SHALL be unchanged.

#### Scenario: Dutch compound
- **WHEN** Dutch text is hyphenated and `verantwoordelijkheid` doesn't fit on the line
- **THEN** the line ends in a part such as `verantwoorde-` and the next line starts with the rest

#### Scenario: Typed soft hyphen
- **WHEN** a word has one soft hyphen and its text is hyphenated
- **THEN** the word breaks at that soft hyphen or not at all

#### Scenario: Address
- **WHEN** `www.voorbeeldwebsite.be` doesn't fit on the line
- **THEN** it moves to the next line whole

#### Scenario: Value from the data
- **WHEN** a value bound from a placeholder is hyphenated
- **THEN** the layout report gives each part its data path, without the added hyphen
