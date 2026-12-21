## Why

The co-creative .NET libraries (netcsv, netgraph, netdocs, netdata, netdiff) each had their own copy of the build
properties, the site builder, the workflows and the release script, and they drifted. The shared library kit
(`co-creative/library-kit`: the `kit` tool and the `CoCreative.DocSite` package) now holds those parts, and
`kit check` in CI fails when a library drifts from it. This repository moves onto the kit, after netdiff. It also
moved from `jhgbrt/netpdf` to `co-creative/netdocs`.

## What Changes

- **Build.** The version is one `<Version>` in `Directory.Build.props`; `build/Kit.props` and `build/Kit.targets`
  (written by `kit sync`) give the language, nullable, analyzers, code style, package metadata, SourceLink, symbols,
  the package README and package validation. Package versions are central (`Directory.Packages.props`). Code style is
  at the kit's level: a warning-free build with warnings as errors in CI, `dotnet format` clean. The CLI
  (`Net.Code.Pdf`) stays unpackable; only `Net.Code.Pdf.Templating` is packed.
- **Tests.** TUnit on Microsoft.Testing.Platform instead of xUnit v3, with the same tests, except the 8 tests of the
  removed site builder (the kit's DocSite tests cover them) and one new test for the playground sample links.
- **Site.** `Net.Code.Pdf.Site` is a host on `CoCreative.DocSite` (`DocSite.Run`); the repository's own builder and
  theme are gone. The site gains `llms.txt` and the Markdown of each page, a `FOR_AGENTS.md` page, the NuGet link,
  search examples, a favicon and the co-creative header and footer; `kit site` builds it, with the examples' PDFs
  rendered by `tools/site-extras.sh`.
- **Workflows and release.** `kit.json` describes the repository; `kit sync` writes `ci.yml`, `pages.yml`,
  `release.yml`, `dependabot-merge.yml`, `.github/dependabot.yml`, `.co-creative.yml`, `nuget.config`, `global.json`
  and `RELEASING.md`. `tools/ci-extra.sh` keeps the checks of this repository (the playground editor's preview test,
  the examples' checks and edge cases, the approved page snapshots, the packed `.nuspec`); the veraPDF conformance job
  is this repository's own workflow, `conformance.yml`. `kit release` replaces `tools/release.sh`, and `kit site`
  replaces `tools/build-site.sh`.
- **Agents.** `apm.yml` takes the harness package `co-creative-library#v0.7.1`; the rules of this repository move to
  `.apm/instructions/netdocs.instructions.md`, and `AGENTS.md` is compiled.
- **Repository.** Every link points to `github.com/co-creative/netdocs` and `co-creative.github.io/netdocs`; the
  release notes keep their history.

Not changed: the public API, the template format, the CLI, the package ID `Net.Code.Pdf.Templating`, the namespaces,
the `netpdf` command, the package's dependencies (none) and the rendered output.

## Impact

- Users: the new site address, the new repository address (GitHub redirects the old one), `llms.txt` and the agents
  page (`## Unreleased` in `docs/RELEASE_NOTES.md`). No API or behaviour change.
- Maintainers: restoring needs the co-creative feed (`nuget.config`; `RELEASING.md`, "Setup"); releases are
  `kit release <version>`; shared files change in the kit, not here.
- Specs: `package-release` (the release step is `kit release`) and `documentation-site` (the site is built by
  `kit site` with `CoCreative.DocSite`).
