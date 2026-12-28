# Even spacing in justified text

## Why
Lines are filled one by one, so a line can end up with wide gaps because the line before it took one word too many. Books show this most.

## What Changes
- `evenSpacing: true` chooses the breaks of a justified paragraph together, so that the spaces are as even as possible:

```yaml
theme:
  evenSpacing: true
styles:
  quote: { evenSpacing: false }
```

## Decisions
- **Off by default**: it moves line breaks, and so pages, in every justified document. It can become the default in 2.0.
- The best breaks have the smallest sum over the lines of the squared stretch per space, with a cost for a hyphen. The last line is
  not counted. Spaces only stretch, as today. Ties take the earlier break, so the output stays deterministic.
- The rules for hyphens stay: soft hyphens, three letters on each side, at most three lines in a row, the last word whole.
- Text with a word wider than the line keeps today's breaking.
- It may take one line more or less than today.
- Only justified text; ragged text, tables, code and notes in a table cell stay as they are.

## Impact
- Not breaking. Template format: one property in `theme` and in the styles of text. CLI and API: none. No dependency.
- Cost: more measuring for these paragraphs; measured with `tools/measure-memory` before and after.
