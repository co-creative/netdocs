# documentation-site Specification

## Purpose
The documentation site at https://co-creative.github.io/netdocs/: built from `docs/`, link-checked, with the examples rendered as PDFs.

## Requirements

### Requirement: Site built from docs
A documentation site SHALL be built from `docs/` (navigation in `docs/site.json`) by the `Net.Code.Pdf.Site` host on
`CoCreative.DocSite`, run by the library kit's `kit site`, and deployed to GitHub Pages on every push to `master`.
The site project MUST NOT be packable, and no shipped project MAY reference it.

#### Scenario: Push to master
- **WHEN** a commit is pushed to `master`
- **THEN** the Pages workflow builds the site with `kit site` and deploys it to `https://co-creative.github.io/netdocs/`

### Requirement: Complete navigation and valid links
The site build MUST fail when a Markdown page in `docs/` is neither listed in `docs/site.json` nor matched by an
`unlisted` pattern, or when a page links to a missing page, file or anchor.

#### Scenario: Unlisted page
- **WHEN** `docs/templating/new-page.md` exists and `docs/site.json` doesn't list it
- **THEN** the site build fails naming the page

#### Scenario: Broken link
- **WHEN** a page links to `missing.md`
- **THEN** the site build fails naming the page and the link

### Requirement: Rendered examples on the site
The site build SHALL render every example in `example/` with the CLI (`tools/site-extras.sh`, which `kit site` runs)
into the site's `examples/` folder and publish the PDFs on the site, linked from an examples page. A failing render
MUST fail the site build, and a link from a page to a PDF that wasn't rendered MUST fail it too.

#### Scenario: Examples page
- **WHEN** the site is built
- **THEN** the examples page links a PDF for the invoice, archiving and typography examples
- **AND** each linked PDF exists in the built site

### Requirement: Playground on the site
The site build SHALL publish the playground under `/playground/` and link it from the site navigation. A docs build
without the playground or the examples SHALL still pass its link check. Every `playground/?sample=<name>` link in the
docs SHALL name a sample of the playground.

#### Scenario: Site with playground
- **WHEN** `kit site` builds the site
- **THEN** `/playground/` serves the playground and the navigation links to it

#### Scenario: Docs-only build
- **WHEN** the site host builds `docs/` without the playground and examples folders
- **THEN** links to the playground and to the examples' PDFs are not reported as broken

#### Scenario: Unknown sample
- **WHEN** a page links to `playground/?sample=missing`
- **THEN** the tests fail naming the page and the sample
