# Page notes and endnotes in one document

## Why
A book can have a long numbered list of sources at the end and a few remarks that belong on the page itself. `page.footnotes` is one choice
for the whole document, so such a book has to print its remarks as ordinary paragraphs.

## What Changes

```md
---
page:
  footnotes: marked
---
... to get the most out of scarce means![^*magic] A source[^source].

[^*magic]: Almost magic, but not perfect: see [Externalities](#externalities).
[^source]: The source.
```

- `page.footnotes: marked`: a note whose label starts with `*` prints at the bottom of the page, every other note as an endnote.
- Page notes are marked `*`, `**`, `***`, so the numbers of the endnotes don't shift. The marks start again at every heading that starts a
  page (`pageBreakBefore`).

## Decisions
- **A third value, not a rule for every document:** `[^*label]` is a valid label today, and with `page` and `end` it keeps its meaning.
- **The mark is in the label**, so a reference and its note both show where the note goes, and other Markdown readers still see a footnote.
- **Asterisks, not `†` and `‡`:** nearly every font has them. A row of notes in one chapter gives long marks; that is what numbers are for.
- **Not again on every page:** the width of a mark can change the line breaks, and so the page the mark would depend on. A heading that
  starts a page is known before the layout.
- A page note referenced again in a later chapter gets a mark of that chapter: the marks of a page then never clash.
- One `styles.footnote` for both kinds. A style of their own can come later without breaking anything.

## Impact
- Not breaking. Template format: one value. CLI, API and dependencies: none.
