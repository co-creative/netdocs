# Book page furniture: running headers, bare pages and facing pages

## Why
Issue #4, slice 2. A book's header carries the chapter title, its title page and chapter openings have no header or
page number, and its pages face each other: inner and outer margins, chapters starting on a right-hand page. Today
the header and footer text is fixed, only page 1 can differ (`firstPageHeaderText`, `firstPageFooterText`), and the
margins are the same on every page.

## What Changes
- **Running headers:** `{h1}` and `{h2}` in `theme.headerText`, `theme.footerText` and their `firstPage` variants
  print the chapter and section title of the page; `{page}` and `{pages}` print the page number there, so the page
  number can move to the header (with `pageNumberText: ""`).
- **Bare pages:** a new directive `:::page header=false footer=false pageNumber=false` leaves the header, the footer
  text or the page number out on the page it is on.
- **Facing pages:** `page.facingPages: true` mirrors the left and right margins on left-hand (even) pages, so
  `marginLeftCm` is the inner margin and `marginRightCm` the outer one. `:::pageBreak side=right` (or `left`) adds a
  blank page when the next page would be on the wrong side; the blank page has no header, footer or page number.

## Impact
- Specs: `markdown-templates` (tokens, the `page` directive, `side=`, `page.facingPages`), `pdf-rendering` (running
  headers, bare pages, mirrored margins, blank pages).
- Code: parser (directive, attributes, page key), document compiler, block mapper, `LayoutEngine` (bands per page,
  page flags, mirrored x), language service, docs.
- No change to the output of templates that don't use them. A header or footer text that contained the literal text
  `{page}`, `{pages}`, `{h1}` or `{h2}` now prints the value instead; no example does.
