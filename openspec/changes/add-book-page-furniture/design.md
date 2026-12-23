# Design

### Running headers
The tokens are resolved per page when the bands are placed, after layout. `{h1}` is the title of the first level-1
heading that starts on the page, else of the last one before it: a chapter opening shows its own chapter, the pages
after it the same chapter. `{h2}` likewise for level 2, but a level-1 heading after the last level-2 heading clears
it (a new chapter has no section yet). The heading text is its plain text, without footnote markers.

The body's top is fixed for the whole document, so the header must reserve its height before layout. The reservation
uses the header text with each token replaced by its widest possible value: the widest level-1 and level-2 heading of
the document (measured in the band font) and the widest page numbers, as `pageNumberText` already does. A header that
would still need more lines on a page is cut to the reserved lines (the last one kept whole), so it never runs into
the body.

### Bare pages
`:::page` is a block with no content: it marks the page the layout is on when it reaches it (a `:::page` right after
a `:::pageBreak` marks the new page). `header=false` leaves out the header text, `footer=false` the footer text and
the page number, `pageNumber=false` the page number only. The page still counts: `{pages}` and later page numbers
don't change. The body keeps its size, so a bare page lays out like any other.

### Facing pages
With `page.facingPages: true`, page 1 is a right-hand page and the even pages are left-hand pages. The layout runs
with the right-hand margins; on a left-hand page every flow item (text, images, rules, boxes, links, anchors and the
layout report's boxes) and the bands shift right by `marginRightCm - marginLeftCm`. Positioned blocks
(`:::paragraph left= top=`, `:::image left= top=`) keep their page coordinates. Shifting when an item is placed,
rather than changing the frame per page, keeps every width the same and the split of blocks over pages unchanged.

`:::pageBreak side=right` starts a new page and, when that is an even page, one more: the page in between is blank,
without header, footer or page number. `side=left` does the same for odd pages. `side` works without `facingPages`
too: it counts pages either way.

### Rejected
- A header text per side (`evenPageHeaderText`): useful (the chapter left, the section right) but not asked for; it
  fits later as another `theme` key.
- Shifting positioned blocks too: they are placed in page coordinates on purpose (a logo, a stamp).
