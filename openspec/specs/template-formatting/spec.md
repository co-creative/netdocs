# template-formatting Specification

## Purpose
Lets template authors format numbers, amounts, percentages and dates in the document's language, and shape tables
and page numbering, without preformatting data.

## Requirements
### Requirement: Placeholder filters
A placeholder SHALL accept a filter after `|`: `number[:decimals]`, `currency:<ISO code>`, `percent[:decimals]`,
`date[:<.NET format>]` and `default:"<text>"`. Filters SHALL apply the effective culture. A filter applied to a
value of the wrong type SHALL fail with an error naming the filter and field; an unknown filter SHALL fail at parse
time.

#### Scenario: Amount in Dutch (Belgium)
- **WHEN** `{{ total | currency:EUR }}` renders 1234.5 with culture nl-BE
- **THEN** the text reads "€ 1.234,50"

#### Scenario: Date in French (Belgium)
- **WHEN** `{{ issueDate | date:d MMMM yyyy }}` renders "2026-02-10" with culture fr-BE
- **THEN** the text reads "10 février 2026"

#### Scenario: Default for missing value
- **WHEN** `{{ reference | default:"-" }}` renders a record whose `reference` is null or absent
- **THEN** the text reads "-"

#### Scenario: Unknown filter
- **WHEN** a template uses `{{ total | money }}`
- **THEN** parsing fails with an error naming `money` and the line

### Requirement: Template culture
The front matter SHALL accept `culture` (an IETF tag such as `nl-BE`); without it the invariant culture applies,
so existing templates print values as before.

#### Scenario: No culture declared
- **WHEN** a template without `culture` renders `{{ total | number:2 }}` for 19
- **THEN** the text reads "19.00"

### Requirement: Table header and borders
The `:::table` directive around a pipe table SHALL accept `header=false` to hide the header row (whose cells may
then be empty) and `borders=grid|rows|none` (default `grid`). These options SHALL apply to static and data-driven
tables alike.

#### Scenario: Totals block
- **WHEN** `:::table header=false borders=none` wraps a two-column pipe table with an empty header row and the rows
  subtotal, VAT and total
- **THEN** the PDF shows the rows without a header row and without cell borders

### Requirement: Translatable page numbering
The theme SHALL accept `pageNumberText` with `{page}` and `{pages}` tokens, default `"{page} / {pages}"`.

#### Scenario: Dutch page numbering
- **WHEN** `pageNumberText` is "Pagina {page} van {pages}" and the document has 2 pages
- **THEN** the footers read "Pagina 1 van 2" and "Pagina 2 van 2"
