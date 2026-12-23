# Design

### Where the fallback is chosen
In layout, before lines are broken: `TextLayouter` splits each styled span into runs by face. A character the span's
face can render stays in it; otherwise it goes to the first fallback face that can, else it stays (and measuring it
fails with the line and data path, as today). Characters that are never drawn (spaces, tabs, line breaks, the soft
hyphen) always stay in the span's face, so words don't split at a space glyph and a soft hyphen keeps working. The
fallback face is the span's `FontStyle` with a fallback index (1 for the first family); `DocumentResources` resolves
that index before `Code` and `Family`, so the layout report keeps the run's bold, italic and code flags. From there
on a fallback run is an ordinary run: measured, justified, painted (PDF and SVG) and subset like any other.

Text laid out without spans goes through the same split: the header and footer bands (also when a long title is
shortened), the table of contents entries and numbers, list markers and code blocks (broken per character, then
written as one run per face).

### Line height
The line height comes from the faces of the text as before, without the fallback faces: a fallback glyph doesn't
change the spacing of a paragraph.

### Fallback families
Only declared families: a fallback has to be embedded, also for PDF/A, and a standard font has no more characters than
the body font a fallback is for. An unknown or standard name fails validation with its index
(`theme.fallbackFonts[1]`). A missing bold or italic file uses the regular one, as for any family.

### Standard body font
A standard font writes WinAnsi only, and validation rejects other characters before layout. With fallback families
that check would reject exactly what the fallback is for, so it is skipped; layout then fails on a character no font
has, with the line and data path (the standard font's metrics raise the same missing-glyph error as a declared one).

### Rejected
- A fallback per style (`styles.code.fallbackFonts`): one list for the document is what was asked for; the list
  already applies to every face.
- Taking fallback glyphs' ascent into the line height: lines would move apart where a symbol appears.
