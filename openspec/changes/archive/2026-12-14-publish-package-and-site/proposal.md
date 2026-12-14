## Why

`Net.Code.Pdf.Templating` is packed on every CI run but never published, and its documentation is only readable as
Markdown in the repository. Other people can't install it, and the repository has no licence, so nobody may use it
anyway. The owner's other libraries (netcsv, graph) publish to nuget.org and have a GitHub Pages site; netpdf should
follow them.

## What Changes

- Add an MIT licence: a `LICENSE` file at the repository root and `PackageLicenseExpression` `MIT` on the package.
  The bundled third-party notices (Adobe core 14 metrics, sRGB profile) keep their own licence files.
- Publish `Net.Code.Pdf.Templating` to nuget.org from a new `release.yml` workflow, started by a version tag
  (`v0.1.0-preview.3`), with nuget.org trusted publishing (no API key stored in the repository). The workflow checks
  that the tag matches the version, runs the tests and the no-dependency check, packs and pushes the package and its
  symbols.
- Add a documentation site on GitHub Pages (`https://jhgbrt.github.io/netpdf/`), built from `docs/` by a new
  `Net.Code.Pdf.Site` project modelled on netcsv's `Net.Code.Csv.Site` (Markdig, `docs/site.json` navigation, link
  check that fails the build). The site build also renders the examples and links the PDFs, so the site shows real
  output.
- Update the repository rules: packaging is decided (nuget.org, MIT, package name `Net.Code.Pdf.Templating`);
  the rename to `CoCreative.*` and the move to the co-creative organization stay pending.

Not breaking: no change to the CLI surface, the template format or the library API.

## Capabilities

### New Capabilities

- `package-release`: how the templating package is licensed, versioned and published to nuget.org.
- `documentation-site`: the GitHub Pages site built from `docs/`, its link check and the rendered examples.

### Modified Capabilities

(none)

## Impact

- New files: `LICENSE`, `.github/workflows/release.yml`, `.github/workflows/pages.yml`, `Net.Code.Pdf.Site/`
  (added to `Net.Code.Pdf.slnx`), `docs/site.json` and a few new pages (overview, install, quick start, examples,
  release notes).
- `Net.Code.Pdf.Templating.csproj`: licence expression, symbols package, project URL pointing at the site.
- New dependency: Markdig (BSD-2-Clause, managed) in `Net.Code.Pdf.Site` only. The site project is not packable and
  nothing references it; the package keeps zero dependencies.
- Manual steps for the owner (an agent can't do them): the trusted publishing policy on nuget.org, the GitHub
  environment `release` with secret `NUGET_USER`, Pages source "GitHub Actions", and pushing the first tag.

## Non-goals

- Publishing the CLI (as a `dotnet tool` or otherwise) or a `Net.Code.Pdf` package. `Net.Code.Pdf` stays free for a
  future code-first generation core.
- Compiling the code samples in the documentation (netcsv's `DocumentationSnippetTests`); a later change can add it.
- A shared site generator package for netcsv, graph and netpdf; this change copies netcsv's.
- Leaving preview: the version stays `0.1.0-preview.N`.
