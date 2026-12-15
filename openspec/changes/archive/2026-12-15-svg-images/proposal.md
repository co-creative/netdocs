## Why

Image blocks accept only PNG and JPEG. Logos, icons, signatures and charts are often SVG files, and today they have
to be converted to PNG first: the result is no longer sharp when zoomed or printed, and it's larger. PDF draws
paths natively, so an SVG can stay vector in the PDF without a new dependency.

## What Changes

- Image blocks accept SVG files (`.svg`) and `data:image/svg+xml` URIs, next to PNG and JPEG, with the same sizing,
  alignment and positioning. The SVG is written as a PDF form XObject: vector paths, embedded once however often
  it's used, the same bytes on every platform.
- A defined subset of static SVG 1.1 is supported: shapes and paths, groups, transforms, fills and strokes with
  solid colours or linear and radial gradients (opacity, dashes, caps, joins, fill rule), `viewBox` and
  `preserveAspectRatio`, `<use>` of elements in the same file, and presentation attributes in `style=""`.
  Gradients become PDF shadings (axial and radial), so they stay smooth at any zoom.
- Anything outside the subset (text, patterns, clip paths, masks, filters, embedded raster images,
  `<style>` sheets, scripts, animation, external references) fails validation, naming the element or property.
  Editor metadata (`<title>`, `<desc>`, `<metadata>`, elements and attributes in foreign namespaces such as
  Inkscape's) is ignored.
- The XML is parsed safely: no DTDs, no external entities or references, and limits on file size, element count and
  path length.

Not breaking: PNG and JPEG behave as before; templates without SVG produce the same bytes.

Non-goals: SVG text (fonts would bypass the declared-font rule), clipping and masks (a possible later change),
`repeat`/`reflect` gradient spreads and stop opacity that varies along a gradient, CSS selectors, rasterising SVG.

## Capabilities

### New Capabilities

- `svg-images`: which SVG content is supported, how it is drawn and how unsupported content is reported.

### Modified Capabilities

- `pdf-rendering`: image blocks accept SVG next to PNG and JPEG.

## Impact

- `Net.Code.Pdf.Templating`: `Rendering/Images/` (an SVG parser and a converter to PDF content), image format
  detection, `DocumentResources`, `PdfPainter` (form XObjects next to image XObjects), validation messages.
  `System.Xml` only: no package dependency, works in the browser.
- PDF/A: form XObjects with DeviceRGB colours and constant opacity are allowed in PDF/A-2b/3b (the output intent is
  sRGB); the veraPDF CI job gets an SVG sample.
- Docs (`template-format.md`, library usage, release notes), an SVG in the examples and the playground.
