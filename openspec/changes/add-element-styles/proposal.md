## Why

The look of a Markdown element can only be set for all headings at once (`theme.headingFontName`,
`theme.headingColor`, `defaults.heading.alignment`) or not at all: heading sizes are fixed at 18, 14 and 12 pt, `####`
fails validation, and lists, quotes, code blocks and tables always take the body text's size and colour. To get a
bigger title or a smaller table, a template falls back to `:::paragraph fontSize=... bold=true`. That loses what the
Markdown said: the text is no longer a heading in a tagged PDF, and it isn't kept with the block after it.

## What Changes

- **`styles:` section** in the front matter and in brand files, one entry per Markdown element: `heading` (every
  level), `h1` to `h5`, `paragraph`, `list`, `quote`, `code`, `table.header` and `table.body`.
- **Properties:** `fontName`, `fontSize`, `bold`, `italic`, `color`, `alignment`, `spaceBefore` and `spaceAfter`
  (cm). `table.header` also takes `background`. Code takes no `bold`, `italic` or `alignment`; table cells take no
  `alignment` (their column aligns them) and no spacing. An entry may be written as an indented section or inline:
  `h1: { fontSize: 24, color: "#312E81" }`.
- **Precedence**, key by key: built-in default, then `heading` for `h1` to `h5`, then the level; a paragraph inside a
  quote or list item takes `paragraph`, then `quote`, then `list`, the innermost container last; attributes of a
  `:::paragraph` win over every style. A template overrides its brand key by key.
- **Headings to level 5:** `####` and `#####` render (built-in 11 and 10 pt, bold) and are tagged `H4`/`H5`; level 6
  still fails validation.
- **Breaking:** `theme.headingFontName`, `theme.headingColor`, `defaults.paragraph.alignment` and
  `defaults.heading.alignment` move to `styles.heading.fontName`, `styles.heading.color`, `styles.paragraph.alignment`
  and `styles.heading.alignment`. The old keys fail parsing with a message naming the new one. `theme.fontName`,
  `theme.fontSize`, `theme.textColor` and `theme.codeFontName` stay: they are the base every style starts from.
- The built-in defaults are today's look, so a template without `styles` renders the same bytes.

## Impact

- Template and brand format: the `styles` section; the `defaults` section is removed (**breaking**, see above).
- Rendering: element styles in the layout mapper (fonts per style, colours, spacing); validation checks every
  style's font (declared or standard, embedded for PDF/A, WinAnsi text for a standard font) and colour.
- Language service and the MCP brand completion: the new keys and their values. Effective look (`template look`)
  lists the styles a template or brand sets.
- Library API: unchanged.

## Non-goals

- Styles per class or per instance (`{.note}` attributes); a `:::paragraph` with attributes covers one-offs.
- Styling list markers apart from the list's text, the quote's rule, links (they keep `theme.accentColor`), the
  header and footer bands.
- Heading numbering, underlines, letter spacing, line height.
