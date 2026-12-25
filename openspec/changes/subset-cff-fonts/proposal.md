# Subset CFF fonts

## Why
Issue #3 left one thing of its font item open: a `.otf` face with CFF outlines is embedded whole, so a one-page letter in
such a font carries hundreds of kilobytes that TrueType fonts don't.

## What Changes
- A CFF face is embedded as a subset, as a TrueType face is: only the outlines, and the shared subroutines they call, that
  the document uses. The name gets a subset tag. A font that forbids subsetting stays whole.
- The review page (SVG) embeds the same kind of subset.

## Non-goals
CID-keyed CFF fonts (still rejected), CFF2 and variable fonts, font collections.

## Impact
Smaller PDFs; the pages look the same. The bytes of a PDF with a `.otf` font change. No API or template change.
