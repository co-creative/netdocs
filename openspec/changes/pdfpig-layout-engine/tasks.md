## 1. Fonts and model

- [ ] 1.1 Add the `fonts:` front-matter section (family → regular/bold/italic/boldItalic paths) to parser, spec model and validator
- [ ] 1.2 Implement `FontRegistry` (declared TrueType, standard-14 with aliases, error for unknown names) and `IFontMetrics`
- [ ] 1.3 Validate: font files exist and are TrueType, standard-font text stays within WinAnsi, images are PNG/JPEG
- [ ] 1.4 Tests for font resolution and the new validation errors

## 2. Layout engine

- [ ] 2.1 Define the laid-out page model (text runs, images, lines, rectangles) and `LayoutEngine` skeleton with margins and header/footer bands
- [ ] 2.2 Text: line breaking, long-word breaking, alignment incl. justify, headings and paragraphs with current spacing
- [ ] 2.3 Pagination: flow across pages, page-break block, positioned blocks outside the flow
- [ ] 2.4 Tables: column widths (fixed, shared, scaled), cell wrapping and alignment, zebra, repeated header, atomic rows, oversized-row error
- [ ] 2.5 Images (flow and positioned, aspect ratio), dividers, spacers, positioned frames with border and padding
- [ ] 2.6 Header text, footer text and "page X / Y" after body layout
- [ ] 2.7 Layout unit tests for every requirement in `specs/pdf-rendering/spec.md`

## 3. PdfPig painter and determinism

- [ ] 3.1 `PdfPigPainter`: write pages, fonts (first-use order), text runs, images, lines, rectangles, colours
- [ ] 3.2 Fixed default creation date; content-derived `/ID` patched in place
- [ ] 3.3 Replace `DocumentTemplateRenderer` with layout + painter behind `IDocumentTemplateRenderer`
- [ ] 3.4 Tests: byte-identical double render, text read-back with spaces (`page.Text`), page count, embedded font present

## 4. Remove PDFsharp and switch platforms

- [ ] 4.1 Remove PDFsharp-MigraDoc and the `System.Security.Cryptography.Pkcs` override; the Century Gothic fallback goes with them
- [ ] 4.2 Convert `example/invoices/assets/logo.bmp` to PNG; switch the fiscal example to Arial and document brand fonts in its README
- [ ] 4.3 Move CI to `ubuntu-latest`; update the agent rules (CI, licence pin note, determinism) and run `apm install` + `apm compile`
- [ ] 4.4 Update `docs/templating/template-format.md` (fonts, image formats, breaking changes)

## 5. Review

- [ ] 5.1 Re-render both examples; owner compares them with the MigraDoc output and approves the look
- [ ] 5.2 `openspec validate pdfpig-layout-engine` and archive after merge
