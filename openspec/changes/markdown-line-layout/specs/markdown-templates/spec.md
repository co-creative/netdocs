## ADDED Requirements

### Requirement: Line breaks and blank lines as typed
By default a newline inside a paragraph, heading, `:::paragraph` body, list item or block quote SHALL render as a
line break, and each blank line beyond the first between two blocks SHALL add vertical space of one body line
(the regular face at `theme.fontSize`). The front matter SHALL accept `markdown.breaks` (`true` by default, `false`
renders a newline as a space) and `markdown.blankLines` (`space` by default, `collapse` makes any number of blank
lines one gap). Only empty or whitespace-only source lines SHALL count as blank lines: a link reference definition
between two blocks adds no space. With `markdown.breaks: true`, a source line that holds only placeholders and binds
to empty text SHALL be left out together with its line break, so an empty optional field leaves no gap. Any other
value of the settings SHALL fail parsing naming the line. Parsing SHALL remain CommonMark 0.31.2: the
settings change only rendering. Extra space SHALL NOT be added at the top of a page, nor before the first block or
after the last.

#### Scenario: Two placeholders on two lines
- **WHEN** a paragraph reads `{{ invoice.number }}` on one line and `{{ invoice.date }}` on the next
- **THEN** the number and the date print on two lines

#### Scenario: CommonMark line breaks
- **WHEN** the front matter sets `markdown.breaks: false` and a paragraph has two source lines
- **THEN** the lines print joined by a space, wrapped to the width

#### Scenario: Three blank lines
- **WHEN** two paragraphs are separated by three blank lines
- **THEN** the gap between them is the paragraph gap plus two body lines

#### Scenario: Link reference definitions aren't blank lines
- **WHEN** two paragraphs are separated by a blank line, a link reference definition and a blank line
- **THEN** the gap between them is the paragraph gap

#### Scenario: Empty address line
- **WHEN** an address paragraph has the lines `{{ street }}`, `{{ street2 }}` and `{{ city }}`, and `street2` is empty
- **THEN** the street and the city print on two consecutive lines

#### Scenario: Collapsed blank lines
- **WHEN** the front matter sets `markdown.blankLines: collapse` and two paragraphs are separated by three blank lines
- **THEN** the gap between them is the paragraph gap

#### Scenario: Space at a page break
- **WHEN** the extra space of blank lines falls where a new page starts
- **THEN** the next block starts at the top margin of the new page

#### Scenario: Justified lines before a break
- **WHEN** a justified paragraph has a newline in its source
- **THEN** the line before the newline is not stretched

#### Scenario: Unknown setting
- **WHEN** the front matter sets `markdown.breaks: sometimes`
- **THEN** parsing fails naming `markdown.breaks` and its line

#### Scenario: Conformance unchanged
- **WHEN** the CommonMark 0.31.2 examples are parsed
- **THEN** every example still gives the specified structure
