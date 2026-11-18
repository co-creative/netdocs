---
description: Rules specific to netpdf (owned by this repository; compiled into AGENTS.md with the harness rules)
applyTo: "**"
---

# netpdf

A .NET CLI (`netpdf`) to split and merge PDFs, and to render PDFs from Markdown templates plus JSON data. It is a
standalone library, **not yet onboarded** as a co-creative library (see "Pending onboarding" below). It follows the
co-creative rules so that onboarding later is a small step.

- **Stack:** .NET (SDK pinned in `global.json`, shared properties in `Directory.Build.props`), System.CommandLine (CLI),
  PdfPig (split/merge and the PDF writer for rendering), xUnit (tests).
- **Solution `Net.Code.Pdf.slnx`:**
  - `Net.Code.Pdf/`: the CLI (assembly `netpdf`): `Commands/` (`NetPdfCommandLine` builds the System.CommandLine
    commands and calls `PdfCommands`/`TemplateCommands`), `Services/` (split, merge), `Parsing/`, `Validation/`,
    `IO/`, `Models/`.
  - `Net.Code.Pdf.Templating/`: the templating library: Markdown template, then `DocumentTemplateSpec`
    (`Services/`, `Models/`), then validation (`Validation/`), then rendering (`Rendering/`): `Layout/` (our own
    layout engine: typed layout blocks to laid-out pages, tested without writing a PDF), `Fonts/` (declared
    TrueType fonts and standard fonts, never OS fonts), `PdfPigPainter` (writes the pages with PdfPig). No CLI or
    console concerns here. The public API is `DocumentTemplate` (parse once from a string, file or embedded
    resource; render records to `byte[]` or a `Stream`), with `Abstractions/` (`TemplateOptions`, `RenderSettings`)
    and `Assets/` (`IAssetProvider`: directory, in-memory, embedded resources; `data:` URI images). The CLI's
    `TemplateRenderService` is a thin batch layer on top of it (JSON array, output files, `--force`).
  - `Net.Code.Pdf.UnitTests/`: unit and integration tests for both projects.
- **Build:** `dotnet build Net.Code.Pdf.slnx` (warnings are errors). **Test:** `dotnet test Net.Code.Pdf.slnx`
  (xUnit v3 on Microsoft.Testing.Platform, opted in via `global.json`; all must pass before every push). **Run:** `dotnet run --project Net.Code.Pdf -- <command>`, for example
  `dotnet run --project Net.Code.Pdf -- template validate --template example/invoices/templates/invoice.md`.
- **Docs:** `README.md`, `Net.Code.Pdf.Templating/README.md` (package README), `docs/templating/` (template format,
  library usage and CLI examples; update them with every change to the template syntax, the library API or the
  CLI), `example/` (runnable examples; keep them rendering), `docs/adr/` (historical decisions, read only),
  `docs/design/` (design notes, not current behaviour), `openspec/` (current proposals and specs).
- **CI:** `.github/workflows/ci.yml` builds, tests and packs (`dotnet pack`, the `.nupkg` uploaded as a workflow
  artifact, never published) on push and pull request on `ubuntu-latest`. Rendering is platform independent
  (fonts are declared and embedded, or PDF standard fonts), and the tests must not depend on Windows (no `C:\` paths or backslash separators; build paths with `Path.Combine`).
  A second job, `conformance`, renders the PDF/A samples (`example/archiving/render-pdfa.cs` and the CLI with
  `--conformance`) and validates them with veraPDF (the `verapdf/cli` Docker image, pinned; a CI-only tool, never a
  dependency); a non-compliant sample fails the build.
- **Default branch:** `master` (the delivery rules' "main" means `master` here).

## Library-specific rules

- Templates are Markdown (`.md`, `.markdown`). Scriban `.sbn` templates are the previous format; don't add new ones.
- Data input for `template render` is always a JSON array: one record gives a file, several give a directory plus
  a `--name` pattern. Keep that contract.
- Commands return exit code 0 on success and 1 on failure, with the message on stderr. Never overwrite files
  without `--force`.
- Managed-only dependencies (no native or HTML-to-PDF engines), permissive licences only (MIT, Apache-2.0, BSD;
  SIL OFL for fonts, with the licence file next to the font). Check the licence of every new version before
  upgrading. PdfPig is pinned to 0.1.16 and is the only PDF library: don't bring back PDFsharp-MigraDoc (6.5.0
  and later are AGPL-3.0) or other PDF engines.
- Fonts are declared in the template (`fonts:` front matter, TrueType `.ttf` only) and embedded; never read fonts
  from the operating system. Undeclared names fall back to the PDF standard fonts (Helvetica/Arial, Times,
  Courier), which PdfPig 0.1.16 can only write for printable ASCII; validation rejects other characters.
- Rendering is byte-deterministic: same template, data, assets and settings give the same bytes on every OS (fixed
  default creation date, content-derived `/ID`). Keep it that way: no timestamps, GUIDs or unordered enumeration
  in the output; `PdfRenderingTests` and `TemplateRenderingIntegrationTests` check it.
- Archiving (`Rendering/Archiving/`): PDF/A-2b/3b through PdfPig's `ArchiveStandard`, plus our own XMP entries
  (`dc:title` as a language alternative, dates) and the caller's XMP; attachments are appended as one incremental
  update (`AttachmentWriter`), after which `DeterministicPdfId` patches every trailer. Attachments are generic: the
  library must never know UBL, Factur-X or any other format (they appear only in docs and examples). A change to
  the PDF/A output must keep veraPDF passing; `PdfArchivingTests` check the structure locally.
- `TemplateRenderingIntegrationTests` and `PdfRenderingTests` render through the real layout engine and PdfPig
  writer and read the PDFs back with PdfPig (`page.Text` keeps the spaces). Keep the examples rendering.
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
- Harness: `apm install` then `apm compile` with **APM 0.34.0** (not 0.35.0). Edit this file, not the generated
  `AGENTS.md`, `CLAUDE.md`, `.claude/rules/` or `.github/instructions/`.

## Pending onboarding (decisions for the owner; don't do these on your own)

- Rename to `CoCreative.<Area>` and move the repository to the `co-creative` organization.
- Packaging: `Net.Code.Pdf.Templating` already has package metadata, a package README and version
  `0.1.0-preview.1`, and CI packs it as a workflow artifact. Still open: the final package name, a licence (the
  repository has no licence file, so the package has no licence expression) and a `v*` tag workflow publishing to
  `https://nuget.pkg.github.com/co-creative/index.json` (see the co-creative packages rules). Until then nothing is
  published.
- Package access grants (*Manage Actions access*) for consuming repositories.
- Never add app/platform files here (`platform.app.json`, `platform.md`, Dockerfile, infra, platform workflows):
  this is a library.
