---
documentTitle: "Waste collection {{ year }}: {{ name }}"
culture: en-GB
# Accessible and archival: a tagged PDF that follows PDF/UA-1 and PDF/A-2b. The headings, paragraphs, lists, tables,
# the quote, the link and the logo (with its alternative text) are in the structure tree; the header, footer, page
# numbers, table borders and the header row repeated on page 2 are artifacts. CI validates it with veraPDF.
conformance: pdfa-2b
accessibility: pdfua-1
# Lato and the accent colour: Northwind's brand (example/brands), so every font is declared and embedded.
brand: ../../brands/northwind.yml
theme:
  headerText: "Northwind Borough Council"
  footerText: "Northwind Borough Council, 1 Market Square, Northwind"
  pageNumberText: "Page {page} of {pages}"
styles:
  table:
    body: { fontSize: 9 }
data:
  year: number
  name: string
  address: string
  reference: string
  due: date
  total: number
  charges[]:
    service: string
    amount: number
  collections[]:
    date: date
    bins: string
---

![Northwind Borough Council](../../letterhead/assets/mark.svg)

# Waste collection {{ year }}

Dear {{ name }},

This notice sets out the waste collection charge for **{{ address }}** in {{ year }}, how to pay it, and the days
your bins are collected.

## What you pay

:::table rowsFrom=charges widths="* 4"
| Service | Amount |
|:--------|-------:|
| {{ service }} | {{ amount | currency:GBP }} |
:::

The total is **{{ total | currency:GBP }}**, due on {{ due | date:d MMMM yyyy }}. Your reference is
**{{ reference }}**.

## How to pay

1. Online at [northwind.example/pay](https://northwind.example/pay), with your reference.
2. By bank transfer to the council's account, with your reference as the description.
3. At the town hall, Monday to Friday from 9:00 to 17:00.

## If you disagree

> You can ask us to review the charge within 30 days of this notice. Write to the address in the footer, or call
> 0800 000 000. Your charge stays due while we review it; we refund any difference.

## Collection days

Put your bins out by 7:00 on the day of the collection.

:::table rowsFrom=collections zebra=true widths="5 *"
| Date | Bins |
|:-----|:-----|
| {{ date | date:dddd d MMMM }} | {{ bins }} |
:::
