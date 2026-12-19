---
documentTitle: "Letter to {{ recipient.name }}"
page:
  size: A4
  marginsCm: [4.2, 2.2, 2.5, 2.2]
fonts:
  Lato:
    regular: ../../fonts/Lato-Regular.ttf
    bold: ../../fonts/Lato-Bold.ttf
theme:
  fontName: "Lato"
  fontSize: 10.5
  accentColor: "#11558F"
  footerText: "Northwind Atelier · Harbour Street 12 · 1000 Brussels"
# What must be true of every letter: 'netpdf template check' verifies it on the layout of each record.
checks:
  - name: one page
    pages: { exactly: 1 }
  - name: signed on the last page
    onPage: { field: sender.name, page: last }
  - name: addressed
    shown: [recipient.name, recipient.address, subject, body]
  - name: no layout problems
    noEvents: all
---

:::image path="../assets/mark.svg" left=2.2 top=1.2 width=6
:::

:::paragraph left=13.5 top=1.6 width=5.3 fontSize=9 alignment=right
{{ sender.name }}, {{ sender.role }}
:::

:::paragraph left=13.5 top=2.2 width=5.3 fontSize=9 alignment=right
{{ date | date:d MMMM yyyy }}
:::

:::paragraph bold=true
{{ recipient.name }}
:::

{{ recipient.company }}, {{ recipient.address }}

## {{ subject }}

Dear {{ recipient.name }},

{{ body }}

Kind regards,

:::paragraph bold=true
{{ sender.name }}
:::
