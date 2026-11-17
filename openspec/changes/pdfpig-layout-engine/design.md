## Context

See proposal.md (Why). Today `DocumentTemplateRenderer` maps a bound `DocumentTemplateSpec` (blocks, page, theme)
onto the MigraDoc object model and lets MigraDoc lay it out and PDFsharp write it. Everything before that (Markdown
parsing, binding, validation, output planning) stays as is. A spike on 2026-11-17 showed that the PdfPig 0.1.16
writer embeds TrueType fonts compactly (a 1 MB font added about 60 KB), renders `€` and Latin accents, reads back
with spaces, and produces PDF/A-3b with an output intent and XMP. Its `/ID` is random.

## Goals / Non-Goals

**Goals:** feature parity with the current block set on PdfPig only; a layout step that can be tested without
writing a PDF; reproducible bytes; no OS font lookup.

**Non-Goals:** a general-purpose layout engine (no inline spans, floats, multi-column, nested tables); see also the
proposal's non-goals.

## Decisions

### D1. PdfPig writer as the PDF backend
PdfPig (Apache-2.0, managed, already referenced) handles the hard parts: TrueType parsing, glyph widths, font
embedding with a ToUnicode map, standard-14 metrics and WinAnsi encoding, PNG decoding with alpha, JPEG
pass-through, PDF/A conformance plumbing.
- *Alternatives:* our own writer (estimated 5–8k lines, 1–2 months plus a long tail; rejected for now, and still
  possible later by vendoring PdfPig's Apache-2.0 writer code); QuestPDF (dual licence, bundles native Skia and qpdf);
  PdfSharpCore (stale fork; its image/font dependencies carry a revenue-limited licence); PeachPDF (BSD, HTML-based,
  pre-1.0); Scryber/VectSharp (LGPL); iText (AGPL).

### D2. Two phases: layout, then paint
`LayoutEngine` turns the spec into a `LaidOutDocument`: pages, each a list of placed items (text runs with font,
size and position; images; lines; filled rectangles). `PdfPigPainter` writes that model with PdfPig. Layout only
needs an `IFontMetrics` (advance widths, ascent, descent, line gap) per resolved font face, so its tests assert
positions and page breaks directly, without parsing PDFs.
- *Alternative:* draw straight into PdfPig while laying out. Rejected: untestable, and page X of Y needs the page
  count before footers are drawn.

### D3. Fonts are declared, embedded, never looked up on the OS
New front-matter section:
```yaml
fonts:
  Brand Sans:
    regular: fonts/BrandSans-Regular.ttf
    bold: fonts/BrandSans-Bold.ttf      # italic, boldItalic optional; missing styles fall back to regular
```
`FontRegistry` resolves a family name: declared family first, then the standard-14 families (Helvetica, Times,
Courier; Arial maps to Helvetica, Times New Roman to Times, Courier New to Courier), otherwise a validation error.
Standard fonts are not embedded and only cover WinAnsi; a character outside it fails validation with a hint to
declare a TrueType font. Only TrueType outlines (`.ttf`) are accepted (PdfPig does not embed CFF/OpenType).
The fiscal-certificate example switches from Century Gothic (an Office font we can't redistribute) to Arial; its
README shows how to declare a brand font.
- *Alternatives:* bundle a default font (e.g. Liberation Sans, SIL OFL): adds a licence category and several MB;
  can be added later without changing the spec. OS font lookup: breaks determinism and containers.

### D4. Text layout
Greedy line breaking on spaces using font metrics; a word wider than the line breaks at the last fitting character.
Line height = (ascent − descent + line gap) × size. Each line is written as one text run including its spaces, so
extraction keeps them. Justified lines are written word by word, each word followed by its space glyph, with the
extra space distributed between words; the last line of a paragraph is left-aligned.

### D5. Pagination and tables
Flow blocks keep the current spacing rules (heading 0.25 cm after, paragraph 0.15 cm, table and image 0.2 cm).
A block that doesn't fit moves to the next page; paragraphs split between lines. Tables: header row drawn at the
start of each page part; rows are atomic; a row taller than the content height is a render error. Positioned
blocks are placed on the page that is current when they occur, outside the flow.

### D6. Page header/footer and page count
The body is laid out first with fixed header/footer bands, so the page count is known before the bands are filled
("page X / Y" plus footer text, header text). Band heights don't depend on Y, so no relayout is needed.

### D7. Determinism
- Creation and modification dates: a fixed default (2000-01-01T00:00:00Z) unless the caller sets one (CLI option
  `--creation-date` added later only if asked for; library option now).
- `/ID`: after `Build()`, the two 16-byte IDs are overwritten in place with the first 16 bytes of a SHA-256 over the
  file with the ID bytes zeroed. Same length, so cross-reference offsets stay valid.
- No dictionaries with unordered enumeration feed the output; fonts and images are added in first-use order.
- *Alternative:* patch PdfPig to take an ID. Possible upstream contribution; the in-place patch works today.

### D8. Images
PNG and JPEG only (PdfPig `AddPng`/`AddJpeg`); the size is read from the image header to keep the aspect ratio.
Other formats fail validation in the existing asset check, before anything is written.

## Risks / Trade-offs

- [PdfPig is 0.1.x and its writer is secondary to its reader] → pin the version, real-render tests on every build,
  fall back to vendoring the writer (Apache-2.0) if a blocking bug isn't fixed upstream.
- [Layout differs visually from MigraDoc (line breaks, metrics)] → re-render the examples and have the owner review
  them side by side before merging; text content is asserted by tests.
- [Standard fonts only cover WinAnsi] → validation error with a clear hint; ERP-like users declare a TrueType font.
- [Own layout code has edge cases (very long words, empty tables, tiny columns)] → layout unit tests per rule in the
  spec, plus property-style tests that no text leaves the content box.

## Migration Plan

One change, merged when the examples render and the owner approved their look. Breaking template points (BMP,
unknown font names) are listed in the docs; rollback is reverting the merge (PDFsharp comes back with it).
