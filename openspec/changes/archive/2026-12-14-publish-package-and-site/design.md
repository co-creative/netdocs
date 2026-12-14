## Context

CI (`ci.yml`) builds, tests and packs `Net.Code.Pdf.Templating` (`0.1.0-preview.2`) and uploads the `.nupkg` as a
workflow artifact; nothing is published. The repository has no licence. The documentation is Markdown in `README.md`,
`Net.Code.Pdf.Templating/README.md` (the package README), `docs/templating/` and `example/*/README.md`.

The owner's other libraries set the pattern:

- **graph** publishes on a `v*` tag from `release.yml`, in environment `release`, with nuget.org trusted publishing
  (`NuGet/login`, secret `NUGET_USER`), after checking that the tag matches the version.
- **netcsv** publishes from a manual `workflow_dispatch`, and builds its site with its own generator
  (`Net.Code.Csv.Site`, ~1,200 lines, Markdig): `docs/site.json` lists tabs, sections and pages; every Markdown page
  must be listed or match an `unlisted` pattern; broken links fail the build; `pages.yml` deploys `_site/` with
  `actions/deploy-pages`.

Until now the repository rules said the package would go to the co-creative GitHub Packages feed. The owner chose
nuget.org instead.

## Goals / Non-Goals

**Goals:**

- Anyone can install `Net.Code.Pdf.Templating` from nuget.org under the MIT licence.
- A release is one tag push; the workflow refuses a tag that doesn't match the version and never publishes untested
  code.
- A documentation site in the same style as netcsv's, with the examples' PDFs viewable on it.

**Non-Goals:** see the proposal (no CLI tool, no `Net.Code.Pdf` package, no snippet compilation, no shared
generator, no 1.0).

## Decisions

### Licence: MIT, file plus expression

`LICENSE` at the root (MIT, copyright Jeroen Haegebaert) and `<PackageLicenseExpression>MIT</PackageLicenseExpression>`.
netcsv uses only the expression; the file also covers the CLI and the repository itself. The bundled notices
(`ADOBE-CORE14-NOTICE.txt`, `sRGB2014-LICENSE.txt`) stay packed next to their data; Lato (OFL) is only in `example/`
and is not packed.

### Release: tag-triggered, as graph

`release.yml` on `push: tags: v*`, job in environment `release`, `id-token: write`. Steps: check that `v` +
`Version` of the templating project equals the tag; build, test (Release); pack; check the `.nuspec` has no
dependencies (the same check as CI); upload the packages as an artifact; `NuGet/login`; `dotnet nuget push` with
`--skip-duplicate`.

- **Alternative: netcsv's `workflow_dispatch`.** Rejected: a tag ties the published version to a commit and the
  version check makes a mismatch impossible. graph already uses this pattern.
- **Version bump:** the release commit sets `VersionSuffix` (first release `preview.3`; `preview.2` was never
  published but has been handed out as a workflow artifact, so don't reuse it).
- **Symbols:** `IncludeSymbols` with `SymbolPackageFormat` `snupkg`, `ContinuousIntegrationBuild` on CI, and
  SourceLink (built into the SDK for GitHub), so debuggers can step into the library. Pushing the `.nupkg` pushes the
  `.snupkg` with it.
- **Determinism of the package:** unchanged; PDF output determinism is unrelated to packaging.

### Site: copy netcsv's generator into `Net.Code.Pdf.Site`

Copy `Net.Code.Csv.Site` (Program, SiteBuilder, SiteConfig, SiteLayout, SiteNavigation, SitePage, LinkChecker,
CodeBlockRenderer, Highlighter, Theme/) and rename. It targets the repository's framework through
`Directory.Build.props` and builds with warnings as errors; fix what that surfaces.

- **Alternative: DocFX or another generator.** Rejected: the owner wants the netcsv look, the generator is small, and
  owning it keeps the link check and navigation rules identical across the libraries.
- **Alternative: a shared generator package.** Deferred (non-goal): worth it once a third site copies it; copying now
  costs some duplication.
- **Dependency:** Markdig (BSD-2-Clause, managed). It is referenced only by the site project, which is
  `IsPackable=false` and referenced by nothing; the package dependency check is unaffected.

### Site content: `docs/` with `docs/site.json`

Tabs as netcsv: Get started (overview `index.md`, install, quick start), Guide (template format, library usage, CLI,
examples), Reference (release notes, all pages), NuGet, GitHub. `docs/adr/*` and `docs/design/*` are `unlisted`
(history and notes, not current behaviour). Existing pages stay where they are, so links in `README.md` and the
package README keep working.

### Examples on the site

`pages.yml` renders the examples with the CLI before building the site (the same commands as the example READMEs)
and copies the PDFs to `_site/examples/`. An `examples.md` page shows each example's template source and links its
PDF. A render failure fails the site build.

- **Alternative: commit the PDFs.** Rejected: `output/*.pdf` is ignored on purpose, the files would go stale (they
  did, until today), and rendering in the workflow proves the examples still work.

### Pages workflow

As netcsv: on push to `master` and `workflow_dispatch`; build job (test, render examples, build site, upload) and
deploy job (`actions/deploy-pages`, environment `github-pages`); `concurrency: pages`. Action versions pinned by SHA,
as in `ci.yml`.

## Risks / Trade-offs

- **[A later move to `CoCreative.*` names]** → Publishing under `Net.Code.Pdf.Templating` on nuget.org makes a
  rename visible to users. Mitigation: the package is preview; a rename would publish the new ID and deprecate the
  old one on nuget.org. The rules keep the rename as an open owner decision.
- **[Copied generator drifts from netcsv's]** → Fixes must be applied twice. Mitigation: keep the copy close to the
  original; extract a shared tool if a third library needs it.
- **[Manual setup missing]** → The first tag fails at `NuGet/login` or the Pages deploy fails. Mitigation: the tasks
  list the owner's steps; the release workflow fails before pushing anything.
- **[Package ID squatting]** → `Net.Code.Pdf.Templating` and `Net.Code.Pdf` are free today (checked 2026-12-14).
  The first release reserves the templating ID.

## Migration Plan

1. Merge the licence, package metadata, workflows and site (CI green; `pages.yml` deploys once Pages is enabled).
2. Owner: set up trusted publishing, the `release` environment and Pages.
3. Bump `VersionSuffix` to `preview.3`, push, then push tag `v0.1.0-preview.3`.

Rollback: unlist the version on nuget.org (packages can't be deleted); disable Pages in the repository settings.

## Open Questions

- None blocking. Whether to publish the CLI as a `dotnet tool` (`netpdf`) can be a later change.
