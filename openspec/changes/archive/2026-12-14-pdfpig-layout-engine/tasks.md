## 1. Fonts and model

- [x] 1.1 Add the `fonts:` front-matter section (family → regular/bold/italic/boldItalic paths) to parser, spec model and validator
- [x] 1.2 Implement `FontRegistry` (declared TrueType, standard-14 with aliases, error for unknown names) and `IFontMetrics`
- [x] 1.3 Validate: font files exist and are TrueType, standard-font text stays within WinAnsi, images are PNG/JPEG
- [x] 1.4 Tests for font resolution and the new validation errors

## 2. Layout engine

- [x] 2.1 Define the laid-out page model (text runs, images, lines, rectangles) and `LayoutEngine` skeleton with margins and header/footer bands
- [x] 2.2 Text: line breaking, long-word breaking, alignment incl. justify, headings and paragraphs with current spacing
- [x] 2.3 Pagination: flow across pages, page-break block, positioned blocks outside the flow
- [x] 2.4 Tables: column widths (fixed, shared, scaled), cell wrapping and alignment, zebra, repeated header, atomic rows, oversized-row error
- [x] 2.5 Images (flow and positioned, aspect ratio), dividers, spacers, positioned frames with border and padding
- [x] 2.6 Header text, footer text and "page X / Y" after body layout
- [x] 2.7 Layout unit tests for every requirement in `specs/pdf-rendering/spec.md`

## 3. PdfPig painter and determinism

- [x] 3.1 `PdfPigPainter`: write pages, fonts (first-use order), text runs, images, lines, rectangles, colours
- [x] 3.2 Fixed default creation date; content-derived `/ID` patched in place
- [x] 3.3 Replace `DocumentTemplateRenderer` with layout + painter behind `IDocumentTemplateRenderer`
- [x] 3.4 Tests: byte-identical double render, text read-back with spaces (`page.Text`), page count, embedded font present

## 4. Remove PDFsharp and switch platforms

- [x] 4.1 Remove PDFsharp-MigraDoc and the `System.Security.Cryptography.Pkcs` override; the Century Gothic fallback goes with them
- [x] 4.2 Convert `example/invoices/assets/logo.bmp` to PNG; switch the fiscal example to Arial and document brand fonts in its README
- [x] 4.3 Move CI to `ubuntu-latest`; update the agent rules (CI, licence pin note, determinism) and run `apm install` + `apm compile`
- [x] 4.4 Update `docs/templating/template-format.md` (fonts, image formats, breaking changes)

## 5. Review

- [x] 5.1 Re-render both examples; owner compares them with the MigraDoc output and approves the look (closed by the owner on 2026-12-14: the PdfPig writer was replaced by `own-pdf-writer`; the current examples are rendered on the documentation site)
- [x] 5.2 `openspec validate pdfpig-layout-engine` and archive after merge

## Notes

- 1.3: standard-font text is limited to printable ASCII, not WinAnsi (PdfPig 0.1.16 writes standard fonts with
  StandardEncoding); see design.md, Implementation Notes.
- 4.2: the fiscal example embeds Lato (SIL OFL) instead of switching to Arial, because Arial maps to a standard font
  that can't write `Ethiopië`; its README documents brand fonts.
- 5.1: both examples were re-rendered and compared with the MigraDoc output by text and layout (same content, same
  positions of the positioned blocks; slightly tighter spacing). The owner's visual approval is still open.
- 5.2: `openspec validate pdfpig-layout-engine --strict` passes; archiving waits for the merge.
- Review fixes: 1/2/4-bit grayscale PNGs and interlaced palette PNGs, which PdfPig 0.1.16 can't decode, are rewritten
  to 8-bit indexed PNGs before embedding (`PngNormalizer`); a TrueType face with more than 255 distinct characters
  is embedded once per 255 characters instead of failing. Both are covered by tests (`PngImageTests`,
  `PdfRenderingTests`) and described in design.md, Implementation Notes.

## Superseded in part (2026-12-14)

The PdfPig writer (D1) was replaced by the own writer (`openspec/changes/archive/2026-12-14-own-pdf-writer`). The
layout engine, fonts-declared rule and the spec stay valid; the notes above about PdfPig 0.1.16 limits (printable
ASCII standard fonts, 255 characters per TrueType copy, `PngNormalizer`) no longer apply. Rendered pages are
pixel-identical to the PdfPig output under pdfium, so 5.1 can be judged on the current output.
