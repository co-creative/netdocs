# Figures that stay in their section, and settings one block could not set

## Why

The book was laid out with preview.16 without a page script. What it still missed: a floated figure could land under the next
section's heading, a figure without a caption had no space of its own to set, one divider or paragraph couldn't differ from its
style, and a heading that starts a page printed over the title page.

## What Changes

- `:::image float=section`; `FLOAT_IGNORED` for a float that can't float.
- `styles.image` (`alignment`, `spaceBefore`, `spaceAfter`) and the two spaces on `:::image`.
- `:::divider`, with the properties of `styles.divider`; `firstLineIndent` on `:::paragraph`.
- A page with a block at a fixed position isn't empty for a heading with `pageBreakBefore`.

## Capabilities

### Modified Capabilities

- `markdown-templates`: all of the above.

## Impact

Other output stays the same. A heading with `pageBreakBefore` right after a positioned block now starts a new page. No new
dependencies, no cost.

## Non-goals

Floating quotes and groups: a box that drifts from the text about it reads worse than the gap it fills.
