---
documentTitle: "{{ product }} {{ version }}: release note"
culture: en-GB
# Lato regular and bold, the font size and the accent colour: Northwind Atelier's brand, shared with its letter
# (example/letterhead). The italics and the code font are this template's own.
brand: ../../brands/northwind.yml
fonts:
  Lato:
    italic: ../../fonts/Lato-Italic.ttf
    boldItalic: ../../fonts/Lato-BoldItalic.ttf
  JetBrains Mono:
    regular: ../../fonts/JetBrainsMono/JetBrainsMono-Regular.ttf
    bold: ../../fonts/JetBrainsMono/JetBrainsMono-Bold.ttf
theme:
  codeFontName: JetBrains Mono
  headerText: "Release note"
  footerText: "Northwind Atelier"
  pageNumberText: "Page {page} of {pages}"
---

![Northwind Atelier](../../letterhead/assets/mark.svg)

# {{ product }} {{ version }}

Released on {{ released | date:d MMMM yyyy }}. This note lists what changed, how to upgrade and what to check afterwards. The full history is on [the release page]({{ releaseUrl }}).

## What's new

- **Faster sync:** changes upload in batches of {{ batchSize }}.
- *Offline mode* keeps working for up to {{ offlineDays }} days.
- Two new settings:
  - `sync.retry`, the number of attempts (default `3`)
  - `sync.timeout`, the time per attempt (default `30s`)

> **Note:** version {{ version }} reads the settings files of earlier versions, but writes them in the new format. Keep a copy if you may need to go back.

## Upgrade

1. Stop the service.
2. Install the new version:

   ```
   dotnet tool update --global northwind-sync --version {{ version }}
   ```

3. Start the service, then check its status:

   ```
   northwind-sync status --verbose
   ```

## Changes

:::table rowsFrom=changes zebra=true widths="2.4 * 2"
| Area | Change | Issue |
|:-----|:-------|------:|
| {{ area }} | {{ summary }} | [#{{ issue }}](https://example.com/issues/{{ issue }}) |
:::

---

Questions? Write to <support@example.com>, or read the [documentation](https://example.com/docs/sync).
