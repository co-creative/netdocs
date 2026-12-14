## Why

A full review of the repository (2026-12-14) found defects that break stated contracts: outputs overwritten without
`--force`, a non-atomic batch commit, `record.` resolving to the table row, a time-zone-dependent date filter, errors
that escape as types other than `DocumentTemplateException`, unbounded PNG decoding, and several layout edge cases.
This change fixes them and tightens the hygiene around them.

## What Changes

- Output safety: the final move honours `--force`; a failed commit rolls back the outputs it already replaced and
  removes directories it created; cancellation (Ctrl+C) removes temporary files; output names are sanitised the same
  way on every OS.
- Templating: `record.` always addresses the record; date formats with an offset specifier require a value with an
  offset; every public error is a `DocumentTemplateException`; malformed placeholders are parse errors; nesting
  depth is limited.
- Rendering: PNG pixel and inflate limits; CMYK JPEGs rejected under a conformance level; a multi-line page number
  reserves its height; a line taller than the content area is an error.
- Hygiene: Windows-shaped test paths, invariant range parsing, CI actions and images pinned by digest, stale
  OpenSpec context, split/merge option docs.

Not breaking for the CLI or the template format, except that templates which relied on the bugs (a malformed
placeholder printed literally, `record.x` reading the row) now fail validation or read the record.

## Non-goals

- Making CLI-oriented public types internal, changing `::: if`/`default` semantics, case-sensitive duplicate
  detection on Linux, confining asset paths from data: owner decisions, listed in tasks.md.
- Writer limits (font copies, non-BMP glyphs, name escaping): solved by the `own-pdf-writer` change.
