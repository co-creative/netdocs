## Why

Every template repeats the same look: fonts, page size and margins, accent colour, header and footer text, page
numbering. A company's invoice, letter and statement copy these values, and they drift. When an agent writes a new
template it copies them from another one, or makes them up. A person who wants to change the accent colour has to
edit every template.

The look should be declared **once**, by a person, and templates should refer to it. Agents then write content and
structure, never style, and a style change is one edit.

## What Changes

- **Brand file:** a YAML file (same syntax as the front matter) with the keys that define the look today:
  `page.*`, `fonts.*`, `theme.*`, `defaults.*`, and `culture`. Font paths in it resolve relative to the brand file.
  It can set `locked: true`.
- **`brand:` front-matter key:** names a brand file (resolved through the template's asset provider, so it works with
  directory, in-memory and embedded assets and in the playground). The brand's values apply first; the template's own
  values override them.
- **Overrides are visible:** a template value that overrides the brand gives a warning `BRAND_OVERRIDE` naming the key
  and both values. With `locked: true` in the brand file an override is an error instead.
- **CLI:** `template validate` and `explain` show the brand in use and the effective values with their source (brand
  or template): `explain --effective`.
- The examples move their shared look into a brand file where two templates share it (invoices, letterhead).

**CLI surface:** one new option (`explain --effective`). **Template format:** one new optional key; templates without
it are unchanged. **Non-breaking.**

**Non-goals:** new style properties (heading colours, per-block styles: separate changes); named colour tokens
referenced from the body; CSS-like cascades or several brand files per template; inheritance between brand files.

## Capabilities

### New Capabilities

- `brand-files`: brand files, the `brand:` key, override rules and the effective-values view.

### Modified Capabilities

(none)

## Impact

- `Net.Code.Pdf.Templating`: front-matter parsing reused for brand files; a merge step before validation that records
  the source of each value; `BRAND_OVERRIDE` warning and the locked error; brand assets through `IAssetProvider`;
  language service completions for `brand:`.
- `Net.Code.Pdf`: `explain --effective`.
- `Net.Code.Pdf.Playground`: samples that use a brand file embed it like other assets.
- Docs: `template-format.md` (Brand files), `CLI.md`, release notes; examples updated.
- No new dependencies.

## Order

Independent. Pairs well with `add-agent-tools` (agents told to never set style keys when a brand is in use).
