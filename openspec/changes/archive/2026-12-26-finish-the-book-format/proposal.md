# Finish the format for books before 1.0

## Why

A 158-page book set with preview.12 still needed a script of its own to move figures, to choose per quote whether it splits,
and to repeat `:::page header=false` for every chapter. Its author also found names that mislead: with facing pages `marginLeft`
is the inner margin, and `page.footnotes: true` doesn't say where notes go. Both can change now, not after 1.0.

## What Changes

- **BREAKING** With `page.facingPages` the side margins are `page.marginInner` and `page.marginOuter`; `marginLeft`, `marginRight` and
  a list in `page.margins` fail, with a safe fix.
- **BREAKING** `page.footnotes` takes `page` or `end`; `true` and `false` fail, with a safe fix.
- **BREAKING** A caption has the kind `caption` in the layout report.
- `:::group` keeps blocks together; `keepTogether` and `keepWithNext` have the same reach in styles and directives.
- `:::heading` for one heading with its own look and page settings; `header`, `footer` and `pageNumber` in heading styles.
- `:::image float=true` moves a figure that doesn't fit to the next page while the text fills this one.

## Capabilities

### Modified Capabilities

- `markdown-templates`: names, `:::group`, `:::heading`, heading styles, `float`.
- `pdf-rendering`: floating images, blocks kept with the next.
- `layout-report`: the `caption` kind.

## Impact

Templates with facing pages or page footnotes need `netpdf template fix`. Other output stays the same, except where a block
kept with the next one ignored that block's space before. No new dependencies, no cost.

## Non-goals

Text that flows around an image; figures at the bottom of a page.
