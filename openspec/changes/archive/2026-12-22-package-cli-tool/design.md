## Context

`Net.Code.Pdf` builds the assembly `netpdf` and is unpackable by the kit's default. A trial pack of the current code
with `PackAsTool` (in a scratch copy, on Windows) installed and ran `netpdf --version` and `netpdf mcp --help`. It showed:

- The package is 3.6 MB, framework-dependent, managed-only, and its `.nuspec` lists no dependency: the dependencies'
  assemblies are inside.
- Without a README of its own it takes the repository's.
- It contains no licence file for the third-party assemblies.
- `IsPackable` turns on XML documentation, so the CLI's public types give CS1591 warnings, which are errors in CI.
- Packing with `KitPackageValidationBaseline=0.1.0-preview.5` succeeds, although that version of the tool doesn't exist.

## Goals / Non-Goals

**Goals:** one command installs the CLI; library and tool are released together; the package meets its licences.

**Non-Goals:** as in the proposal.

## Decisions

- **Package ID `Net.Code.Pdf.Cli`, command `netpdf`.** It matches the library's prefix. Alternative: `netpdf`, shorter,
  but a generic name separate from the library's. Whether the ID is free on nuget.org is not checked yet (task 1.1).
- **One version, one tag.** `<Version>` in `Directory.Build.props` covers both; a tool release without a library
  change is cheap, and "which CLI has which library" never comes up. `versionProject` stays the library.
- **The kit's existing release.** `kit.json` takes a list of `packages`, and `release.yml` pushes each in a loop. Add
  the ID and run `kit sync`; never edit the managed files. If the kit can't handle a tool, fix that in the kit first.
- **Framework-dependent, `net11.0`.** No runtime-specific packages. Users need .NET 11, as for building the
  repository today.
- **Internal types, no CS1591 suppression.** `InternalsVisibleTo` already covers the tests.
- **Notices in one file,** `THIRD-PARTY-NOTICES.txt`, packed at the root: name, version, licence and copyright per
  redistributed package, taken from the restored versions. A test compares it with `netpdf.deps.json`, so a new or
  upgraded dependency fails the build until the file is updated. The data notices the library packs
  (`ADOBE-CORE14-NOTICE.txt`, `sRGB2014-LICENSE.txt`, `ENTITIES-NOTICE.txt`) are packed too, since the tool
  carries the library's assembly.
- **CI installs the package it packed.** `tools/ci-extra.sh` packs the tool, installs it to a temporary folder from a
  local source, and runs `netpdf --version` and one `template render`. The repository's `nuget.config` uses source
  mapping, which rejects `--add-source`, so the script passes a configuration of its own with `--configfile`.

## Risks / Trade-offs

- [Dependabot bumps a redistributed package and the notices test fails, blocking the automatic merge] → intended: the
  licence of a new version must be checked anyway. Comparing names and licences only would reduce the noise; decide
  if it becomes a nuisance.
- [The release pushes the library, then fails on the tool] → re-running skips what is already published.
- [Trusted publishing refuses the new ID] → the owner checks the policy before the release (task 4.1).
- [`release.yml` waits only for the library on nuget.org, and a new ID can take up to an hour] → the docs may briefly
  describe a tool that isn't served yet; accepted.

## Open Questions

- The package ID: `Net.Code.Pdf.Cli` (proposed) or `netpdf`? It can't be renamed after publishing.
