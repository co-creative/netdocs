# Accents and page links

## Why
Two things go wrong with documents that are otherwise fine:

- **A name can be stored with its accents apart.** `é` is one character (U+00E9), or `e` followed by U+0301, as macOS writes it. Both are the same
  text. The second one fails with the standard fonts and with every font without a glyph for the loose accent, and with other fonts the accent can
  stand beside its letter. In a mail merge one such name stops the run.
- **`netpdf merge` and `netpdf split` drop links to a page**, such as those of a table of contents. Links to the web stay.

## What changes
1. **A letter and its accents become one character** (Unicode's form NFC) where the font has a glyph for it. A font that has only the parts keeps
   them, so no document that renders today fails. When the font has neither, a fallback font can have the character.
2. **`merge` and `split` keep links to a page.** In a merged file such a link goes to the page in its own document. In a part of a split document,
   a link to a page that isn't in the part is left out.

## Decisions
- **Composed in the layout, not when the record is bound.** Only there is the font known. Image paths, conditions and the metadata of the PDF keep the
  text as it was given.
- **.NET's `string.Normalize`**, not a table of our own. In an app with `InvariantGlobalization` it does nothing, so there such names print as
  they did; `culture` doesn't work there either.
- **Not PdfPig's `CopyLinkFunc` for links to a page.** It copies the page the link went to as well: a part of a split document would hold the pages
  that were cut off, invisible but readable. The links are made again from their rectangle and destination.
- **Page objects get a number in a comment**, as PdfPig's writer that stores equal objects once fails on two equal pages.
- These links have no visible frame, also when they had one: PdfPig can't copy its colour.

## Not in this change
- Placing marks that have no composed character (`q̃`), with the font's `mark` table.
- Other languages: line breaking for Chinese and Japanese, Hebrew, Arabic.
- Bookmarks in merged and split files.

## Impact
- **Breaking:** no. Output changes only for text with accents apart, and for merged and split files with links.
- **API, CLI options, template format, dependencies, targets:** no change. Part of 1.6.0.
