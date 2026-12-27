# package-release Specification

## Purpose
How `Net.Code.Pdf.Templating` and `Net.Code.Pdf.Cli` are licensed and published to nuget.org: MIT, a `v*` tag, trusted publishing.

## Requirements

### Requirement: MIT licence
The repository SHALL contain an MIT `LICENSE` file at its root, and the packages `Net.Code.Pdf.Templating` and
`Net.Code.Pdf.Cli` SHALL declare the licence expression `MIT`. Bundled third-party data SHALL keep its own licence file
in each package that contains it.

#### Scenario: Package licence
- **WHEN** the templating package is packed
- **THEN** its `.nuspec` declares the licence expression `MIT`
- **AND** the package contains `ADOBE-CORE14-NOTICE.txt` and `sRGB2014-LICENSE.txt`

#### Scenario: Tool licence
- **WHEN** the CLI package is packed
- **THEN** its `.nuspec` declares the licence expression `MIT`
- **AND** the package contains `ADOBE-CORE14-NOTICE.txt`, `sRGB2014-LICENSE.txt` and `THIRD-PARTY-NOTICES.txt`

### Requirement: Release on a version tag
The packages `Net.Code.Pdf.Templating` and `Net.Code.Pdf.Cli` SHALL be published to nuget.org, with the same version,
only by the release workflow, started by pushing a tag `v<version>`. The workflow MUST fail before publishing anything
when the tag doesn't equal `v` followed by the package version, when a test fails, or when the templating package
lists a dependency.

#### Scenario: Matching tag
- **WHEN** tag `v0.1.0-preview.6` is pushed on a commit whose package version is `0.1.0-preview.6`
- **AND** the tests pass
- **THEN** `Net.Code.Pdf.Templating 0.1.0-preview.6`, `Net.Code.Pdf.Cli 0.1.0-preview.6` and their symbols packages are
  pushed to nuget.org

#### Scenario: Mismatched tag
- **WHEN** tag `v0.1.0-preview.4` is pushed on a commit whose package version is `0.1.0-preview.3`
- **THEN** the workflow fails naming both versions
- **AND** nothing is pushed to nuget.org

#### Scenario: Re-run after a partial release
- **WHEN** the release workflow is re-run for a version of which one package is already on nuget.org
- **THEN** the push skips the existing package, publishes the other, and the workflow succeeds

### Requirement: No stored publishing secret
The release workflow SHALL authenticate to nuget.org with trusted publishing (a short-lived key from the GitHub OIDC
token, in environment `release`). The repository MUST NOT store a nuget.org API key.

#### Scenario: Authentication
- **WHEN** the release workflow pushes the package
- **THEN** it uses the key returned by the NuGet login step for that run

### Requirement: Explicit release step
A version SHALL be released only by `kit release <version>` (the library kit's `kit` tool, `RELEASING.md`), run on
`master` with a clean working tree equal to `origin/master`. It MUST set `<Version>` in `Directory.Build.props`, turn
the `## Unreleased` section of `docs/RELEASE_NOTES.md` into `## <version>` with the release date, point links to
`#unreleased` at the new section, build and run the tests, commit, tag `v<version>` and push `master` and the tag
together. It MUST refuse, changing nothing, when any of those conditions is not met.

#### Scenario: Release
- **WHEN** the maintainer runs `kit release 2.1.0` on a clean, up-to-date `master` whose release notes start with
  `## Unreleased`
- **THEN** the release notes have a `## 2.1.0` section dated today in place of `## Unreleased`
- **AND** commit "Release 2.1.0" and tag `v2.1.0` are on `origin`

#### Scenario: Nothing to release
- **WHEN** the release notes have no `## Unreleased` section
- **THEN** `kit release` stops with a message and changes, commits and pushes nothing

#### Scenario: Local changes
- **WHEN** the working tree has changes or `master` differs from `origin/master`
- **THEN** `kit release` stops with a message and changes, commits and pushes nothing

### Requirement: Published version on the site
The documentation site SHALL show the latest version of `Net.Code.Pdf.Templating` on nuget.org next to its title, linked to the release
notes, on every page and in the playground, and SHALL put that version in place of `{{version}}` in the pages. A page
that uses `{{version}}` MUST fail a build that was given no version. After publishing a version, the release workflow
SHALL wait until nuget.org serves it and then deploy the site again.

#### Scenario: Install snippet
- **WHEN** the latest version on nuget.org is `2.1.0` and the site is built
- **THEN** the install page's package reference reads `Version="2.1.0"` and the header shows `2.1.0`

#### Scenario: Placeholder without a version
- **WHEN** the site is built without a version and a page contains `{{version}}`
- **THEN** the build fails naming that page

#### Scenario: After a release
- **WHEN** the release workflow has pushed a new version to nuget.org
- **THEN** it deploys the site again once nuget.org serves that version, and the site shows it

### Requirement: CLI as a .NET tool
The package `Net.Code.Pdf.Cli` SHALL be a .NET tool that installs the command `netpdf` with every command of the CLI.
It SHALL contain managed assemblies only and SHALL list no package dependency.

#### Scenario: Install and run
- **WHEN** the packed tool is installed from a folder on a machine with the .NET 11 runtime
- **THEN** `netpdf --version` prints the package version
- **AND** `netpdf template render` renders an example

### Requirement: Third-party notices
The CLI package SHALL name every third-party package whose assemblies it contains in `THIRD-PARTY-NOTICES.txt`, with its
version, licence and copyright. The build's tests MUST fail when that file and the packaged assemblies differ.

#### Scenario: New dependency
- **WHEN** a package is added to the CLI and `THIRD-PARTY-NOTICES.txt` doesn't name it
- **THEN** a test fails naming the package

### Requirement: Target frameworks of the library
The package `Net.Code.Pdf.Templating` SHALL hold builds for .NET 10 and .NET 11 that render the same bytes for the same template,
record, assets and settings.

#### Scenario: An application on .NET 10
- **WHEN** the book example renders with the .NET 10 build on the .NET 10 runtime
- **THEN** the PDF equals the one of the .NET 11 build byte for byte
