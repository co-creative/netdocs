---
documentTitle: "Quote {{ number }}"
culture: en-GB
theme:
  fontName: Helvetica
  pageNumberText: "Page {page} of {pages}"
---

# Quote {{ number }}

Date: {{ date | date:d MMMM yyyy }}

:::table rowsFrom=lines
columns:
  - header: "Description"
  - header: "Amount"
    align: right
cells:
  - "{{ description }}"
  - "{{ amount | currency:EUR }}"
:::
