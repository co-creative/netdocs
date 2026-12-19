---
documentTitle: "Invoice {{ number }}"
# Fonts (Source Sans 3 with DM Serif Display as its bold face), margins, size, accent colour, footer and the en-IE
# culture: Aurora Studio's brand, shared with the proposal.
brand: ../aurora-studio.yml
data:
  number: string
  issued: date
  due: date
  proposal: string
  client:
    name: string
    street: string
    city: string
    vatNumber: string
  lines[]:
    description: string
    period: string
    amount: number
  totals[]:
    label: string
    amount: number
  total: number
  iban: string
  bic: string
checks:
  - name: fits one page
    pages: { max: 1 }
    when: { count: lines, max: 10 }
  - name: total and payment details on the last page
    onPage: { field: iban, page: last }
  - name: billed
    shown: [number, client.name, due, "lines[].description", "lines[].amount", total]
  - name: no layout problems
    noEvents: all
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/aurora-mark.svg" alt="Aurora Studio" left=2.8 top=2.4 width=1.5
:::

:::paragraph left=4.6 top=2.6 width=8 fontSize=16 bold=true
Aurora Studio
:::

:::paragraph left=4.6 top=3.35 width=8 fontSize=9 italic=true
Brand, product and service design
:::

:::paragraph left=11 top=2.45 width=7.2 fontSize=26 bold=true alignment=right
Invoice
:::

:::paragraph left=11 top=3.55 width=7.2 fontSize=9.5 alignment=right
{{ number }}
:::

:::spacer spacingCm=2.4
:::

:::table header=false borders=none widths="* 3.2 3.4"
|  |  |  |
|--|--|--|
| **Billed to** | *Issued* | {{ issued | date:d MMMM yyyy }} |
| {{ client.name }} | *Due* | **{{ due | date:d MMMM yyyy }}** |
| {{ client.street }}, {{ client.city }} | *Proposal* | {{ proposal }} |
| VAT {{ client.vatNumber }} |  |  |
:::

:::spacer spacingCm=0.6
:::

:::table rowsFrom=lines borders=rows widths="* 4.2 3"
| Description | Period | Amount |
|:------------|:-------|-------:|
| {{ description }} | *{{ period }}* | {{ amount | currency:EUR }} |
:::

:::table rowsFrom=totals header=false borders=none widths="* 4.2 3"
|  |  |  |
|--|--|-:|
|  | {{ label }} | {{ amount | currency:EUR }} |
:::

:::table header=false borders=rows widths="* 4.2 3"
|  |  |  |
|--|--|-:|
|  | **Amount due** | **{{ total | currency:EUR }}** |
:::


## Payment

:::paragraph alignment=left
Please transfer **{{ total | currency:EUR }}** by {{ due | date:d MMMM yyyy }} to IBAN {{ iban }} (BIC {{ bic }}), quoting *{{ number }}*.
:::

> *Thank you for working with us. It was a pleasure to design with your team.*
