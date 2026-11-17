## Why

Rendering depends on PDFsharp-MigraDoc, which moved from MIT to AGPL-3.0 at 6.5.0 (with a runtime licence check),
so we are frozen on 6.2.4 with no further fixes, and it drags in a vulnerable `System.Security.Cryptography.Pkcs`
we have to override. It also only finds fonts in the Windows font folder, so rendering fails on Linux and in
containers, and its output is not reproducible (timestamp and random document ID). PdfPig, already our dependency
for split/merge (Apache-2.0), can write PDFs with embedded TrueType fonts, PNG/JPEG images, vector drawing and
PDF/A; what it lacks is layout, which is small for our block set. Replacing the renderer now also unblocks in-app
use by the ERP (see `document-generation-api`, `pdfa3-archiving`).

## What Changes

- Replace the MigraDoc renderer with a layout engine of our own on top of the PdfPig writer: line wrapping and
  alignment (left, center, right, justify), headings, paragraphs, positioned frames (border, padding), images,
  dividers, spacers, page breaks, tables (column widths, zebra rows, header row repeated on every page, rows kept
  whole), page header and footer with page number and page count.
- Fonts are explicit and embedded: a template declares font families with their TrueType files (relative to the
  template); undeclared family names fall back to the PDF standard fonts (Helvetica, Times, Courier; `Arial` maps
  to Helvetica). No system font lookup, so output is the same on Windows, Linux and in containers.
- Output is byte-deterministic: the same template, data and options give identical bytes (fixed creation date by
  default, document ID derived from the content).
- Rendered text extracts in reading order with spaces between words.
- Remove PDFsharp-MigraDoc and the `System.Security.Cryptography.Pkcs` override; CI moves to `ubuntu-latest`.
- **BREAKING** (template format): images must be PNG or JPEG; BMP is no longer accepted (the invoice example's
  logo is converted). Visual output changes slightly (different line breaking and font metrics); content does not.
- **BREAKING** (template format, minor): `theme.fontName` must name a declared font family or a standard font; an
  unknown name is a validation error instead of a silent fallback.

CLI surface: unchanged (same commands, options and exit codes).

## Non-goals

- Hyphenation, kerning, right-to-left or complex scripts, inline Markdown styling (bold/italic spans), SVG images.
- Splitting a single table row or a positioned frame across pages.
- New block types or template syntax beyond font declarations (see `document-generation-api`).

## Capabilities

### New Capabilities

- `pdf-rendering`: how a bound document (blocks, page, theme, fonts) becomes a PDF: layout, pagination, fonts,
  images, determinism, text extractability, platform independence.

### Modified Capabilities

(none: `openspec/specs/` has no specs yet)

## Impact

- Code: `Net.Code.Pdf.Templating/Rendering/` rewritten; `Models/` gains font declarations; parser and validator
  learn the `fonts:` front-matter section and the image-format rule. CLI unchanged.
- Dependencies: removes PDFsharp-MigraDoc and the Pkcs override; PdfPig (Apache-2.0) becomes the only PDF
  library. Templating gains a reference to PdfPig.
- Docs and examples: `docs/templating/template-format.md` (fonts, image formats), examples re-rendered, invoice
  logo converted to PNG.
- CI: Linux runner; the real-renderer tests become the regression net.
