---
description: Rules specific to netdocs, Net.Code.Pdf.Templating and the netpdf CLI (owned by this repository; compiled into AGENTS.md with the harness rules)
applyTo: "**"
---

# netdocs (Net.Code.Pdf.Templating and netpdf)

A .NET library, `Net.Code.Pdf.Templating` on nuget.org, that renders PDFs from Markdown templates plus JSON data or
.NET objects, and a CLI (`netpdf`) that renders templates and splits and merges PDFs. Repository `co-creative/netdocs`
(formerly `netpdf`); the package ID, the namespaces and the `netpdf` command keep their names.

## Repository

- **Stack:** System.CommandLine (CLI), PdfPig (only in the CLI for split/merge, and in the tests as an independent
  reader), `ModelContextProtocol.Core` (only in the CLI, for the `netpdf mcp` server). The templating library has no
  package dependencies: it writes PDFs with its own writer.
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
    resource; render records to `byte[]` or a `Stream`), with `Abstractions/` (`TemplateOptions`, `RenderSettings`; every public type is in the root namespace, and types only
    the library makes have internal constructors)
    and `Assets/` (`IAssetProvider`: directory, in-memory, embedded resources; `data:` URI images). The CLI's
    `TemplateRenderService` is a thin batch layer on top of it (JSON array, output files, `--force`).
    `LanguageService/` (internal, for editors): `TemplateLanguageService` gives diagnostics, completions and the
    snippet catalogue (`TemplateSnippets`) on half-typed text; the playground calls it through `[JSInvokable]`.
  - `Net.Code.Pdf.Site/`: the documentation site host (`DocSite.Run` on `CoCreative.DocSite`, no extensions). The docs'
    `playground/?sample=<name>` links are checked by `PlaygroundTests` (the site has no sample folder).
  - `Net.Code.Pdf.Playground/`: the Blazor WebAssembly playground on the site (`/playground/`), modelled on graph's:
    template and JSON editors (CodeMirror 6 with completion, markers and an Insert menu; `wwwroot/js/editors.js`),
    samples embedded from `example/` (assets resolved by file name; fonts served as files in `fonts/` with their
    licences, fetched the first time a template uses one: `PlaygroundAssets`), PDF preview, share links. Every sample must render (`PlaygroundTests`). The editor bundle
    `wwwroot/lib/codemirror/editor.js` (with `LICENSES.txt`) is committed and built by `tools/playground-editor/`
    (`build.sh`: pinned npm packages, MIT only; rebuild and commit it after changing the versions).
  - `Net.Code.Pdf.UnitTests/`: unit and integration tests for the CLI, the library and the playground.
- **Build:** `dotnet build Net.Code.Pdf.slnx`. **Test:** `dotnet test --solution Net.Code.Pdf.slnx`, then
  `bash tools/ci-extra.sh` after a Release build. **Run:** `dotnet run --project Net.Code.Pdf -- <command>`, for
  example `dotnet run --project Net.Code.Pdf -- template validate --template example/invoices/templates/invoice.md`.
  Two packages are released together, with one version: the library `Net.Code.Pdf.Templating` and the CLI as a .NET
  tool, `Net.Code.Pdf.Cli` (command `netpdf`; it offers no API, so its types are `internal`). The tool ships its
  dependencies' assemblies: when one is added or upgraded, check its licence and notices and update
  `Net.Code.Pdf/THIRD-PARTY-NOTICES.txt` (`CliPackageTests` fails until you do).
- **Docs:** `README.md`, `Net.Code.Pdf.Templating/README.md` (package README), `docs/` (the site at
  `https://co-creative.github.io/netdocs/`; `CLI.md` is the CLI reference), `TEMPLATE_FORMAT.md`, `LIBRARY_USAGE.md` and
  `CLI_EXAMPLES.md`; update them with every change to the template syntax, the library API or the
  CLI; `example/` (runnable examples; keep them rendering), `history/adr/` (historical decisions, read only),
  `history/design/` (design notes, not current behaviour), `openspec/` (current proposals and specs). Maintainer
  material (releasing, history, design) stays outside `docs/`.
