# All pages

The netpdf documentation, published at [jhgbrt.github.io/netpdf](https://jhgbrt.github.io/netpdf/). The Markdown
files in this folder are the source of the site; `site.json` sets the order of the navigation, and
`tools/build-site.sh` builds it.

## Get started

- [Overview](index.md)
- [Install](INSTALL.md): the NuGet package, the platforms it runs on, the CLI.
- [Quick start](QUICKSTART.md): render a quote from a template and a .NET object.
- [Examples](EXAMPLES.md): complete templates and the PDFs they render.

## Guide

- [Template format](templating/template-format.md): front matter, Markdown blocks, directives, fonts, formatting.
- [Library usage](templating/library-usage.md): the in-process API, assets, settings, archiving and errors.
- [CLI reference](CLI.md): `template render` and `validate`, outputs, `split` and `merge`.
- [CLI examples](templating/cli-examples.md): worked commands.

## Reference

- [Release notes](RELEASE_NOTES.md): what changed in each version.
- [Releasing](RELEASING.md): how a version is published to nuget.org.

## History

The [architecture decision](adr/0001-pdf-templating-engine.md) and the [design notes](design/templating-redesign-plan.md)
record earlier decisions. They are historical and not kept in step with the code; current proposals and specs are in
`openspec/` in the repository.
