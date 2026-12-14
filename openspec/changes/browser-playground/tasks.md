## 1. Browser support in the library

- [x] 1.1 Managed MD5 (`Rendering/Pdf/Md5.cs`) for `/ID` and `/CheckSum`; tests against RFC 1321 and the platform MD5
- [x] 1.2 `SupportedPlatform browser` in the library project; check that a browser-unsupported call fails the build
- [x] 1.3 Check that the example PDFs are byte-identical before and after, and that the browser renders the same bytes

## 2. Playground

- [x] 2.1 `Net.Code.Pdf.Playground` (Blazor WebAssembly, not packed) in the solution: editors, samples, assets, preview, download, share links
- [x] 2.2 Tests: share-link encoding, every sample renders, errors are reported
- [x] 2.3 Theme follows the site (light/dark), header links back to the docs

## 3. Site and docs

- [x] 3.1 `tools/build-site.sh` publishes the playground into the site; `site.json` tab and optional folder
- [x] 3.2 Docs: Blazor WebAssembly section in `library-usage.md`, links to the playground, release notes
- [x] 3.3 Repository rules (`.apm`), then `apm compile`
- [ ] 3.4 Local check under a `/netpdf/` path prefix; CI and Pages green after the push
