## ADDED Requirements

### Requirement: Running header tokens
A header or footer text SHALL replace `{h1}` and `{h2}` with the title of the page's level-1 and level-2 heading,
and `{page}` and `{pages}` with the page number and the page count. This holds for `theme.headerText`,
`theme.footerText`, `theme.firstPageHeaderText` and `theme.firstPageFooterText`.

#### Scenario: Chapter title in the header
- **WHEN** `theme.headerText` is `"{h1}"` and the chapter "Paper" starts on page 4 and runs to page 6
- **THEN** pages 4, 5 and 6 show "Paper" in the header

#### Scenario: Page number in the header
- **WHEN** `theme.headerText` is `"{h1} · {page}"` and `theme.pageNumberText` is `""`
- **THEN** each page shows its chapter and number in the header and no page number in the footer

### Requirement: Page directive
A `:::page` directive SHALL take `header`, `footer` and `pageNumber` (`true` or `false`) and no body, and SHALL apply
them to the page the layout is on when it reaches the directive.

#### Scenario: Title page without page number
- **WHEN** the template starts with `:::page footer=false` followed by the title
- **THEN** page 1 has no footer text and no page number, and page 2 is numbered 2

### Requirement: Facing pages
`page.facingPages: true` SHALL make `marginLeftCm` the inner and `marginRightCm` the outer margin, page 1 a
right-hand page; `:::pageBreak` SHALL take `side` (`right` or `left`).

#### Scenario: Chapter on a right-hand page
- **WHEN** page 3 ends with `:::pageBreak side=right`
- **THEN** page 4 is blank, without header, footer or page number, and the next content starts on page 5
