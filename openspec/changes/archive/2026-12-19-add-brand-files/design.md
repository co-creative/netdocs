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

## Implementation notes

- **Format:** bare YAML in the front-matter syntax; a leading `---` and a closing `---` or `...` are allowed. A BOM
  and CRLF line ends are accepted.
- **What counts as an override:** a look property both set (`page.marginsCm` sets the four margins), compared per
  property and reported once per template line. An equal value is still an override: the look stays in one place.
  Font styles merge per family, so a template adding `italic` to the brand's Lato isn't an override.
- **Diagnostics for brand files:** an error inside a brand file is reported on the template's `brand:` line (range
  and line), with the brand file and its line in the message and no fixes, since a fix would edit the template
  rather than the brand file. Errors in brand values found by validation (`theme.accentColor`, font files) name
  the brand file and its line, and the template's `brand:` line.
- **Font paths:** joined to the brand's folder lexically with `/` (`..` folded where it can be), then read through
  the template's asset provider, so confinement is unchanged.
- **Examples:** the proposal named invoices and letterhead, but they don't share a look: different companies
  (Contoso, Northwind Atelier), cultures, font sizes and footers; the invoice reads Lato from its own folder. The four typography samples share `example/typography/brand.yml`, and Northwind
  Atelier's letter and release note share `example/brands/northwind.yml`. Every example PDF and approved snapshot
  is byte-identical before and after.
