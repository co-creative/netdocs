## 1. Parsing

- [ ] 1.1 Format detection: SVG files (`<?xml`/`<svg` after a BOM or whitespace) and `data:image/svg+xml` URIs (base64 and percent-encoded)
- [ ] 1.2 Safe `XmlReader` settings (no DTD, no resolver) and the size, element, nesting and path limits
- [ ] 1.3 SVG document model: elements of the subset, presentation attributes and `style`, inheritance, `use`/`defs` with cycle detection
- [ ] 1.4 Path data tokenizer; arcs to Béziers; basic shapes to paths; transforms; lengths and units; intrinsic size from width/height/viewBox
- [ ] 1.5 Colours: hex, `rgb()`/`rgba()`, `hsl()`/`hsla()`, the SVG keywords, `currentColor`, `none`; paint `url(#id)` with fallback
- [ ] 1.7 Gradients: linear and radial, stops, units, transform, `href` inheritance, focal clamp, unsupported spreads and varying stop opacity
- [ ] 1.6 Validation errors naming the element or property and its line; metadata and foreign namespaces ignored

## 2. Rendering

- [ ] 2.1 Converter to PDF content (paths, fill and stroke operators, fill rule, line style, dashes, `/ExtGState` for opacity)
- [ ] 2.5 Gradients as shading patterns (axial, radial, stitching functions, pattern matrix in form space)
- [ ] 2.2 Form XObject written once per content hash; `PdfPainter` draws it like an image; layout uses the intrinsic aspect ratio
- [ ] 2.3 Determinism test (same bytes twice) and a PdfPig read-back test (form XObject, no image XObject)
- [ ] 2.4 PDF/A: an SVG sample in the CI veraPDF job

## 3. Docs and examples

- [ ] 3.1 `template-format.md` (image block: SVG subset, how to export a compatible SVG), library usage, release notes
- [ ] 3.2 An SVG logo in the examples and the playground assets; site build and playground tests still pass
