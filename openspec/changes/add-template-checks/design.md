## Context

`add-layout-report` gives, per record, pages, blocks with line and data path, and events. Checks are predicates over
that report. The template already has a deliberately small condition language (`:::if condition="field"`, `not`).

## Goals / Non-Goals

**Goals:** let a person state intent in a few lines; make it verifiable per record without looking at a PDF; keep the
template language small.

**Non-Goals:** expressions, plugins or custom check code in templates; visual checks.

## Decisions

### A fixed vocabulary, not an expression language

Five kinds cover what people check by eye (length, placement, presence, layout problems, coverage). A fixed
vocabulary gives exact completions, did-you-mean and messages, and a person can read it. Alternative: an expression
language (`page(total) == 1`). Rejected: it grows into code nobody reviews, and agents write it too freely. New
kinds come by OpenSpec change. Library callers who need more can evaluate the public `LayoutReport` themselves.

### `when` reuses condition forms plus one count form

`count` is the one thing people need that conditions can't say ("up to 15 lines fits one page"). No other operators.

### Text match by data path, not by string

`onPage` and `shown` look for runs carrying the field's data path, not for the formatted string, so `1,250.00` vs
`1250` and repeated values never give false results. For an array path (`lines[].amount`) every item must be shown.

### Checks are not part of `render` by default

Rendering keeps its cost and behaviour; `--check` opts in. CI runs `template check`.

## Risks / Trade-offs

- [Vocabulary too small] → the report is public; real needs found in use become new kinds via a change.
- [`allFieldsShown` noisy] → it is a template-level check against the data shape, not the record: a field used under
  a false condition counts, and undeclared record fields (`$case`, extra fields) are ignored.

## Migration Plan

Additive.

## Open Questions

- Should `validate` also run checks when `--data` is given? Proposed: no; `check` is the command for it, `validate`
  stays structural.
