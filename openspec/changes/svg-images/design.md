## Context

`DocumentResources.LoadImage` reads an asset, detects PNG or JPEG from the header and builds a `PdfImage` (an image
XObject); `PdfPainter` adds it to the page's `/XObject` resources and draws it with `cm` and `Do`, scaled to the box
the layout engine computed from the image's pixel size. The library has its own PDF writer and content-stream
builder, and must stay dependency-free, deterministic and browser-compatible.

## Decisions

- **Form XObject, drawn like an image.** An SVG becomes a form XObject (`/Subtype /Form`, `/BBox` = the viewport,
  `/Matrix` mapping it to a unit square), so the painter's `cm … Do` and the per-page `/XObject` dictionary don't
  change. Deduplication uses the same content hash as images. The layout needs only the intrinsic aspect ratio.
- **Intrinsic size.** From `width`/`height` (in `px`, `pt`, `mm`, `cm`, `in`; unitless = px at 96 dpi), else from the
  `viewBox`. Without either, validation fails: the image block must then give both a width and a height.
- **Own parser on `System.Xml`.** `XmlReader` with `DtdProcessing.Prohibit` and no resolver; SVG namespace only.
  Path data parsed by a small tokenizer; elliptical arcs converted to cubic Béziers (SVG implementation notes F.6);
  `rect` with `rx`/`ry`, `circle`, `ellipse` written as Béziers (4 segments, the standard kappa).
- **Styles.** Presentation attributes and `style="prop: value"` declarations, inherited down the tree as SVG
  specifies (`fill`, `stroke`, `stroke-*`, `fill-rule`, `opacity`, `fill-opacity`, `stroke-opacity`, `display`,
  `visibility`). Colours: `#rgb`, `#rrggbb`, `rgb()` (numbers or percentages), the 147 SVG colour keywords, `none`,
  `currentColor` (with `color`). Opacity below 1 uses an `/ExtGState` with `/ca`/`/CA`; group `opacity` is applied
  per shape (documented: overlapping shapes in a semi-transparent group look different from a browser).
- **Strict about the rest.** Unsupported elements and properties fail validation with the SVG's line, so a logo never
  renders silently wrong. Metadata elements and foreign-namespace content are skipped. Units other than
  px/pt/mm/cm/in/%: rejected; `%` only for `width`/`height` of the root (meaning: use the viewBox).
- **Determinism.** Numbers written with the content builder's invariant formatting; no dictionary ordering in the
  output.
- **Limits.** At most 5 MB of SVG, 20 000 elements, 1 000 000 path commands, nesting depth 64, `<use>` chains
  without cycles and at most 32 deep. Exceeding a limit fails validation (protects a server rendering user SVGs).
- **Data URIs.** `data:image/svg+xml;base64,…` and `data:image/svg+xml,` with percent-encoding (`utf8` charset).

## Risks

- Editors write SVG in many styles; the subset may reject files people expect to work (most often gradients, text
  and `<style>`). The error names the element, and the docs say how to export a compatible SVG (text to paths,
  "presentation attributes" style setting). Gradients and clipping are the likely next change.
- Small differences in stroke joins and arc approximation from a browser rendering; not visible at normal sizes.
