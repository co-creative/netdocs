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

### Minimal base and skip rules (as built)

The minimal base has the shortest valid value of every required field (`"A"`, 1, `true`, 2026-06-15, a datetime at
noon), one item in every array (so item fields have something to vary) and no optional fields. Skip rules, each
tested in `EdgeCaseGeneratorTests`:

- a variation that gives the base again is left out (`missing reference` when the base has no `reference`,
  `single items` when it has one item), so every case differs from the base;
- `empty` is left out for a string used under a `number`, `currency`, `percent` or `date` filter;
- an `any` field (every field of an inferred shape without a filter) is varied as a number when it is used under a
  number filter, as a date under `date`, not at all under both, else as a string;
- a variation below an array applies to every item (an empty or missing array first gets the minimal item), and one
  below a missing object creates it with its required fields;
- booleans and objects have no value variations (only `missing` and `null` when optional);
- a field only used as a `:::if` condition or an image path (`DataUse.ImagePath`) gets no value variations: it prints
  no text, and a long or non-ASCII image path is only a missing image. Without a sample, an image path field's minimal
  value `"A"` names no image, so such templates need `--data` as the sample.

Case names are `<variation> <path>`, with `[]` for an array's items: `long`, `unbroken`, `empty`, `non-ASCII`;
`empty`, `single`, `many`; `missing`, `null`; `zero`, `negative`, `large`, `decimals`; `year start`, `year end`,
`leap day`. Fields in shape order; per field its value variations, then `missing`/`null`, then its fields. Values
are fixed (dates in 2024, a leap year; never the clock). `$case` is the first property of each record; a sample's own
`$case` is dropped.

### API and JSON

`DocumentTemplate.GenerateEdgeCases(object? sample = null, EdgeCaseOptions? options = null)` returns a JSON string
(indented, `\n`), so the same input gives byte-identical output and the CLI writes exactly what it runs.
`EdgeCaseOptions.ManyItems` (default 200, at least 2). `CheckReport` gains an init-only `Error` (why a case couldn't
be laid out and checked; `Passed` is false then); the check JSON gains `error` per record and `errors` in the
summary. Additive, so `checkVersion` stays 1. `CheckAsync` itself still throws for a record that doesn't bind; only
the `--cases` runs catch `DocumentTemplateException` per case (binding, data declaration, block validation,
standard-font WinAnsi validation, a declared font without a glyph at layout). Without `--cases`, a record that
doesn't bind still stops `check` and `snapshot` as before.

### `--cases` on check and snapshot

`--data` becomes optional with `--cases` (its first record is the base); without either, the command fails with
"Option '--data' is required (or use --cases)". The case name is the `RecordReference` id and `RenderSettings.RecordId`
of each case, so messages, the check JSON's `record` and the layout reports name it. Text lines are
`case "<name>", check "<check>": <message>` and `case "<name>": invalid: <problem>`; the summary counts invalid cases;
the exit code is 1 when a check fails or a case is invalid.

Snapshot page names come from the case, since `--name` patterns come from fields: `<template>.<case>` with the case
name lower-cased, `[]` dropped and every run of other characters than ASCII letters, digits and dots made one `-`
(`invoice.negative-items.amount`); a name already taken gets `-2`, `-3`. An explicit `--name` still wins, and name
patterns now accept `$` in tokens, so `--name "{$case}"` works for `render` too. A case that doesn't render has no
pages, is printed as invalid, leaves its approved pages alone, and makes the command return 1 even with `--approve`
(which still approves the other cases).

### Known limits of the examples

`tools/check-example-cases.sh` (run in CI) runs `template check --cases` on every example with checks, with the
example's data as the base, and compares the failing `<case> | <check>` (or `<case> | invalid`) pairs with
`<template>.known-cases.txt` next to the template, where each group of limits says why. A new failure, or a recorded
one that passes, fails CI. No check was weakened, and no example template changed (so no rendered PDF or snapshot
changed). What the cases found in the invoice and letterhead examples:

- every `unbroken` string (120 characters without a space) is broken by the layout, an OVERFLOW: no line fits it;
- large amounts and many-decimal quantities overflow the invoice's 2-3 cm number columns;
- `empty` required texts fail `shown`/`key fields shown` (an invoice without a number is bad data), and in the
  letter an empty name makes its `:::paragraph` block invalid ("text is required for paragraph blocks");
- Lato has no CJK glyph, so every `non-ASCII` case is invalid;
- 200 totals don't fit one page and push the first total off the last page (`fits one page` is guarded by
  `when: { count: items, max: 15 }`, and `when` can't count a second array).

## Risks / Trade-offs

- [Many cases for big shapes] about 10 per field → the list is printed with its size; `--fields <path,...>` can limit
  it if needed (open question).
- [Cases that can't be valid] (an empty string for a field the template formats as a date) → skipped by rule, listed
  in the design of the generator with tests.

## Migration Plan

Additive.

## Open Questions

- Limit to some fields (`--fields`)? Proposed: only if the list proves too long in the examples. Not added: the
  invoice gives 70 cases and the letter 31, which run in a few seconds.
