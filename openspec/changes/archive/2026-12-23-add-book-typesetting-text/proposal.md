# Book typesetting: text, captions, boxes and data-less rendering

## Why
Issue #4 lists what still keeps a book made with netdocs from looking typeset: no leading setting, no first-line
indent, images without captions, block quotes that can't be boxed, and a `[{}]` data file for a book that has no
data. This change is the first slice of #4: everything that changes how text and blocks are set, nothing that changes
pagination rules (page furniture, facing pages, page-bottom notes, fallback fonts, hyphenation and SVG text follow as
their own changes).

## What Changes
- **Line height:** `theme.lineHeight` (a multiple of the font size, 1 to 3) for every text block, and `lineHeight`
  on each text style (`heading`, `h1`..`h5`, `paragraph`, `list`, `quote`, `caption`). Unset keeps the font's own
  line spacing, so existing output doesn't change.
- **First-line indent:** `styles.paragraph.firstLineIndent` (cm) indents the first line of a paragraph that follows
  another paragraph in the same place (not after a heading, list, quote, image, table, code block or directive).
- **Captions:** an image's title, `![alt](figure.png "Caption")`, prints as a caption under it in the new `caption`
  style, on the same page as the image.
- **Boxed quotes:** `styles.quote` takes `background`, `border` (`left`, the default, `box` or `none`),
  `borderColor` and `padding` (cm).
- **No data:** `--data` becomes optional for `template render`, `check`, `snapshot` and `layout`; without it the
  template renders one empty record, as with `[{}]`.

## Impact
- Specs: `markdown-templates` (styles, captions), `pdf-rendering` (line height, indent, boxes), `document-generation`
  (the CLI without data).
- Code: parser and brand merge (new keys), `ElementStyles`, `LayoutBlockMapper`, `LayoutEngine`, `TextLayouter`
  (first-line indent), the CLI commands, the language service, docs.
- No change to the output of templates that don't use the new keys; image titles aren't used by any example.
