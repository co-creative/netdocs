## Context

Suggestions are computed at the error sites (`template-diagnostics`, edit-distance helper). Warnings come from the
compiler walk over the syntax tree, which knows block positions. The language service already maps diagnostics to
editor positions for the playground (`TemplateDiagnostic` with a line). `TemplateWarning` is public: `(Code, Line,
Message)`.

## Goals / Non-Goals

**Goals:** fixes as data at the place they're known; a safe/unsafe split that agents can trust; one fix loop for the
CLI, agents and the playground.

**Non-Goals:** a formatter; semantic rewrites.

## Decisions

### Ranges from the parsers

The Markdown block and inline parsers keep source offsets per node; the front-matter reader keeps line and column per
key. A `SourceRange` is computed from offsets once, at diagnostic creation.

### Additive API

`TemplateWarning` gets new init members with defaults (`Column = 1`, `EndLine = Line`, `EndColumn = 1`,
`Fixes = []`), so the positional constructor and existing callers keep working. `DocumentTemplateException` gets a
`Diagnostic` property; its message is unchanged.

### Safe means "a machine may apply it without asking"

Only a single did-you-mean qualifies. The rule is narrow on purpose: an agent running `template fix` in a loop must never change meaning. Everything else is
offered, not applied.

### Fix loop in the library

`TemplateFixer.Apply(source, includeUnsafe)` lives in the library (internal, used by CLI, language service and the
agent tools), so the three surfaces behave the same.

## Risks / Trade-offs

- [Column bugs in edge cases (tabs, CRLF, surrogate pairs)] → columns in UTF-16 code units as editors use; tests with
  tabs, CRLF and non-BMP text.
- [A safe fix that changes meaning] → each safe rule has a test that renders before and after and compares text.

## Migration Plan

Additive.

## Open Questions

(none)
