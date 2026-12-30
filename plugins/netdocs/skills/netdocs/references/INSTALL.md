<!-- Generated from docs/INSTALL.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# Install

## Add the package

```shell
dotnet add package Net.Code.Pdf.Templating
```

The package targets .NET 10
and .NET 11 and has no package dependencies. It is MIT licensed; the bundled Adobe font metrics notice and the sRGB profile licence are in
the package.

It runs wherever .NET runs: Windows, Linux, macOS and containers. Fonts installed on the machine are never used, so
the output doesn't depend on the operating system.

Formatting with a `culture` (for example `nl-BE` currency and dates) needs ICU culture data: don't enable invariant
globalization (`InvariantGlobalization`) in an application or container that renders such templates.

## The netpdf command

`netpdf` is a .NET tool, in the package `Net.Code.Pdf.Cli`. It needs the .NET 11 SDK, also when your
application uses the library on .NET 10, and has the library's version:

```shell
dotnet tool install --global Net.Code.Pdf.Cli
netpdf template render --help
```

Update it with `dotnet tool update --global Net.Code.Pdf.Cli`. To pin a version per repository, install
it as a local tool (`dotnet new tool-manifest`, then `dotnet tool install Net.Code.Pdf.Cli`) and run it as
`dotnet netpdf`.

To run the current source instead, use a
clone of the [repository](https://github.com/co-creative/netdocs) with the .NET SDK pinned in `global.json`:

```shell
dotnet run --project Net.Code.Pdf -- template render --help
```

The tool contains other packages' assemblies; their licences are in its `THIRD-PARTY-NOTICES.txt`.

See [The netpdf command](CLI.md).

## Versions

This site describes version 1.6.0. The package follows semantic versioning: a breaking change to the API comes only
with a new major version. The [release notes](https://co-creative.github.io/netdocs/RELEASE_NOTES.md) say what changed in each version.

## Where to go next

The [quickstart](https://co-creative.github.io/netdocs/QUICKSTART.md) renders a quote from a template and a .NET object.
