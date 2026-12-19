## Context

`template-data-schema` gives a data shape per template, declared or inferred from placeholders, `rowsFrom`, filters
and conditions. Records may carry undeclared fields. `add-template-checks` and `add-page-snapshots` take a JSON array
of records.

## Goals / Non-Goals

**Goals:** find layout and data failures on records nobody thought to write; named, reproducible cases; no new input
format.

**Non-Goals:** fuzzing, realistic data, combinations.

## Decisions

### One variation per record, named

A failure then has one cause, and its name says which (`many items`). Combinations multiply the list and blur
causes; a person who needs one writes that record by hand.

### Values chosen for layout, not for realism

Long strings use real words (`Lorem`-free, a fixed English word list in the code) so that line breaking is exercised;
unbroken strings exercise overflow. Non-ASCII uses a fixed set: Latin with diacritics inside WinAnsi (`é`, `ß`),
outside WinAnsi (`ł`, `ő`), Greek, Cyrillic and one CJK character, so font coverage problems show.

### Sample as the base

With `--sample`, every case starts from a realistic record, so failures look like real documents. Without it the base
is minimal; checks such as `pages` still work.

### `$case` in the record

Undeclared fields are allowed, so the name travels with the record through every command and into reports with no
new format.

## Risks / Trade-offs

- [Many cases for big shapes] about 10 per field → the list is printed with its size; `--fields <path,...>` can limit
  it if needed (open question).
- [Cases that can't be valid] (an empty string for a field the template formats as a date) → skipped by rule, listed
  in the design of the generator with tests.

## Migration Plan

Additive.

## Open Questions

- Limit to some fields (`--fields`)? Proposed: only if the list proves too long in the examples.
