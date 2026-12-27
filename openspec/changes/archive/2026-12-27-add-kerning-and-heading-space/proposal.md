# Pair kerning, and space before headings

## Why
Text looked less finished than from other tools: `AV` and `To` had gaps, and a heading stood as close to the text above it as to its
own, unless the template set `spaceBefore`.

## What Changes
- **Kerning** with the font's own pairs: the `kern` feature of `GPOS`, else the `kern` table. The same in measuring, in the PDF
  (`TJ`) and in the SVG pages (a `kern` table in the embedded subset). None beside a space, in fixed-pitch fonts or between
  two faces.
- **Default space before headings**: 0.5, 0.4 and 0.3 cm for `h1`, `h2` and `h3`, 0.2 cm for `h4` to `h6`, left out at the top of a page.

## Decisions
- No setting to turn kerning off: a font's pairs are part of its design. Add one when somebody needs it.
- Spaces aren't kerned: a line's width then doesn't depend on where it breaks, and justification keeps its meaning.
- The standard fonts aren't kerned: their pairs aren't bundled.
- The page top keeps only the space a style sets (as before): the default doesn't push down a heading with `pageBreakBefore`.

## Impact
- **A visible change** to every document with a declared font or a heading: lines and pages can break elsewhere. In the release notes,
  with the setting for the old heading space.
- API and CLI: none. Specs: `pdf-rendering`, `markdown-templates`.
