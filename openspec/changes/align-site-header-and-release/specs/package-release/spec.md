## ADDED Requirements

### Requirement: Explicit release step
A version SHALL be released only by `tools/release.sh <version>`, run on `master` with a clean working tree equal to
`origin/master`. It MUST set the package version, turn the `## Unreleased` section of `docs/RELEASE_NOTES.md` into
`## <version>` with the release date, point links to `#unreleased` at the new section, build and run the tests, commit,
tag `v<version>` and push `master` and the tag in one atomic push. It MUST refuse, changing nothing, when any of those
conditions is not met.

#### Scenario: Release
- **WHEN** the maintainer runs `tools/release.sh 2.1.0` on a clean, up-to-date `master` whose release notes start with
  `## Unreleased`
- **THEN** the release notes have a `## 2.1.0` section dated today in place of `## Unreleased`
- **AND** commit "Release 2.1.0" and tag `v2.1.0` are on `origin`

#### Scenario: Nothing to release
- **WHEN** the release notes have no `## Unreleased` section
- **THEN** the script stops with a message and changes, commits and pushes nothing

#### Scenario: Local changes
- **WHEN** the working tree has changes or `master` differs from `origin/master`
- **THEN** the script stops with a message and changes, commits and pushes nothing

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
