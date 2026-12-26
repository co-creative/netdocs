# Columns, styled dividers, comments and tspans

## Why

The last things a real book, laid out with this library, still needed another tool for: an image beside a paragraph, a divider
that isn't a line across the page, and a note to the author in the source. SVG drawings from other tools use `<tspan>`. They were
planned for after 1.0; the format should be complete at 1.0.

## What Changes

- `:::columns` with `:::column` blocks: blocks next to each other, kept on one page.
- `styles.divider`: the look of `---`, a text instead of the line, and leaving it out at the top of a page.
- `<!-- comments -->` aren't printed.
- `<tspan>` in SVG text.
- A warning for `{key=value}` at the end of a `#` heading.
- A divider's space before is left out at the top of a page, as for every other block.

## Capabilities

### Modified Capabilities

- `markdown-templates`: columns, the divider style, comments, the heading warning.
- `svg-images`: `tspan`.

## Impact

Templates that parse today keep their output, except a divider at the top of a page (0.1 cm higher) and SVG text with
`baseline-shift`, which was ignored and now fails. No new dependencies, no cost.

## Non-goals

Text that flows from column to column or around an image.
