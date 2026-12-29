# Links on repeated content in tagged PDFs

## Why
Text or an image with a link and `pages=all` or `pages=following`, and a link in the header row of a table that goes on over the pages, get
a clickable area on every page. On the later pages it is in no `Link` element, because the copies are page furniture. A document that says
`accessibility: pdfua-1` then isn't PDF/UA. veraPDF 1.30.3 reports 7.18.5-1, 7.18.5-2 and 7.18.1-2 for each of these cases, and passes the
same document without the link.

## What Changes

```md
:::image path="logo.png" left=16 top=1 pages=all alt="Northwind" link="https://northwind.example"
:::
```

- The clickable areas on the later pages belong to the `Link` element of the original, which then has one annotation per page.
- The copies themselves stay artifacts: a screen reader reads the content once, and the link works on every page.
- With `pages=following` nothing is drawn on the block's own page. Its `Link` element then has only the annotations.
- Every annotation is described by the text of its link, or by the alternative text of its image.

## Decisions
- **One element, several annotations.** PDF allows it, and a link that wraps over two lines already works this way. A prototype of it passed
  veraPDF for PDF/UA-1 and PDF/A-2b in all four cases.
- **Not a new element per page:** a screen reader would read the letterhead's link again on every page.
- **Not without the link:** leaving the clickable area out of tagged copies would comply too, but takes a working link away.
- **Every tagged PDF**, not only `pdfua-1`: `tagged: true` gives the same structure without the claim.

## Risks
- Not known from the prototype: how screen readers present a link element with annotations on many pages. To try in NVDA with one sample
  before the release. Skipped: not tried.

## Impact
- A bug fix, a patch version. Only tagged documents with a link on repeated content change; all others stay the same to the byte.
- Public API, template syntax, CLI, dependencies and targets: none.
