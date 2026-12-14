## Context

A spike (a Blazor WebAssembly app rendering the examples) showed two failures: `MD5` is unsupported on browser-wasm
(every render), and Blazor loads only the ICU slice for the browser's language group, so `culture: nl-BE` failed in
an English browser. After the fix, the browser renders the invoice in about 30 ms (145 ms for the first render), and
its bytes equal the desktop render's.

## Decisions

- **Own MD5, not SHA-256 or another identifier.** The PDF format prescribes MD5 for `/CheckSum`, and a different
  `/ID` hash would change every PDF's bytes. A managed RFC 1321 implementation (about 100 lines, constants written
  out, no floating point) keeps the bytes; tests compare it with the platform's MD5.
- **`SupportedPlatform browser`** in the library: the platform analyzer turns any browser-unsupported API into a
  build error (warnings are errors), so the regression can't come back silently.
- **Culture data is the app's choice.** The playground sets `BlazorWebAssemblyLoadAllGlobalizationData`; the library
  docs tell Blazor users to do the same or to use cultures from their slice. The library doesn't change.
- **Playground modelled on graph's:** one component, plain textareas (no JS editor), a 400 ms debounce, rendering on
  the UI thread (fast enough), state in the query string (`sample=`, or `template=`/`data=` as deflate + base64url).
  Differences: the preview is a PDF in an iframe (a blob URL, the previous one revoked); the page follows the site's
  light/dark choice (same origin, same `localStorage` key) instead of being dark only.
- **Assets by file name.** Samples reference fonts and images with relative paths (`../fonts/Lato-Regular.ttf`); the
  playground resolves any path by its file name against the embedded Lato faces and the invoice logo, and lists them.
  Users can't upload files (a possible later step); `data:` URI images work.
- **Data like the CLI:** a JSON array of records (an object is accepted as one record); with several records the user
  picks which one to preview. Records are passed as `JsonElement`, no reflection.
- **Site integration without generator changes:** `tools/build-site.sh` publishes the playground into
  `<output>/playground`; the site build keeps it (`--keep`) and `site.json` lists it as an optional folder, so a docs
  build without it still passes. `<base href="./">` makes it work under any path, so no base-href rewrite.

## Risks

- Download size (about 12 MB, mostly the runtime and ICU data): only for people who open the playground; GitHub Pages
  compresses the files.
- The browser's PDF viewer differs per browser (some mobile browsers don't show PDFs inline); the download link stays.
