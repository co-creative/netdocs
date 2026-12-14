# Releasing

For maintainers. `Net.Code.Pdf.Templating` is published to
[nuget.org](https://www.nuget.org/packages/Net.Code.Pdf.Templating) by the `release` workflow
(`.github/workflows/release.yml`) when a version tag is pushed. Nothing else publishes it: the `ci` workflow only
packs the package as a workflow artifact.

## Setup (done)

Done on 2026-12-14, before `0.1.0-preview.3`; redo only when an account or the repository changes.

1. nuget.org *Trusted Publishing* policy: owner `jhgbrt`, repository `netpdf`, workflow file `release.yml`,
   environment `release`.
2. GitHub environment `release` with the secret `NUGET_USER`: the nuget.org profile name (`jeroenh`), not the email
   address.
3. *Settings > Pages > Source*: *GitHub Actions*, for the documentation site. Pages needs the repository to be
   public on the free plan.

## Release a version

1. Set the version in `Directory.Build.props`: `VersionPrefix` and `VersionSuffix` (for example `0.1.0` and
   `preview.4`). The version stays `-preview` until a second consumer has used the library API. A version already on
   nuget.org can't be published again.
2. Add the version to the [release notes](docs/RELEASE_NOTES.md), which are on the documentation site.
3. Commit, run `dotnet test Net.Code.Pdf.slnx`, push, and wait for CI to pass.
4. Tag the commit with `v` and the version, and push the tag:

   ```powershell
   git tag v0.1.0-preview.4
   git push origin v0.1.0-preview.4
   ```

The workflow fails without publishing anything when the tag doesn't match the version, when a test fails, or when
the package has a dependency or no MIT licence. Otherwise it pushes the `.nupkg` and the `.snupkg` with symbols.
A re-run skips the files already on nuget.org. A new version takes a few minutes, a new package ID up to an hour,
before nuget.org serves it.

nuget.org packages can't be deleted. To withdraw a version, unlist it on nuget.org and release a fixed version.
