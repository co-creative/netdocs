## MODIFIED Requirements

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

## ADDED Requirements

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
