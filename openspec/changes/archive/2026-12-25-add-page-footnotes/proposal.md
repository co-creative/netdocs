# Footnotes at the bottom of the page

## Why
Issue #4, item 5 (and #3, item 2, "ideal"). Notes print as endnotes, in the body size. A book usually has them at the
bottom of the page that refers to them, in smaller type.

## What Changes
- **`page.footnotes: true`:** each note prints at the bottom of the page of its first reference, under a short rule.
  `false`, the default, keeps the endnotes. With it `:::footnotes` fails: there is nothing left for it to print.
- **`styles.footnote`:** the look of notes, all text properties. Notes at the bottom of the page are 0.85 times the
  paragraph size by default; endnotes keep the `list` style until `styles.footnote` says otherwise.
- The layout report names a note at the bottom of a page `footnote` (a new block kind).

## Non-goals
- Numbering per page, symbols instead of numbers, notes in columns, notes that refer to notes.

## Impact
- Template format: two optional keys, not breaking. CLI: none. API: `LayoutBlockKind.Footnote` is added.
- Specs: `markdown-templates`, `pdf-rendering`. Output without the keys: unchanged.
