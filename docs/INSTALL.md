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

The `netpdf` CLI isn't published as a package yet. Run it from a clone of the
[repository](https://github.com/co-creative/netdocs) with the .NET SDK pinned in `global.json`:

```shell
dotnet run --project Net.Code.Pdf -- template render --help
```

See the [CLI reference](CLI.md).
