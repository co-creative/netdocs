## Why

Users asked whether `Net.Code.Pdf.Templating` works in Blazor WebAssembly. It didn't: the PDF writer hashes the
file identifier (`/ID`) with `System.Security.Cryptography.MD5`, which .NET doesn't support in the browser, so every
render threw. Nothing in the build caught it. With that fixed, the library can also run on the documentation site
itself: a live playground, as the graph library has, lets people try the template format without installing
anything.

## What Changes

- The library computes MD5 (the `/ID` and the embedded-file `/CheckSum`) with its own managed implementation on
  every platform, so the output stays byte-identical everywhere, the browser included.
- The library declares `browser` as a supported platform, so the platform analyzer fails the build on any API the
  browser lacks.
- A new Blazor WebAssembly project, `Net.Code.Pdf.Playground` (not packed), published to `/playground/` on the
  site: a template editor, a JSON data editor, samples (quote, invoice, typography), PDF/A conformance, a live PDF
  preview, download and share links.
- The site gets a Playground tab, and the docs link to it; `library-usage.md` gets a Blazor WebAssembly section
  (culture data, assets, downloads).

Not breaking: no change to the template format, the CLI or the public API, and the PDF bytes don't change.

## Capabilities

### New Capabilities

- `playground`: the browser playground on the documentation site.

### Modified Capabilities

- `pdf-rendering`: platform independence includes the browser (Blazor WebAssembly).
- `documentation-site`: the site includes the playground.

## Impact

- `Net.Code.Pdf.Templating`: `Rendering/Pdf/Md5.cs`, `PdfWriter`, `PdfArchiveObjects`, csproj (`SupportedPlatform`).
- New `Net.Code.Pdf.Playground/` in `Net.Code.Pdf.slnx`; tests in `Net.Code.Pdf.UnitTests`.
- `tools/build-site.sh` publishes the playground into the site; `docs/site.json`, docs pages, release notes.
- Site size: the playground adds about 12 MB of WebAssembly files (the .NET runtime, all ICU culture data, the
  fonts), downloaded only when someone opens it. No cost, no new dependency in the package.
