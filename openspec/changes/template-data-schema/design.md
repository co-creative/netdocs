## Context

The front matter is read by our own indentation-based parser (`MarkdownTemplateParser.ParseFrontMatter`), which
tracks sections and the line of every key. Placeholders are parsed into paths and filters before binding, and
`MarkdownTemplateDocumentCompiler` already walks every node to validate placeholders (`ValidateStaticNodes`). Binding
resolves a path against the current item first, then the record (`record.` forces the record), case-insensitively.
The library has no package dependencies.

## Goals / Non-Goals

**Goals:** a readable declaration in the header; parse-time template checks and before-binding record checks
when it exists; an inferred shape when it doesn't; JSON Schema export.

**Non-Goals:** reading JSON Schema; constraints beyond type and optionality; enforcing the inferred shape.

## Decisions

### The declaration's grammar

Lines under `data:`, indented by two spaces per level (as the other sections):
- `name: type` or `name: type?`: a field; `type` is one of `string`, `number`, `integer`, `boolean`, `date`,
  `datetime`, `any`.
- `name:` (or `name?:`) followed by deeper lines: an object.
- `name[]:` (or `name[]?:`) followed by deeper lines: an array of objects; `name[]: type`: an array of values.
- Names follow the placeholder path rules (letters, digits, `_`, `-`). Whole-line `#` comments are ignored, as elsewhere in the front matter (there are no trailing comments).

Model: `DataShape` (immutable): `DataField(Name, Kind, Optional, Children, ItemType, Line)`. Alternative
considered: JSON Schema in YAML form inside the front matter. Rejected: our parser reads a YAML subset, and JSON
Schema is verbose for the common case; the owner chose the compact form.

### Template check

The existing placeholder walk resolves each path against a scope stack: the record shape, plus the item shape inside a
`:::table rowsFrom` (item first, then record; `record.` skips the item). A miss fails with the suggestion helper
from `template-diagnostics` over the fields of the object where the walk stopped. Filters carry their expected
kinds. `default` is allowed on any field. `any` satisfies every filter.

### Record check

Before `Bind`, a validator walks the declaration against the `JsonElement`, collecting every problem with its JSON
path (`items[1].amount`) into one `DocumentTemplateException` for the record. `number` accepts JSON numbers only
(placeholders without a declaration keep accepting numeric strings, as today); `integer` a number without a
fraction; `date` matches `yyyy-MM-dd`, `datetime` the ISO-8601 forms the `date` filter reads. Undeclared fields are
ignored. The check costs one walk per record, small next to layout.

### Inference

The same walk, recording instead of checking: paths become fields (dots make objects), `rowsFrom` makes an array of
objects whose fields are the row's paths not prefixed `record.` (item-first resolution means a row path could also
be a record field; inference assigns it to the item, which is what a row is for), filters set the type, and a field
is optional when every use is under a `:::if` or carries `default`. Conflicting uses (`date` and `currency` on one
field) give `any`.

### JSON Schema

Written with `Utf8JsonWriter` (no dependency), properties in declaration order (deterministic): `$schema`
2020-12, `type: object`, `properties`, `required`, `additionalProperties` omitted (open). Types map to `string`,
`number`, `integer`, `boolean`, `string` + `format: date` / `date-time`, `{"not": {"type": "null"}}` for a required
`any` and an `any` array's items, `{}` for an optional `any`; optional fields are left out
of `required` and accept `null` (`type: [..., "null"]`). The CLI wraps it in `type: array, items: …` unless `--record`.
`DocumentTemplate.DataSchema` is a `string` (the JSON text), computed once at parse time.

## Risks / Trade-offs

- [Item-first resolution makes inference guess] → Documented; a declaration removes the guess.
- [Strict `number` rejects numeric strings that render today] → Only with a declaration, which the author adds on
  purpose; the error says the value is a string.
- [Grammar grows into a type language] → Non-goals list what stays out; anything more is a later change.

## Migration Plan

Additive. The invoice example gets a `data:` declaration to show it; the docs explain the form; a test checks that
every example's records pass their declarations.

## Open Questions

- None.
