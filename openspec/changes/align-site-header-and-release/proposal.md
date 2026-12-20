## Why

The playground's menu is written by hand in its page and has drifted from the documentation site's menu: it has an
older header (no jhgbrt home link), GitHub and NuGet as text tabs, no search, and a dark default theme where the site
defaults to light. The five jhgbrt libraries (graph, netcsv, netpdf, yadal, diff-match-patch) also build, publish
their sites and release in different ways; this repository used workflows named in lower case and a CI artifact named
`nupkg`.

## What Changes

- The site build (Net.Code.Pdf.Site) gives the playground the site's header: the header and the search dialog move
  from `Theme/layout.html` into `Theme/header.html`, and after the pages are written the build replaces the block
  between `<!-- site:header -->` and `<!-- /site:header -->` in the playground's `index.html` with that header, the
  Playground tab marked current. A playground without the block fails the build.
- The playground (Net.Code.Pdf.Playground) drops its hand-written header and its own theme toggle, loads the site's
  stylesheet and script (`../assets/site.css`, `site.js`), which bring the theme toggle and the search, and keeps a
  minimal fallback header for running it on its own.
- The workflows are the same in the five repositories: `ci.yml` (build, test, pack, packages kept as an artifact),
  `pages.yml` (`tools/build-site.sh`), `release.yml` (on a `v*` tag, environment `release`, trusted publishing), the
  .NET SDK from `global.json`, and the actions pinned to the same commits. Each repository keeps its own extra checks
  as steps.
- `RELEASING.md` describes the same setup and steps in every repository.

## Capabilities

### New Capabilities
(none)

### Modified Capabilities
- `playground`: adds the requirement that the playground shows the site's header.

## Impact

- Code: `Net.Code.Pdf.Site` (`SiteLayout`, `SiteBuilder`, `Theme/`), `Net.Code.Pdf.Playground` (`App.razor`,
  `wwwroot/`). No change to the library or its public API.
- Docs site: the playground's menu is the site's; nothing changes on the documentation pages.
- Build and release: `.github/workflows/`, `tools/build-site.sh`, `global.json`, `RELEASING.md`.
- Non-goals: no change to the documentation's content or navigation, no shared package for the site builder (each
  repository keeps its copy, kept identical).
