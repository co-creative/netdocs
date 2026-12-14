## 1. Licence and package metadata

- [x] 1.1 Add an MIT `LICENSE` at the repository root
- [x] 1.2 `Net.Code.Pdf.Templating.csproj`: `PackageLicenseExpression` MIT, symbols (`snupkg`), project URL to the site; `ContinuousIntegrationBuild` on CI
- [x] 1.3 Test: the packed `.nuspec` declares MIT and the package holds the bundled notices

## 2. Release workflow

- [ ] 2.1 `.github/workflows/release.yml` on `v*` tags (environment `release`, trusted publishing, tag/version check, test, pack, dependency check, push with `--skip-duplicate`), actions pinned by SHA
- [ ] 2.2 Document the release steps (README or `docs/`), including the owner's one-time setup

## 3. Site generator

- [ ] 3.1 Copy netcsv's `Net.Code.Csv.Site` to `Net.Code.Pdf.Site`, rename, add to `Net.Code.Pdf.slnx` (`IsPackable=false`, warnings as errors)
- [ ] 3.2 `docs/site.json` and the new pages: overview (`index.md`), install, quick start, examples, release notes; `adr/*` and `design/*` unlisted
- [ ] 3.3 Build the site locally; fix broken links and unlisted pages

## 4. Examples and Pages workflow

- [ ] 4.1 Render the examples during the site build and publish the PDFs under `examples/`, linked from the examples page
- [ ] 4.2 `.github/workflows/pages.yml` (test, render examples, build site, deploy), actions pinned by SHA

## 5. Rules and docs

- [ ] 5.1 Update `.apm/instructions/netpdf.instructions.md` (packaging decided: nuget.org, MIT; site; rename still pending), then `apm compile` (APM 0.34.0)
- [ ] 5.2 README: install from nuget.org, link to the site

## 6. Owner steps (not for an agent)

- [ ] 6.1 nuget.org trusted publishing policy: owner jhgbrt, repository netpdf, workflow `release.yml`, environment `release`
- [ ] 6.2 GitHub environment `release` with secret `NUGET_USER` (nuget.org profile name)
- [ ] 6.3 Settings > Pages > Source: GitHub Actions
- [ ] 6.4 Set `VersionSuffix` to `preview.3`, push, then push tag `v0.1.0-preview.3`
