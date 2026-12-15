## 1. Declaration

- [x] 1.1 Parse the `data:` section (fields, objects, arrays of objects and of values, `?`, line numbers); errors for unknown types, malformed lines, duplicates
- [x] 1.2 `DataShape` model on the parsed template

## 2. Checks

- [x] 2.1 Template check: placeholders, `rowsFrom` (an array), conditions, image paths, link destinations; item-then-record scopes and `record.`; suggestions
- [x] 2.2 Filter and type compatibility (`number`/`currency`/`percent`, `date`; `default` and `any` everywhere)
- [x] 2.3 Record check before binding: all problems with JSON paths in one error naming the record; undeclared fields allowed

## 3. Inference and export

- [x] 3.1 Infer the shape without a declaration (paths, `rowsFrom` arrays, filter types, optional under `:::if` or with `default`, conflicts to `any`)
- [x] 3.2 JSON Schema 2020-12 writer (deterministic order); `DocumentTemplate.DataSchema`
- [x] 3.3 CLI `template schema --template [--output] [--force] [--record]`; tests

## 4. Docs and example

- [x] 4.1 `data:` in the invoice example; every example's records pass (test)
- [x] 4.2 `template-format.md` "Data declaration", `CLI.md`, `library-usage.md`, release notes
