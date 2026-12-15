---
documentTitle: "Quote {{ number }}"
culture: en-GB
theme:
  fontName: Helvetica
  pageNumberText: "Page {page} of {pages}"
---

# Quote {{ number }}

Date: {{ date | date:d MMMM yyyy }}

Thank you for your request. **Prices exclude VAT.**

:::table rowsFrom=lines
| Description | Amount |
|-------------|-------:|
| {{ description }} | {{ amount | currency:EUR }} |
:::

Valid for 30 days. Questions? Write to <sales@example.com>.
