---
description: Rules specific to netpdf (owned by this repository; compiled into AGENTS.md with the harness rules)
applyTo: "**"
---

# netpdf

A .NET CLI (`netpdf`) to split and merge PDFs, and to render PDFs from Markdown templates plus JSON data. It is a
standalone library, **not yet onboarded** as a co-creative library (see "Pending onboarding" below). It follows the
co-creative rules so that onboarding later is a small step.

- **Stack:** .NET (SDK pinned in `global.json`, shared properties in `Directory.Build.props`), System.CommandLine (CLI),
  PdfPig (only in the CLI for split/merge, and in the tests as an independent reader), `ModelContextProtocol.Core`
  (only in the CLI, for the `netpdf mcp` server), xUnit (tests). The templating
  library has no package dependencies: it writes PDFs with its own writer.
- **Solution `Net.Code.Pdf.slnx`:**
  - `Net.Code.Pdf/`: the CLI (assembly `netpdf`): `Commands/` (`NetPdfCommandLine` builds the System.CommandLine
    commands and calls `PdfCommands`/`TemplateCommands`/`McpCommand`), `Mcp/` (the MCP server for agents: tools over
    the library confined to `--root` by `ConfinedFileSystem`, read-only unless `--allow-write`; resources and the
    `author-template` prompt embedded from `docs/`), `Services/` (split, merge), `Parsing/`, `Validation/`, `IO/`,
    `Models/`.
  - `Net.Code.Pdf.Templating/`: the templating library: Markdown template, then `DocumentTemplateSpec`
    (`Services/`, `Models/`; `Markdown/`: an own CommonMark 0.31.2 parser with GitHub pipe tables and the
    placeholder layer, checked by the spec's examples in `Net.Code.Pdf.UnitTests/CommonMark/`; `MarkdownBodyCompiler`
    turns it into template nodes with styled spans), then validation (`Validation/`), then rendering (`Rendering/`): `Layout/` (our own
    layout engine: typed layout blocks to laid-out pages, tested without writing a PDF), `Fonts/` (declared
    TrueType fonts, own reader and subsetter in `Fonts/TrueType/`, and standard fonts, never OS fonts), `Images/`
    (PNG and JPEG as image XObjects; `Images/Svg/`: SVG parsed with `System.Xml` and converted to a form XObject,
    gradients as shading patterns), `Pdf/` (our own PDF writer: objects, xref, content streams, Type 0 and
    standard fonts), `PdfPainter` (writes the laid-out pages with it). No CLI or
    console concerns here. The public API is `DocumentTemplate` (parse once from a string, file or embedded
    resource; render records to `byte[]` or a `Stream`), with `Abstractions/` (`TemplateOptions`, `RenderSettings`)
    and `Assets/` (`IAssetProvider`: directory, in-memory, embedded resources; `data:` URI images). The CLI's
    `TemplateRenderService` is a thin batch layer on top of it (JSON array, output files, `--force`).
    `LanguageService/` (internal, for editors): `TemplateLanguageService` gives diagnostics, completions and the
    snippet catalogue (`TemplateSnippets`) on half-typed text; the playground calls it through `[JSInvokable]`.
  - `Net.Code.Pdf.Site/`: the documentation site generator (copied from netcsv's `Net.Code.Csv.Site`, Markdig): builds
    `docs/` into `_site/`, failing on pages missing from `docs/site.json` and on broken links. Not packable.
  - `Net.Code.Pdf.Playground/`: the Blazor WebAssembly playground on the site (`/playground/`), modelled on graph's:
    template and JSON editors (CodeMirror 6 with completion, markers and an Insert menu; `wwwroot/js/editors.js`),
    samples embedded from `example/` (assets resolved by file name; fonts served as files in `fonts/` with their
    licences, fetched the first time a template uses one: `PlaygroundAssets`), PDF preview, share links. Not packable; styled
    by the site's `assets/site.css`. Every sample must render (`PlaygroundTests`). The editor bundle
    `wwwroot/lib/codemirror/editor.js` (with `LICENSES.txt`) is committed and built by `tools/playground-editor/`
    (`build.sh`: pinned npm packages, MIT only; rebuild and commit it after changing the versions).
  - `Net.Code.Pdf.UnitTests/`: unit and integration tests for the CLI, the library, the site generator and the
    playground.
- **Build:** `dotnet build Net.Code.Pdf.slnx` (warnings are errors). **Test:** `dotnet test Net.Code.Pdf.slnx`
  (xUnit v3 on Microsoft.Testing.Platform, opted in via `global.json`; all must pass before every push). **Run:** `dotnet run --project Net.Code.Pdf -- <command>`, for example
  `dotnet run --project Net.Code.Pdf -- template validate --template example/invoices/templates/invoice.md`.
- **Docs:** `README.md`, `Net.Code.Pdf.Templating/README.md` (package README), `docs/` (the site at
  `https://jhgbrt.github.io/netpdf/`: navigation in `docs/site.json`, every page listed; `CLI.md` is the CLI reference,
  `RELEASE_NOTES.md` gets every release), `docs/templating/` (template format, library usage and CLI examples; update them with every change to the template syntax, the library API or the
  CLI), `example/` (runnable examples; keep them rendering), `history/adr/` (historical decisions, read only),
  `history/design/` (design notes, not current behaviour), `openspec/` (current proposals and specs).
- **CI:** `.github/workflows/ci.yml` builds, tests and packs (`dotnet pack`, the `.nupkg` uploaded as a workflow
  artifact) on push and pull request on `ubuntu-latest`. Rendering is platform independent
  (fonts are declared and embedded, or PDF standard fonts), and the tests must not depend on Windows (no `C:\` paths or backslash separators; build paths with `Path.Combine`).
  A second job, `conformance`, renders the PDF/A samples (`example/archiving/render-pdfa.cs` and the CLI with
  `--conformance`) and validates them with veraPDF (the `verapdf/cli` Docker image, pinned; a CI-only tool, never a
  dependency); a non-compliant sample fails the build. `pages.yml` runs `tools/build-site.sh` (renders every example
  into the site, publishes the playground into `playground/`, then builds `docs/`) and deploys to GitHub Pages on
  every push to `master`; add a new example to that script and to `docs/EXAMPLES.md`. `release.yml` publishes the
  package to nuget.org on a `v*` tag (see `RELEASING.md`). `docs/` is the site for users of the package and the
  CLI: maintainer material (releasing, history, design) stays outside it.
- **Default branch:** `master` (the delivery rules' "main" means `master` here).

## Library-specific rules

- Templates are Markdown (`.md`, `.markdown`). Scriban `.sbn` templates are the previous format; don't add new ones.
- Data input for `template render` is always a JSON array: one record gives a file, several give a directory plus
  a `--name` pattern. Keep that contract.
- Commands return exit code 0 on success and 1 on failure, with the message on stderr. Never overwrite files
  without `--force`.
- Managed-only dependencies (no native or HTML-to-PDF engines), permissive licences only (MIT, Apache-2.0, BSD;
  SIL OFL for fonts, with the licence file next to the font). Check the licence of every new version before
  upgrading. `Net.Code.Pdf.Templating` must not depend on any PDF library (a test and a CI step on the packed
  `.nuspec` check it). PdfPig, pinned to 0.1.16, is only used by the CLI (split, merge) and the tests (reader):
  don't bring back PDFsharp-MigraDoc (6.5.0 and later are AGPL-3.0) or other PDF engines. Bundled data keeps its
  licence file next to it (`ADOBE-CORE14-NOTICE.txt`, `sRGB2014-LICENSE.txt`, `ENTITIES-NOTICE.txt`, packed into the NuGet package). The
  CommonMark conformance data is CC BY-SA 4.0 test data with its licence in `Net.Code.Pdf.UnitTests/CommonMark/`; it is
  never packed.
- Fonts are declared in the template (`fonts:` front matter, TrueType `.ttf` only) and embedded; never read fonts
  from the operating system. Undeclared names fall back to the PDF standard fonts (Helvetica/Arial, Times,
  Courier), written with WinAnsiEncoding; validation rejects characters outside WinAnsi. TrueType faces are
  embedded once as Type 0 / Identity-H subsets (no character limit, non-BMP characters included).
- The library runs in the browser (Blazor WebAssembly): its project declares `SupportedPlatform browser`, so an API
  the browser lacks (such as `System.Security.Cryptography.MD5`; use the own `Md5`) fails the build.
- Rendering is byte-deterministic: same template, data, assets and settings give the same bytes on every OS and in
  the browser (fixed default creation date, content-derived `/ID`). Keep it that way: no timestamps, GUIDs or
  unordered enumeration in the output; `PdfRenderingTests` and `TemplateRenderingIntegrationTests` check it.
- Archiving (`Rendering/Archiving/`): PDF/A-2b/3b written in the same pass as the pages (`PdfArchiveObjects`):
  the sRGB output intent (ICC `sRGB2014.icc`), the XMP packet (`XmpMetadataWriter`: identification, `dc:title` as a
  language alternative, dates, producer, then the caller's XMP) and attachments (`/EmbeddedFiles`, `/AF`); the
  writer derives `/ID` from the content and every PDF has one trailer. Attachments are generic: the
  library must never know UBL, Factur-X or any other format (they appear only in docs and examples). A change to
  the PDF/A output must keep veraPDF passing; `PdfArchivingTests` check the structure locally.
- `TemplateRenderingIntegrationTests` and `PdfRenderingTests` render through the real layout engine and our PDF
  writer and read the PDFs back with PdfPig (`page.Text` keeps the spaces). Keep the examples rendering.
- A change to the rendered output also changes the approved page snapshots (`example/*/snapshots/`): run
  `tools/snapshot-examples.sh --approve`, look at the changes, and commit the new pages with the change (CI fails on
  unapproved pages).
- C#: nullable enabled, file-scoped namespaces, classes `sealed` (or `static`) by default. Options and results are
  immutable `sealed record`s (`Abstractions/`); the `Document*Spec` models are mutable classes because they're
  built by the parser. New I/O APIs are async and take a `CancellationToken`. Follow the `co-creative-coding` skill.
- The library API is public and versioned `0.1.0-preview.N` (`VersionPrefix`/`VersionSuffix` in
  `Directory.Build.props`): keep parsed templates immutable and thread-safe, keep `RenderAsync` from closing the
  caller's stream, and make every error a `DocumentTemplateException` naming template, line and record.
- Placeholder filters (`number`, `currency`, `percent`, `date`, `default`) format with .NET culture data (ICU);
  without `culture` the invariant culture keeps the old output. Culture glyphs vary between ICU versions: tests
  assert with the culture's own `NumberFormatInfo` (or plain spaces for no-break spaces) where they could differ.
- Every behaviour change gets a test in `Net.Code.Pdf.UnitTests`; integration tests write to a `TempDirectory`.
- New material decisions are OpenSpec changes in `openspec/` (skill `co-creative-specs`), not new ADRs.
- Commits: Conventional Commits (`feat:`, `fix:`, `chore:`, `docs:`, `refactor:`, `test:`), one logical change
  per commit.
- Harness: `apm install` then `apm compile` with **APM 1.0.0**. Edit this file, not the generated
  `AGENTS.md`, `CLAUDE.md` or `.github/instructions/`.

## Delivery
- No branches and no pull requests: commit on `master` and push to `master`. Run the tests before every push; a red
  CI run is yours to fix first, with a new commit (never rewrite pushed history).
- Every push to `master` runs CI (`ci.yml`) and deploys the documentation site and the playground (`pages.yml`).
- A release is a separate, explicit step, only when the user asks for it: `bash tools/release.sh <version>`
  (`RELEASING.md`). It sets the version, dates the release notes, tags `v<version>` and pushes; `release.yml` then
  publishes to nuget.org and deploys the site again with the new version.
- Between releases, record every change users notice under `## Unreleased` at the top of `docs/RELEASE_NOTES.md`, in
  the commit that makes it. Never write the package version by hand in `docs/`: write `{{version}}`, which the site
  build replaces with the latest version on nuget.org.

## Pending onboarding (decisions for the owner; don't do these on your own)

- Rename to `CoCreative.<Area>` and move the repository to the `co-creative` organization.
- Packaging is decided: `Net.Code.Pdf.Templating` on nuget.org (trusted publishing, `release.yml` on a `v*` tag),
  MIT licence. `Net.Code.Pdf` stays free for a future code-first generation core. A rename to `CoCreative.*` would
  now be visible to users (publish the new ID, deprecate the old one).
- Never add app/platform files here (`platform.app.json`, `platform.md`, Dockerfile, infra, platform workflows):
  this is a library.
