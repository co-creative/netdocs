# package-release Specification

## Purpose
How `Net.Code.Pdf.Templating` is licensed and published to nuget.org: MIT, a `v*` tag, trusted publishing.
## Requirements
### Requirement: MIT licence
The repository SHALL contain an MIT `LICENSE` file at its root, and the `Net.Code.Pdf.Templating` package SHALL
declare the licence expression `MIT`. Bundled third-party data SHALL keep its own licence file in the package.

#### Scenario: Package licence
- **WHEN** the templating package is packed
- **THEN** its `.nuspec` declares the licence expression `MIT`
- **AND** the package contains `ADOBE-CORE14-NOTICE.txt` and `sRGB2014-LICENSE.txt`

### Requirement: Release on a version tag
The package SHALL be published to nuget.org only by the release workflow, started by pushing a tag `v<version>`.
The workflow MUST fail before publishing anything when the tag doesn't equal `v` followed by the package version,
when a test fails, or when the package lists a dependency.

#### Scenario: Matching tag
- **WHEN** tag `v0.1.0-preview.3` is pushed on a commit whose package version is `0.1.0-preview.3`
- **AND** the tests pass
- **THEN** `Net.Code.Pdf.Templating 0.1.0-preview.3` and its symbols package are pushed to nuget.org

#### Scenario: Mismatched tag
- **WHEN** tag `v0.1.0-preview.4` is pushed on a commit whose package version is `0.1.0-preview.3`
- **THEN** the workflow fails naming both versions
- **AND** nothing is pushed to nuget.org

#### Scenario: Re-run after a partial release
- **WHEN** the release workflow is re-run for a version that is already on nuget.org
- **THEN** the push skips the existing package and the workflow succeeds

### Requirement: No stored publishing secret
The release workflow SHALL authenticate to nuget.org with trusted publishing (a short-lived key from the GitHub OIDC
token, in environment `release`). The repository MUST NOT store a nuget.org API key.

#### Scenario: Authentication
- **WHEN** the release workflow pushes the package
- **THEN** it uses the key returned by the NuGet login step for that run

