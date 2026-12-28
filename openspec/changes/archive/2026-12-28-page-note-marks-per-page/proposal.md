# Marks per page, and sources in page notes

## Why
With `page.footnotes: marked` the asterisks count on through a chapter. A page whose only note is marked `**` makes the reader look for
a missing `*`. And a remark at the bottom of the page can't cite one of the numbered sources, which a book with sources at the back needs.

## What Changes

```md
A promise to pay![^*magic]

[^*magic]: Almost magic, but not perfect.[^source]
[^source]: The source.
```

- The marks of page notes start again at `*` on every page. `**` is only for the second note of a page.
- A page note can refer to an endnote. The source gets its number where the text refers to the page note.

## Decisions
- **No setting:** the marks of a page are clear on their own, and there is no use for the old way.
- **The layout settles it:** the width of a mark can move a line, and so the page its mark depends on. The document is laid out with `*`
  everywhere, then again with the marks its pages need, until nothing changes. A document without two notes on a page needs one layout.
- **Always an end:** from the third layout a mark no longer gets shorter, so two notes can't push each other back and forth. The result can be
  a lone `**` in that rare case, never the same mark for two notes on a page. Texts with a note every
  few words needed 2 to 7 layouts, and a limit of 50 only guards against surprises.
- **A note that starts on the next page**, since its own page is full, keeps its mark, and the notes of that page take the others.
- **Only from a page note to an endnote:** an endnote that refers to another one, or a page note to a page note, still fails.

## Impact
- Changes the marks of documents with `page.footnotes: marked` (since 1.3.0). Others don't change by a byte. Minor version.
- Public API, CLI, dependencies and targets: none.
