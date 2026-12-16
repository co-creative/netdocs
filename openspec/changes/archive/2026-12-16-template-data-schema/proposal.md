## Why

A template depends on the shape of its data, but nothing says what that shape is. The person who produces the JSON
learns it from the template's placeholders or from render errors, one missing field at a time, and a misspelt
placeholder is only found when a record is rendered. A short declaration of the data in the template header makes
the contract explicit, lets every record be checked up front with all its problems at once, and gives editors the
field names to complete.

## What Changes

- New front-matter section `data:` that declares the record's fields in a compact form:

  ```yaml
  data:
    invoiceNo: string
    issueDate: date
    total: number
    # optional: may be missing or null
    reference: string?
    customer:
      name: string
    # an array of objects
    items[]:
      description: string
      amount: number
    # an array of values
    tags[]: string
  ```

  Types: `string`, `number`, `integer`, `boolean`, `date`, `datetime`, `any`; `?` marks a field optional.
- With `data:`, the template is checked against it when parsed: every placeholder, `rowsFrom`, condition, image path
  and link destination must name a declared field (row placeholders: the item's fields, then the record's), and
  filters must suit the field's type (`currency` on a `number`, `date` on a `date`). Errors name the line and suggest
  the closest field.
- With `data:`, every record is checked before it is bound; all its problems are reported at once, with the field's
  path (`items[2].amount`), naming the record. Fields the declaration doesn't name are allowed.
- Without `data:`, the shape is inferred from the template (paths, arrays from `rowsFrom`, types from filters, fields
  only used under `:::if` or with `default` optional). Nothing is enforced; the inferred shape serves the export and
  the playground's completion.
- Export as JSON Schema (2020-12): `DocumentTemplate.DataSchema` (the record's schema) and a new CLI command
  `template schema --template <file> [--output <file>] [--record]`, which writes the schema of the CLI's data file (an
  array of records) or, with `--record`, of one record.

**CLI surface:** one new command. **Template format:** a new optional front-matter section; not breaking.

**Non-goals:** a `schema:` key pointing to a JSON Schema file; reading JSON Schema at all; generating sample data;
enums, ranges, patterns or other constraints beyond type and optionality; checking the data in `template validate`
beyond what it does today (it already binds the records it is given, which now includes the declaration check).

## Capabilities

### New Capabilities

- `template-data-schema`: the `data:` declaration, the template and record checks it enables, the inferred shape,
  and the JSON Schema export in the library and the CLI.

### Modified Capabilities

(none)

## Impact

- `Net.Code.Pdf.Templating`: front-matter parser (`data:` section), a data-shape model, the template check (walks
  the same nodes as placeholder validation), the record check before binding, inference, JSON Schema writing with
  `Utf8JsonWriter`; public `DocumentTemplate.DataSchema`.
- `Net.Code.Pdf`: `template schema` command.
- Uses `template-diagnostics`' suggestion helper for "did you mean".
- Docs: `template-format.md` (a "Data declaration" section), `CLI.md`, `library-usage.md`, an example using `data:`
  (the invoice), release notes.
- No new dependencies.

## Order

Apply in this order: `markdown-line-layout`, `template-diagnostics`, `template-data-schema`, `playground-editor`.
Each later change builds on the earlier ones (blank-line counts, warnings and suggestions, data shapes).
