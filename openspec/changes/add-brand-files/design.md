## Context

The look is set by front-matter keys `page.*`, `fonts.*`, `theme.*`, `defaults.*` and `culture`, parsed into
`DocumentPageSpec`, `DocumentThemeSpec` and the font families. Assets resolve through `IAssetProvider`.

## Goals / Non-Goals

**Goals:** one place for the look; overrides visible; agents kept away from style.

**Non-Goals:** new style properties; tokens in the body; cascades.

## Decisions

### Same syntax, a subset of keys

A brand file is front matter without the content keys. No new syntax to learn; the same parser and diagnostics. Content
keys (`data`, `checks`, `documentTitle`, `conformance`, `markdown.*`) stay in the template: they describe the
document, not the look.

### Key-by-key override, warned

The simplest merge people predict. The warning keeps every override visible in `validate` and in review; `locked`
turns it into a rule for organisations that want it.

### Through the asset provider

Brand files are assets: the CLI's directory provider, embedded resources for library users and the playground's
in-memory assets all work with no new API.

## Risks / Trade-offs

- [Relative font paths confuse] → resolved relative to the brand file, stated in the docs and in the error.
- [Brand changes break existing templates silently] → page snapshots (`add-page-snapshots`) show every affected
  page.

## Migration Plan

Additive; examples move shared values into a brand file in the same change.

## Open Questions

- Named colour tokens (`theme.accentColor: $primary`)? Not needed while the theme has one colour; revisit with
  heading or table colours.
