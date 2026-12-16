# template-data-schema Specification

## Purpose
TBD - created by archiving change template-data-schema. Update Purpose after archive.
## Requirements
### Requirement: Data declaration in the front matter
The front matter SHALL accept a `data:` section that declares the record's fields: `name: type`, with the types
`string`, `number`, `integer`, `boolean`, `date` (an ISO-8601 date string), `datetime` (an ISO-8601 date-time string,
with or without offset) and `any`; a `?` after the type or after the name of a section marks the field optional
(missing or `null`); `name:` with indented fields declares an object; `name[]:` with indented fields an array of
objects; `name[]: type` an array of values. An unknown type, a malformed line or a duplicate field SHALL fail
parsing naming the line.

#### Scenario: Declared invoice
- **WHEN** the front matter declares `invoiceNo: string`, `issueDate: date`, `customer:` with `name: string`, and
  `items[]:` with `amount: number`
- **THEN** the template parses and its data schema has those fields with those types

#### Scenario: Unknown type
- **WHEN** the declaration has `total: money`
- **THEN** parsing fails naming `money`, its line and the supported types

### Requirement: Template checked against the declaration
The template SHALL be checked against its `data:` declaration when it has one: every placeholder path,
`rowsFrom`, `:::if` condition, image path and link destination SHALL name a declared field; a `rowsFrom` SHALL name an array;
a placeholder SHALL NOT name a declared object or array, with or without a filter (`default` included), and its error
SHALL name the fields that can be printed instead; inside a data-driven table a path SHALL resolve
against the item's fields, then the record's, and `record.` SHALL address the record. A filter SHALL suit the
field's type: `number`, `currency` and `percent` a `number` or `integer`, `date` a `date` or `datetime`. Violations
SHALL fail parsing naming the line, with the closest declared field suggested.

#### Scenario: Misspelt placeholder
- **WHEN** the declaration has `customer:` with `name: string` and the body reads `{{ customer.nmae }}`
- **THEN** parsing fails naming `customer.nmae` and its line, and suggests `customer.name`

#### Scenario: Filter on the wrong type
- **WHEN** `reference: string` is declared and the body reads `{{ reference | currency:EUR }}`
- **THEN** parsing fails stating that `currency` needs a number and `reference` is a string

#### Scenario: Placeholder on an object
- **WHEN** the declaration has `customer:` with `name: string` and the body reads `{{ customer }}` or
  `{{ customer | default:"-" }}`
- **THEN** parsing fails naming `customer` as an object and its line, and suggests `customer.name`

#### Scenario: Placeholder on an array
- **WHEN** `items[]:` is declared and the body reads `{{ items }}`
- **THEN** parsing fails naming `items` as an array and its line, and points to `:::table rowsFrom=items`

#### Scenario: Row field
- **WHEN** `items[]:` declares `amount: number` and a `:::table rowsFrom=items` row reads `{{ amount }}`
- **THEN** the template parses

### Requirement: Records checked before binding
Each record SHALL be checked against the `data:` declaration, when there is one, before it is bound: every required field present and not
`null`, every value of its declared type (a `number` a JSON number, an `integer` a whole number, a `date` or
`datetime` a string in that ISO-8601 form, arrays and objects as declared). All problems of a record SHALL be
reported together, each with its path, in one error naming the record. Fields that aren't declared SHALL be allowed.

#### Scenario: Two problems in one record
- **WHEN** a record lacks `invoiceNo` and its `items[1].amount` is `"ten"`
- **THEN** rendering that record fails with one error that names the record, `invoiceNo` (missing) and
  `items[1].amount` (not a number)

#### Scenario: Extra field
- **WHEN** a record has a field `internalId` that isn't declared
- **THEN** the record renders

### Requirement: Optional fields bind as null
A path that stops at a field declared optional (`?`) in the `data:` section SHALL bind as `null` when the record
leaves the field out or sets it to `null` (or an optional object on the path is missing or `null`): a
placeholder SHALL print empty text (the `default` filter SHALL still print its text), a `:::if` condition on it
SHALL be false, and a `rowsFrom` over it SHALL give no rows, as an empty array does (the table shows its header row
only). Required fields, paths below an `any` field, and templates without a declaration SHALL keep failing with
"could not be resolved" when a path is missing.

#### Scenario: Missing optional placeholder
- **WHEN** `note: string?` is declared, the body reads `[{{ note }}] {{ note | default:"none" }}` and the record has
  no `note`
- **THEN** the record renders `[] none`

#### Scenario: Condition and table on a missing optional array
- **WHEN** `lines[]?:` is declared, the body has `:::if condition="lines"` and `:::table rowsFrom=lines`, and the
  record's `lines` is missing or `null`
- **THEN** the `:::if` block is left out and the table has no rows

#### Scenario: Optional field of a row item
- **WHEN** `lines[]:` declares `extra: string?` and an item has no `extra`
- **THEN** that item's row prints `{{ extra }}` as empty text

#### Scenario: No declaration
- **WHEN** a template without `data:` reads `{{ note }}` and the record has no `note`
- **THEN** rendering fails stating that `note` could not be resolved

### Requirement: Inferred data shape
Without a `data:` declaration, the library SHALL infer the record's shape from the template: the fields its
placeholders, `rowsFrom`, conditions, image paths and link destinations use; arrays from `rowsFrom` with the row's
fields as item fields; types from filters (`number` for `number`, `currency` and `percent`, `date` for `date`,
otherwise `any`); fields used only under `:::if` or only with the `default` filter optional. The inferred shape
SHALL NOT be enforced.

#### Scenario: Inferred from filters and rows
- **WHEN** a template without `data:` uses `{{ issueDate | date }}` and a `:::table rowsFrom=items` with
  `{{ amount | currency:EUR }}`
- **THEN** the data schema has `issueDate` as a date and `items` as an array of objects with `amount` as a number

### Requirement: JSON Schema export
The parsed template SHALL expose its data schema (declared, or inferred) as JSON Schema 2020-12 for one record,
accepting the records the record check accepts: a required `any` field and an item of an array of `any` SHALL be
written as `{"not": {"type": "null"}}`, an optional `any` field as `{}`.
`netpdf template schema --template <file>` SHALL write the schema of the CLI's data file (an array of such records)
to stdout or to `--output <file>` (never overwriting without `--force`), and `--record` SHALL write the schema of one
record.

#### Scenario: Export for the data producer
- **WHEN** `netpdf template schema --template invoice.md --output invoice.schema.json` runs on a template with a
  `data:` declaration
- **THEN** the file is a JSON Schema of an array whose items have the declared properties, types and required list

#### Scenario: Any is not null unless optional
- **WHEN** the declaration has `extra: any`, `meta: any?` and `notes[]: any`
- **THEN** `extra` and the items of `notes` are `{"not": {"type": "null"}}` and `meta` is `{}`

