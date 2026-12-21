# Install

## The library

```shell
dotnet add package Net.Code.Pdf.Templating --prerelease
```

The package is a preview (`0.1.0-preview.N`): the API may still change before 1.0. It targets .NET 11 and has no
package dependencies. It is MIT licensed; the bundled Adobe font metrics notice and the sRGB profile licence are in
the package.

It runs wherever .NET runs: Windows, Linux, macOS and containers. Fonts installed on the machine are never used, so
the output doesn't depend on the operating system.

Formatting with a `culture` (for example `nl-BE` currency and dates) needs ICU culture data: don't enable invariant
globalization (`InvariantGlobalization`) in an application or container that renders such templates.

## The command-line tool

`netpdf` is a .NET tool, in the package `Net.Code.Pdf.Cli`. It needs the .NET 11 SDK to install and has the library's
version:

```shell
dotnet tool install --global Net.Code.Pdf.Cli --prerelease
netpdf template render --help
```

Update it with `dotnet tool update --global Net.Code.Pdf.Cli --prerelease`. To pin a version per repository, install
it as a local tool (`dotnet new tool-manifest`, then `dotnet tool install Net.Code.Pdf.Cli --prerelease`) and run it as
`dotnet netpdf`.

The package is new: it comes with the first release after `0.1.0-preview.5`. To run the current source instead, use a
clone of the [repository](https://github.com/co-creative/netdocs) with the .NET SDK pinned in `global.json`:

```shell
dotnet run --project Net.Code.Pdf -- template render --help
```

The tool contains other packages' assemblies; their licences are in its `THIRD-PARTY-NOTICES.txt`.

See the [CLI reference](CLI.md).
