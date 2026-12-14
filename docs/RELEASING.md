# Releasing

`Net.Code.Pdf.Templating` is published to [nuget.org](https://www.nuget.org/packages/Net.Code.Pdf.Templating) by
the `release` workflow (`.github/workflows/release.yml`) when a version tag is pushed. Nothing else publishes it:
the `ci` workflow only packs the package as a workflow artifact.

## One-time setup

These steps need the repository owner's accounts; do them once before the first release.

1. On nuget.org, under *Trusted Publishing*, add a policy for owner `jhgbrt`, repository `netpdf`, workflow file
   `release.yml` and environment `release`.
2. In the GitHub repository settings, create the environment `release` and add the secret `NUGET_USER` with the
   nuget.org profile name (not the email address).
3. In *Settings > Pages*, set *Source* to *GitHub Actions* for the documentation site.

## Release a version

1. Set the version in `Directory.Build.props`: `VersionPrefix` and `VersionSuffix` (for example `0.1.0` and
   `preview.3`). The version stays `-preview` until a second consumer has used the library API.
2. Add the version to the [release notes](RELEASE_NOTES.md).
3. Commit, run `dotnet test Net.Code.Pdf.slnx`, push, and wait for CI to pass.
4. Tag the commit with `v` and the version, and push the tag:

   ```powershell
   git tag v0.1.0-preview.3
   git push origin v0.1.0-preview.3
   ```

The workflow fails without publishing anything when the tag doesn't match the version, when a test fails, or when
the package has a dependency or no MIT licence. Otherwise it pushes the `.nupkg` and the `.snupkg` with symbols.
A re-run skips the files already on nuget.org.

nuget.org packages can't be deleted. To withdraw a version, unlist it on nuget.org and release a fixed version.
