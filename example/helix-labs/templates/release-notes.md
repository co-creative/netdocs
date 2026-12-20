---
documentTitle: "{{ product }} {{ version }} release notes"
# Plex Sans and Plex Mono, the size, accent colour, footer and culture: Helix Labs' brand, shared with the quote.
brand: ../helix-labs.yml
# Archival and accessible: PDF/A-2b and PDF/UA-1 at once. Every font is declared and embedded (the brand), the
# header graphic has alternative text, and the headings go # then ## then ### without skipping a level.
# The letterhead is on every page (pages=all; the copies are artifacts), and later pages name the release instead of
# its date (pages=following).
conformance: pdfa-2b
accessibility: pdfua-1
data:
  product: string
  version: string
  released: date
  summary: string
  docsUrl: string
  highlights[]:
    title: string
    text: string
  breaking[]:
    setting: string
    before: string
    after: string
  changes[]:
    kind: string
    area: string
    description: string
    pr: integer
  contributors: integer
  commits: integer
checks:
  - name: version on the first page
    onPage: { field: version, page: first }
  - name: every change listed
    shown: ["changes[].description", "changes[].pr", "highlights[].title"]
  - name: no overflow
    noEvents: [OVERFLOW]
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/helix-header.svg" alt="Helix Labs" left=0 top=0 width=21 pages=all
:::

:::paragraph left=3.4 top=1.25 width=6 fontSize=15 bold=true pages=all
Helix Labs
:::

:::paragraph left=3.4 top=1.95 width=6 fontSize=8 pages=all
Release engineering
:::

:::paragraph left=11 top=1.35 width=8 fontSize=8.5 alignment=right
Released {{ released | date:d MMMM yyyy }}
:::

:::paragraph left=11 top=1.35 width=8 fontSize=8.5 alignment=right pages=following
{{ product }} {{ version }} release notes
:::

# {{ product }} {{ version }}

:::paragraph fontSize=11.5
{{ summary }}
:::


## Highlights

:::each from=highlights
### {{ title }}

{{ text }}
:::


## Breaking changes

These settings changed name or meaning. `relay config migrate` rewrites them for you; the old names are read until the next major version.

:::table rowsFrom=breaking borders=rows widths="3.4 * *"
| Setting | Before | Now |
|:--------|:-------|:----|
| `{{ setting }}` | `{{ before }}` | `{{ after }}` |
:::


## Upgrade

1. Check the version you run:

   ```sh
   relay --version
   ```

2. Install {{ product }} {{ version }} and migrate the settings:

   ```sh
   relay self-update --to {{ version }}
   relay config migrate --dry-run
   relay config migrate
   ```

3. Restart the workers. A worker on an older version keeps running jobs, but can't pick up new ones.

> **Rolling back?** Reinstall the previous version with `relay self-update --to <version>`. The migrated settings file keeps a copy of the old one as `relay.toml.bak`.


## All changes

:::table rowsFrom=changes zebra=true borders=rows widths="2.6 2.6 * 1.4"
| Kind | Area | Change | PR |
|:-----|:-----|:-------|---:|
| {{ kind }} | `{{ area }}` | {{ description }} | #{{ pr }} |
:::

---

{{ contributors }} people contributed {{ commits | number }} commits to this release. Thank you. The full documentation for this version is at [{{ docsUrl }}]({{ docsUrl }}).
