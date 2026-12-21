## 1. Build

- [x] 1.1 `kit.json`, `kit sync`; `<Version>` in `Directory.Build.props`; `build/Kit.props` and `build/Kit.targets`
      imported; the projects keep their licence and real exceptions; only the templating library is packable
- [x] 1.2 Code style at the kit's level: `CI=true dotnet build -c Release` with no warnings, `dotnet format
      --verify-no-changes` clean, no public API change
- [x] 1.3 Central package management (`Directory.Packages.props`)

## 2. Tests

- [x] 2.1 TUnit instead of xUnit v3, on Microsoft.Testing.Platform: the same 2,687 tests per method (D1); 2,682
      after this change (8 site builder tests removed, 3 added)
- [x] 2.2 The site builder's 8 tests removed with it; a test for the docs' playground sample links (D2)

## 3. Site

- [x] 3.1 `Net.Code.Pdf.Site` on `CoCreative.DocSite`: `DocSite.Run`; the old builder and theme removed
- [x] 3.2 `docs/site.json`: repository, site address, NuGet, favicon, search, optional `examples` (D3)
- [x] 3.3 `docs/FOR_AGENTS.md` in Get started; Reference ends with the release notes and all pages
- [x] 3.4 `tools/site-extras.sh` renders the examples into `examples/` (`site.keep`)

## 4. Workflows, release and agents

- [x] 4.1 `tools/ci-extra.sh`: the preview test, the examples' checks and edge cases, the snapshots, the `.nuspec`
- [x] 4.2 `.github/workflows/conformance.yml`: veraPDF on the PDF/A and PDF/UA samples (D4)
- [x] 4.3 `tools/release.sh`, `tools/build-site.sh` and `tools/build-site.ps1` removed; README and docs updated
- [x] 4.4 `apm.yml` on `co-creative-library#v0.7.1`; `.apm/instructions/netdocs.instructions.md`; `AGENTS.md` compiled;
      `openspec/config.yaml` describes the kit

## 5. Repository and release notes

- [x] 5.1 Links to `co-creative/netdocs` and `co-creative.github.io/netdocs` (D5)
- [x] 5.2 `## Unreleased`: the move, the new addresses, `llms.txt` and the agents page

## 6. Verify

- [x] 6.1 `dotnet test`, `bash tools/ci-extra.sh`, `kit check` aligned
- [x] 6.2 The site built as `kit site` builds it, compared with the published site: only the intended differences
      (addresses, the co-creative header and footer, the agents page, `llms.txt`); the examples' PDFs byte-identical
