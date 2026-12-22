## Why

The `netpdf` CLI isn't published: using it, or connecting an agent to `netpdf mcp`, means cloning the repository and
running `dotnet publish`. A release therefore gives users the library but none of the commands built since preview.5
(checks, snapshots, cases, the MCP server). The documentation describes a tool people can't install.

## What Changes

- **A second package, `Net.Code.Pdf.Cli`:** the CLI as a .NET tool with the command `netpdf`
  (`dotnet tool install --global Net.Code.Pdf.Cli --prerelease`), released by the same tag, with the same version as
  the library. It needs the .NET 11 runtime.
- **Its own package README and third-party notices:** the tool carries its dependencies' assemblies (PdfPig,
  System.CommandLine, the MCP SDK and what they bring), so the package holds their licence notices.
- **The CLI's types become `internal`:** the package offers a command, not an API.
- **Docs:** install, quickstart, CLI reference and agents pages use the installed tool. The MCP configurations use the
  command `netpdf` in place of a path to a published executable.
- **Repository rules:** "only `Net.Code.Pdf.Templating` is packaged" changes in the instructions and `openspec/config.yaml`.

**CLI surface:** commands, options and exit codes unchanged. **Template format:** unchanged. **Non-breaking.**

**Non-goals:** self-contained, native AOT or single-file executables; a container image; winget, Homebrew or other
channels; a supported .NET API in the CLI assembly; a target framework below `net11.0`.

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `package-release`: the release publishes two packages; the CLI's contents and licences.

## Impact

- `Net.Code.Pdf/` (project file, README, notices, visibility), `kit.json` (`packages`) and the files `kit sync` writes
  from it (`release.yml`, `RELEASING.md`), `tools/ci-extra.sh`, tests, docs, release notes.
- **Dependencies:** none added. The existing ones are now redistributed, so their notices are required.
- **nuget.org:** a new public package ID, which can be unlisted but never deleted. The owner confirms that trusted
  publishing covers it before the release.
- **Security:** `netpdf mcp` reaches more machines. Its rules stay: confined to `--root`, read-only by default.
- **Cost:** none; about 3.6 MB per version on nuget.org (measured on a trial pack).
