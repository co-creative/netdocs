# Space around a quote's box

## Why

`styles.quote.spaceBefore` and `spaceAfter` belong to the paragraphs in a quote. They can't set the space around the quote: a
quote that starts with a heading doesn't move, and in one with several paragraphs the space opens between them too. A
`:::spacer` before the quote goes away with a floating figure above it. The book draws an invisible divider instead.

## What Changes

- `styles.quote` takes `boxSpaceBefore` and `boxSpaceAfter` (cm): the space above and below the whole quote, outside its
  background, border and padding.

## Capabilities

### Modified Capabilities

- `markdown-templates`: the two properties.

## Impact

Without the properties the output stays the same: `spaceBefore` and `spaceAfter` keep their meaning, as a change would move
existing documents. No new dependencies, no cost.

## Non-goals

The same for lists, and a space per quote instead of per style.
