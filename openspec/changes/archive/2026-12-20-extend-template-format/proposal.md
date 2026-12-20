## Why

Building the brand examples (Aurora Studio, Helix Labs, Maison Verte, Van Dam Advocaten) showed gaps in the template
format that every real document set runs into (follow-up F.6 of `add-playground-review`): one text font per document,
text always black, a letterhead only on page 1 and no first page with its own header or footer, headings that can't be
centred, no lists or paragraphs repeated from data and no nested data, no line break inside a table cell, and `:::if`
that can't test a string.

## What Changes

- **Heading font:** `theme.headingFontName` names a declared family or a standard font for headings (default: the
  body font).
- **Text colours:** `theme.textColor` and `theme.headingColor` (`#RRGGBB`; default black, the heading colour defaults to
  the text colour).
- **Repeated page furniture:** positioned `:::paragraph` and `:::image` take `pages=this|all|following`: only the page
  they are placed on (the default), that page and every later one, or the later ones only (a letterhead on every page;
  a short header from page 2). `theme.firstPageHeaderText` and `theme.firstPageFooterText` replace the header and
  footer on page 1 (`""` hides them there).
- **Heading alignment:** `defaults.heading.alignment` (`left`, `center`, `right`). Table cells are aligned by their
  column (`:---:`); documented where people look for it.
- **`:::each from=path`:** repeats its content (paragraphs, headings, lists, tables, images, `:::if`, nested `:::each`)
  for every item of an array. Inside it, paths look in the item first, then in the enclosing items, then in the record,
  so `rowsFrom=lines` inside `:::each from=orders` takes each order's lines.
- **`<br>`:** a hard line break wherever inline Markdown is allowed, table cells included (a pipe row is one line, so
  this is the only way to break a cell's text). Other HTML stays rejected.
- **`:::if` conditions:** `path == literal` and `path != literal` (a quoted string, a number, `true`, `false` or
  `null`); a string is true when it isn't empty (`"true"` and `"false"` keep their meaning). `when:` of checks takes the
  same grammar.

## Impact

- Template format: additions only, except that a `:::if` on a string field no longer fails: it tests whether the string
  is empty (**breaking** for a template that relied on that error). No CLI change.
- Library API: unchanged. The language service completes the new keys, attributes and directive; the snippet
  catalogue gets `:::each`.

## Non-goals

- Rich or placeholder-bound header and footer text (positioned blocks with `pages=` cover a letterhead).
- `and`/`or` in conditions (nest `:::if`), arithmetic, or comparisons other than equality.
- Alignment per cell; HTML beyond `<br>`.
