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

1. **Combining marks and line breaking for the scripts that print today.** A letter and its accent already become one
   character where Unicode has one. Still to do: place other marks with the font's `mark` and `mkmk` positions (today `q` + U+0303 needs a
   glyph for the accent, which prints where the font puts it by default); break Chinese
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

## Memory and throughput on a server

**Today.** A render holds the bound record, the laid-out document and then the PDF in memory before it writes a byte to the
stream. `tools/measure-memory/measure.cs` measures it: a table of 10,000 rows of four cells allocates about 71 MB in total
(7 KB per row) and has at most about 48 MB in use. Of what 1.5.0 had in use, 36 MB was really held: 23 MB for the layout and 13 MB
for the record. The PDF itself is 0.7 MB. That doesn't matter for an invoice; it does for a server that renders long reports in parallel.

Next would be to write pages to the stream as they are finished, where the document allows it. Only that takes the layout out of
memory: writing just the PDF's bytes earlier would save less than 1 MB. `Page {page} of {pages}`, a table of contents and the
promise that nothing is written when a render fails all need the whole layout first, so this is a choice for the caller, not a new
default.

**On a server** the garbage collector limits how many documents are rendered per second, and
[more-documents-per-second](openspec/changes/archive/2026-12-29-more-documents-per-second/proposal.md) and [render-a-run](openspec/changes/archive/2026-12-29-render-a-run/proposal.md)
reduced its work: an invoice allocates 75% less than in 1.5.0, a report 64% and a table 74%. [On a server](docs/LIBRARY_USAGE.md#on-a-server) has the numbers and what an application can do.

**Next for invoices: font subsets kept between documents.** Writing the embedded fonts takes about half the time of an invoice. Of 2,000 invoices to
made-up customers (names, streets and cities from lists of 10 to 20), 82% of the subsets had the same characters as an earlier one. Real
data will repeat less, so this needs a measurement with real names, and a limit on what is kept.

**Decision (December 2026): not page by page yet.** Its gain would be only for tables of thousands of rows rendered in parallel: 24 of 400
pages at the same time take 2.5 GB. A limit on how many run at once solves that today: 12 threads render 95% as many in two thirds
of the memory. Writing pages early needs a second path through layout and writer, and a caller who accepts half a PDF when a render fails. It
comes when somebody has to render documents that don't fit in memory one at a time, or can't limit them.

## Layout engine

**Today.** The engine is split: `PageFlow` has the cursor and the page breaks, and each kind of block (text, tables, code,
images, tables of contents, columns, floats, positioned blocks) and the keep rules are a part of their own on top of it.
`FlowArea` places flow blocks from their start edge, so a right-to-left body needs no second rewrite of the placing; what
is inside a line, and the direction itself, is still left to right. `tools/compare-output/compare.sh` shows that a
refactoring leaves the output the same.

Table rows split over pages, justified text can be broken for even spaces, and declared fonts can use their ligatures. Nothing is
left here before Hebrew and Arabic, which touch the same code.
