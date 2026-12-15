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
| Description | Amount |
|-------------|-------:|
| {{ description }} | {{ amount | currency:EUR }} |
:::
