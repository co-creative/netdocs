## Context

`DocumentResources.LoadImage` reads an asset, detects PNG or JPEG from the header and builds a `PdfImage` (an image
XObject); `PdfPainter` adds it to the page's `/XObject` resources and draws it with `cm` and `Do`, scaled to the box
the layout engine computed from the image's pixel size. The library has its own PDF writer and content-stream
builder, and must stay dependency-free, deterministic and browser-compatible.

## Decisions

- **Form XObject, drawn like an image.** An SVG becomes a form XObject (`/Subtype /Form`, `/BBox` = the SVG's
  natural size in points; the content maps the `viewBox` into it), so the painter's `cm … Do` and the per-page
  `/XObject` dictionary don't change: it scales the form by the laid-out size over the natural size. (A unit-square
  box would lose precision: PDF numbers are written with 5 decimals.) Deduplication uses the same content hash as images. The layout needs only the intrinsic aspect ratio.
- **Intrinsic size.** From `width`/`height` (in `px`, `pt`, `mm`, `cm`, `in`; unitless = px at 96 dpi), else from the
  `viewBox`. Without either, validation fails (the SVG has no size or aspect ratio of its own).
- **Own parser on `System.Xml`.** `XmlReader` with `DtdProcessing.Ignore` and no resolver: the DOCTYPE line
  editors write is skipped unprocessed, and an entity reference is then an undeclared entity, which fails. SVG
  namespace only; title, desc, metadata and foreign-namespace (editor) content are skipped.
  Path data parsed by a small tokenizer; elliptical arcs converted to cubic Béziers (SVG implementation notes F.6);
  `rect` with `rx`/`ry`, `circle`, `ellipse` written as Béziers (4 segments, the standard kappa).
- **Styles.** Presentation attributes and `style="prop: value"` declarations, inherited down the tree as SVG
  specifies (`fill`, `stroke`, `stroke-*`, `fill-rule`, `opacity`, `fill-opacity`, `stroke-opacity`, `display`,
  `visibility`). Colours: `#rgb`, `#rrggbb`, `rgb()` (numbers or percentages), the 147 SVG colour keywords, `none`,
  `currentColor` (with `color`). Opacity below 1 uses an `/ExtGState` with `/ca`/`/CA`; group `opacity` is applied
  per shape (documented: overlapping shapes in a semi-transparent group look different from a browser).
- **Gradients as shading patterns.** `linearGradient` and `radialGradient` (in `defs` or anywhere, `href`
  inheritance of attributes and stops, `gradientUnits`, `gradientTransform`) become `/PatternType 2` patterns with an
  axial (type 2) or radial (type 3) shading in DeviceRGB, `/Extend [true true]` (= `spreadMethod="pad"`). The stops
  become a stitching function (type 3) of linear functions (type 2); equal offsets give a hard edge. The pattern
  matrix is the element's transform in form space (patterns inside a form map to the form's space) times the
  gradient's units and transform; `objectBoundingBox` uses the exact geometry bounds (Bézier extrema). The focal
  point of a radial gradient is moved inside the circle when it lies outside (SVG 1.1). One stop paints a solid
  colour; a zero-size bounding box paints nothing. Stop opacity that is the same for every stop multiplies the
  fill or stroke opacity; varying stop opacity (it would need a soft mask) and `repeat`/`reflect` fail validation.
- **Strict about the rest.** Unsupported elements and properties fail validation with the SVG's line, so a logo never
  renders silently wrong. Metadata elements and foreign-namespace content are skipped. Units other than
  px/pt/mm/cm/in/%: rejected; `%` only for `width`/`height` of the root (meaning: use the viewBox).
- **Determinism.** Numbers written with the content builder's invariant formatting; no dictionary ordering in the
  output.
- **Limits.** At most 5 MB of SVG, 20 000 elements, 1 000 000 path commands, nesting depth 64, `<use>` chains
  without cycles and at most 32 deep. Exceeding a limit fails validation (protects a server rendering user SVGs).
- **Data URIs.** `data:image/svg+xml;base64,…` and `data:image/svg+xml,` with percent-encoding (`utf8` charset).

## Risks

- Editors write SVG in many styles; the subset may reject files people expect to work (most often text, clip paths
  and `<style>`). The error names the element, and the docs say how to export a compatible SVG (text to paths,
  "presentation attributes" style setting). Clipping is the likely next change.
- Small differences in stroke joins and arc approximation from a browser rendering; not visible at normal sizes.