- **CI:** rendering is platform independent (fonts are declared and embedded, or PDF standard fonts), and the tests
  must not depend on Windows (no `C:\` paths or backslash separators; build paths with `Path.Combine`).
  `tools/ci-extra.sh` (run by the kit's `ci.yml` and `release.yml`) runs the playground editor's preview test, the
  examples' checks (`template check`) and edge cases (`tools/check-example-cases.sh`), the approved page snapshots
  (`tools/snapshot-examples.sh`) and the packed `.nuspec` check (no dependency, MIT); add a new example with checks to
  its list. `.github/workflows/conformance.yml` (this repository's) renders the PDF/A samples
  (`example/archiving/render-pdfa.cs` and the CLI with `--conformance`) and validates them with veraPDF (the
  `verapdf/cli` Docker image, pinned; a CI-only tool, never a dependency); a non-compliant sample fails it.
  `tools/site-extras.sh` renders every example into the site's `examples/` (kit site runs it); add a new example to
  it and to `docs/EXAMPLES.md`.

## Rules

- Templates are Markdown (`.md`, `.markdown`). Scriban `.sbn` templates are the previous format; don't add new ones.
- Data input for `template render` is always a JSON array: one record gives a file, several give a directory plus
  a `--name` pattern. Without `--data` the commands that take records (`render`, `check`, `snapshot`, `layout`) use
  one empty record, as `[{}]`. Keep that contract.
- Commands return exit code 0 on success and 1 on failure, with the message on stderr. Never overwrite files
  without `--force`.
- Managed-only dependencies (no native or HTML-to-PDF engines), permissive licences only (MIT, Apache-2.0, BSD;
  SIL OFL for fonts, with the licence file next to the font). Check the licence of every new version before
  upgrading. `Net.Code.Pdf.Templating` must not depend on any PDF library (a test and a CI step on the packed
  `.nuspec` check it). PdfPig, pinned to 0.1.16, is only used by the CLI (split, merge) and the tests (reader):
  don't bring back PDFsharp-MigraDoc (6.5.0 and later are AGPL-3.0) or other PDF engines. Bundled data keeps its
  licence file next to it (`ADOBE-CORE14-NOTICE.txt`, `sRGB2014-LICENSE.txt`, `ENTITIES-NOTICE.txt`, `HYPHENATION-NOTICE.txt`, packed
  into the NuGet package; hyphenation patterns are made by `tools/hyphenation/generate.py`). The
  CommonMark conformance data is CC BY-SA 4.0 test data with its licence in `Net.Code.Pdf.UnitTests/CommonMark/`; it is
  never packed.
- Fonts are declared in the template (`fonts:` front matter: `.ttf`, `.otf` with CFF outlines, `.woff`, `.woff2`)
  and embedded; never read fonts from the operating system. WOFF and WOFF2 are unpacked when read
  (`WebFontDecoder`; WOFF2 uses Brotli, unsupported in the browser, so it is guarded there). Undeclared names fall
  back to the PDF standard fonts (Helvetica/Arial, Times, Courier), written with WinAnsiEncoding; validation rejects
  characters outside WinAnsi. TrueType faces are embedded once as Type 0 / Identity-H subsets (no character limit,
  non-BMP characters included); CFF faces as a subset (`CffSubsetter`; whole when in doubt), as a CIDFontType0 with `FontFile3 /OpenType`. The test fonts in
  `Net.Code.Pdf.UnitTests/Fonts/` are made by `tools/make-test-fonts.py`.
- The library targets `net10.0` and `net11.0` from one source without `#if`; the CLI, the tests and the site target
  `net11.0`. `tools/render-net10.cs` (run by `tools/ci-extra.sh`) compares the bytes of both builds.
- Declared fonts are kerned (`Fonts/TrueType/PairKerning.cs`), and the standard fonts and ligatures (`Ligatures.cs`) on request, the same in measuring, the PDF and the SVG pages. Text becomes
  glyphs in one place, `IFontMetrics.Shape`: never look up advances or kerning next to it. Right-to-left
  and complex scripts are rejected (`Fonts/ComplexScripts.cs`), never printed wrongly; `ROADMAP.md` says what comes next.
- Layout (`Rendering/Layout/`): only `PageFlow` moves the cursor and starts pages; a kind of block is placed by its own class
  on top of it (`TextPlacer`, `TablePlacer`, ...), and `LayoutState` only hands blocks out. Place flow blocks with `FlowArea` (from the
  start edge), never with an own sum from the left.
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
- A refactoring of the layout or the PDF writer must not change a byte: run `bash tools/compare-output/compare.sh [baseline]`
  (about 3,000 documents against the latest release, or a given tag or commit; under a minute). First put a bug in the code
  you change, to see that it is covered; if it isn't, extend `tools/compare-output/stress.md` (`stress-new.md` for syntax the
  latest release doesn't know; it is compared once the baseline has that file too) or add a test.
- C#: file-scoped namespaces, classes `sealed` (or `static`) by default. Options and results are
  immutable `sealed record`s (`Abstractions/`); the `Document*Spec` models are mutable classes because they're
  built by the parser. New I/O APIs are async and take a `CancellationToken`. Follow the `co-creative-library-coding` skill.
- The library API is public and versioned semantically (1.0 and later: a breaking change needs a new major version): keep parsed templates immutable and thread-safe, keep
  `RenderAsync` from closing the caller's stream, and make every error a `DocumentTemplateException` naming
  template, line and record.
- Placeholder filters (`number`, `currency`, `percent`, `date`, `default`) format with .NET culture data (ICU);
  without `culture` the invariant culture keeps the old output. Culture glyphs vary between ICU versions: tests
  assert with the culture's own `NumberFormatInfo` (or plain spaces for no-break spaces) where they could differ.
- Integration tests write to a `TempDirectory`. Tests that redirect `Console` run alone (`[NotInParallel]`).
- New material decisions are OpenSpec changes in `openspec/` (skill `co-creative-library-specs`), not new ADRs.
- Commits: Conventional Commits (`feat:`, `fix:`, `chore:`, `docs:`, `refactor:`, `test:`), one logical change
  per commit.
