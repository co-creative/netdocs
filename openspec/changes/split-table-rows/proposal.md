# Table rows that split over pages

## Why
A row taller than a page fails the render, so one long remark in the data stops a report. And a tall row that fits a page always moves
there whole, which leaves a large gap above it.

## What Changes
- A row that doesn't fit on an empty page is **split** between lines instead of failing.
- `splitRows=true` on `:::table` splits every row that doesn't fit in the room left, instead of moving it:

```md
:::table rowsFrom="remarks" splitRows=true
| Date | Remark |
|------|--------|
| {{ date }} | {{ text }} |
:::
```

## Decisions
- All cells of a row break at the same height. Each part has the row's fill, borders and padding; the header row repeats above it.
- At least two lines of the row on each page, as for paragraphs; a row of three lines or fewer moves whole when it fits a page.
- The default stays "a row that fits a page moves whole": existing documents keep their bytes.
- The header row still has to fit on a page, and is never split. `keepTogether` on a table wins while the table fits a page.
- A tagged PDF has one `TR` with its cells over both pages; the layout report has a part of the row on each page; a note is on the page
  of the line that refers to it.

## Impact
- Not breaking: an error becomes a document. Template format: one attribute. CLI and API: none. No dependency.
- Left out: a style for all tables, and choosing where a row breaks.
