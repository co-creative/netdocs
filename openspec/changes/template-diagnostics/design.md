## Context

`MarkdownBodyCompiler` sees the full syntax tree (`MdNode`, with start and end lines, list data, setext flags) and
turns it into template nodes; `MarkdownTemplateDocumentCompiler` checks directives, attributes and placeholders;
filters are parsed in the placeholder layer. Errors are `DocumentTemplateException`s naming template, line and
record. The CLI's `template validate` prints "Template is valid." or the errors.

## Goals / Non-Goals

**Goals:** warnings from the syntax tree with no effect on output; suggestions at the existing error sites; an
outline command; one public type for warnings.

**Non-Goals:** automatic fixes, suppression syntax, data warnings, editor UI.

## Decisions

### Where warnings come from

Detected while compiling the syntax tree, where the facts are cheap:
- `SETEXT_HEADING`: an `MdKind.Heading` made from a setext underline. The block parser recognises the underline
  but doesn't record it; it gets an `IsSetext` flag (the conformance serializer ignores it), reported at the underline
  line.
- `ORDERED_LIST_START`: an ordered `MdKind.List` with one item and `Start != 1`.
- `INDENTED_CODE`: an `MdKind.CodeBlock` that isn't fenced.
- `UNDEFINED_REFERENCE`: the inline parser records bracket pairs that looked like a reference (`[x]`, `[x][y]`,
  `[x][]`) but found no definition; it already looks them up, so it only has to report the miss. Brackets with a
  placeholder inside (`[{{ n }}]`) are not reported.
- `COLLAPSED_BLANK_LINES`: from the blank-line counts that `markdown-line-layout` adds, when `blankLines: collapse`.
  That change is applied first.

`ORDERED_LIST_START` only fires where CommonMark starts such a list: at the start of a block, since a list that
doesn't start at 1 can't interrupt a paragraph.

Codes are stable strings, so tests, the CLI and the playground can rely on them; messages may improve.

Warnings are template-level: computed once at parse time, never per record. Inside `:::if` they are reported
regardless of the condition.

### API

```csharp
public sealed record TemplateWarning(string Code, int Line, string Message);
// DocumentTemplate
public IReadOnlyList<TemplateWarning> Warnings { get; }
```

Immutable, like the rest of a parsed template. `TemplateRenderService` (CLI) returns them on its validate and render
results.

### Suggestions

One helper: given a name and the candidates, return the candidate equal ignoring case, else the single closest one
within Damerau-Levenshtein distance 2 (ties: none). Candidates: directive names, the directive's allowed attributes,
filter names, front-matter keys at that level, and for fields the property names of the object the path walks
through in the current record (case-insensitive lookup already, so only real typos are left). The message ends with
` Did you mean 'rowsFrom'?`.

Directive attribute names are matched case-sensitively (directive names, filters, front-matter keys and fields stay
case-insensitive): otherwise `rowsfrom` would be accepted and the "Misspelt attribute" scenario could not fail. This
breaks templates that wrote an attribute in another case; the release notes say so.

### `template explain`

The library keeps an internal outline (`TemplateOutline`: kind, line, depth, detail) built by the same walk that
collects warnings; the CLI prints it. It's internal (InternalsVisibleTo the CLI and tests) until the playground needs
it in `playground-editor`, which decides whether it becomes public. Output format, for example:

```
 5  heading 1        Quote {{ number }}
 7  paragraph
 9  list (bullet, 3 items, tight)
 9    item
11  :::table         rowsFrom=lines, 2 columns
17  heading 2        Total due        warning SETEXT_HEADING
```

## Risks / Trade-offs

- [Noise: a warning for text the author meant] → Only patterns that are rarely meant; `INDENTED_CODE` is meant
  sometimes, but a fence says it more clearly, and the message says so. No suppression in this change; if a warning
  proves noisy, it's removed rather than configured.
- [A suggestion that is wrong] → Distance 2 and a single best candidate; otherwise no suggestion.

## Migration Plan

Additive. The repository's own templates are checked with `--warnings-as-errors` in a test, so the examples stay
warning-free.

## Open Questions

- None.
