# Roadmap

The goal is the best library for producing business documents and books as PDF from .NET. This page lists the larger
work that is wanted but not started. Nothing here is promised for a version; each item starts as an OpenSpec change in
[openspec/](openspec/). What is already there is in the [documentation](https://co-creative.github.io/netdocs/).

## Languages: complex scripts and right-to-left text

**Today.** Text in Hebrew, Arabic, Syriac, the Indic scripts, Thai, Lao, Khmer, Myanmar, Tibetan and similar scripts
fails with an error that names the script. Latin, Greek, Cyrillic, Armenian, Georgian, and Chinese, Japanese and Korean
characters print.

**Feasible, in this order.** The library takes managed code only, so HarfBuzz (native) isn't an option: each step is our
own code, tested against HarfBuzz's output, as pair kerning already is.

**Under way: one place that turns text into glyphs.** Measuring, line breaking and the PDF take their glyphs from
`IFontMetrics.Shape`, and a glyph knows the characters it stands for. Every step below adds to that. Still to do: runs that
keep their glyphs where shaping looks across a change of style, and "start" and "end" instead of left and right.

1. **Combining marks and line breaking for the scripts that print today.** Compose text to NFC and place marks with the
   font's `mark` and `mkmk` positions (today `e` + U+0301 needs a glyph for the accent, which prints where the font puts it by default); break Chinese
   and Japanese text between characters, by the rules of UAX #14 (today a line without spaces breaks only as a word that is
   too long).
2. **Hebrew.** The bidirectional algorithm (UAX #9), a base direction per document and per block, and mirrored
   brackets, alignment, lists and tables. Its letters don't join, so it needs no shaping beyond step 1. This is the step that
   touches the layout most.
3. **Arabic.** Joining forms, required ligatures and marks from the font's `GSUB` and `GPOS` tables. The glyphs of a line
   then no longer follow its characters one by one, which reaches measuring, line breaking, the PDF's text mapping and
   the SVG pages.
4. **Indic scripts, Khmer and Myanmar**, which reorder letters per syllable, **and Thai and Lao**, which need a
   dictionary to find where a line may break. Each is a project of its own; they come when somebody needs them.

Steps 1 to 3 are realistic. Step 4 is possible, but large for the documents it opens up.

## Memory

**Today.** A render holds the laid-out document, then the whole PDF, in memory before it writes a byte to the stream. A
table costs about 20 KB of allocations per row: about 200 MB in total, though not at once, for 10,000 rows. That
doesn't matter for an invoice; it does for a server that renders long reports in parallel.

1. Measure what lives and what is only allocated (per row, per run, per page), and keep that benchmark in the repository.
2. Allocate less in the layout: share styles and font lookups between the cells of a column, and don't copy text per run.
3. Write pages to the stream as they are finished, where the document allows it. `Page {page} of {pages}`, a table of contents and
   the promise that nothing is written when a render fails all need the whole layout first, so this is a choice for
   the caller, not a new default.

## Layout engine

**Today.** Measuring (`BlockMeasurer`), the pages and the layout report (`PageCanvas`), the structure tree (`StructureBuilder`),
notes (`PageFootnotes`), bands (`PageFurniture`) and the marks of lists and quotes (`ContainerMarks`) are parts of their own. What
decides where a page ends is still one class of about 1,800 lines, `LayoutState`: floats, columns, keep rules, tables and text
share its cursor, so each new feature costs more than the last.

1. Go on with the split, without changing a byte of the output: the cursor and the page breaks as one part, which places
   blocks from the start side instead of the left, so right-to-left text needs no second rewrite; then tables, the
   table of contents, columns, floats and the keep rules on top of it, each with its own state and tests. `tools/compare-output/compare.sh` shows that the output stays the same.
2. Then what the split makes affordable: table rows that split over pages, and line breaking over a whole paragraph
   for more even justified text.

This comes before Hebrew and Arabic, which touch the same code.

## Smaller items

- Pair kerning for the PDF standard fonts (Helvetica, Times), which have no kerning today: declared fonts do.
- Ligatures (`fi`, `fl`) for declared fonts, off by default.
