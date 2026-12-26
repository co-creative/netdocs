# Better page breaks, notes and hyphenation

## Why
A real book of 156 pages, set with preview.11, needs its own script to repair pages: it renders up to 150 times to move
single lines, boxes, captions and rules. Notes cited again on a later page have no note there (25 of 221 references), and
hyphenation leaves two-letter starts (136) and paragraphs that end in part of a word (37).

## What Changes
- **No single lines:** a paragraph leaves at least two lines at the bottom of a page and takes at least two to the next; one
  of three lines or fewer isn't split.
- **`keepTogether: true`** in `styles.paragraph`, `quote`, `list` and `code`, on `:::paragraph` and on `:::table`: the block (the
  whole quote, each list item) stays on one page when it fits on one.
- **Keep with next:** `keepWithNext=true` on `:::paragraph` and `:::image`, and without asking a paragraph that ends in a colon and a divider: they
  stay with the start of the block after them. An image stays with its whole caption.
- **`pageBreakBefore: true | right | left`** in `styles.heading` and `h1` to `h5`: such a heading starts a page, or a right-hand or
  left-hand one. Its `spaceBefore` then counts at the top of the page.
- **A spacer at the top of a page** the layout started is left out; after `:::pageBreak` and on page 1 it stays.
- **Notes repeat:** with `page.footnotes` a note prints on every page that refers to it, with its number.
- **Hyphenation** keeps three letters before the hyphen (was two), and doesn't break the last word of a paragraph.

## Non-goals
- Text beside images, images that move past text, balancing facing pages, a key to turn the line rule off.

## Impact
- Template format: optional keys. Pages can break elsewhere in existing documents: **a visible change**, in the release notes.
- API and CLI: none. The `widow` and `orphan` events stay, for pages too small for two lines.
- Specs: `pdf-rendering`, `markdown-templates`.
