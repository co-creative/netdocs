---
documentTitle: "Quote {{ number }}: {{ project }}"
# Plex Sans and Plex Mono, the size, accent colour, footer and culture: Helix Labs' brand, shared with the release
# notes.
brand: ../helix-labs.yml
data:
  number: string
  issued: date
  validUntil: date
  project: string
  intro: string
  client:
    name: string
    attention: string
    street: string
    city: string
    vatNumber: string
  contact:
    name: string
    role: string
    email: string
  items[]:
    name: string
    detail: string
    quantity: number
    unitPrice: number
    amount: number
  totals[]:
    label: string
    amount: number
  total: number
  paymentTerms: string
checks:
  - name: fits one page
    pages: { max: 1 }
    when: { count: items, max: 8 }
  - name: priced
    shown: [number, client.name, validUntil, "items[].name", "items[].amount", total]
  - name: no layout problems
    noEvents: all
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/helix-header.svg" alt="Helix Labs" left=0 top=0 width=21
:::

:::paragraph left=3.4 top=1.25 width=6 fontSize=15 bold=true
Helix Labs
:::

:::paragraph left=3.4 top=1.95 width=6 fontSize=8
Software for living systems
:::

:::paragraph left=11 top=1.2 width=8 fontSize=17 bold=true alignment=right
Quote
:::

:::paragraph left=11 top=2.0 width=8 fontSize=9 alignment=right
`{{ number }}`
:::

# {{ project }}

:::paragraph fontSize=10.5
{{ intro }}
:::

:::table borders=none widths="5.4 3.6 3.6 *"
| Prepared for | Issued | Valid until | Your contact |
|:-------------|:-------|:------------|:-------------|
| **{{ client.name }}** | {{ issued | date:d MMMM yyyy }} | **{{ validUntil | date:d MMMM yyyy }}** | {{ contact.name }} |
| {{ client.attention }} |  |  | {{ contact.role }} |
| {{ client.street }}, {{ client.city }} · VAT {{ client.vatNumber }} |  |  | {{ contact.email }} |
:::

## What's included

:::table rowsFrom=items zebra=true borders=rows widths="* 1.3 2.6 2.8"
| Item | Qty | Unit price | Amount |
|:-----|----:|-----------:|-------:|
| **{{ name }}**: {{ detail }} | {{ quantity | number }} | {{ unitPrice | currency:EUR }} | {{ amount | currency:EUR }} |
:::

:::table rowsFrom=totals header=false borders=none widths="* 4.4 2.8"
|  |  |  |
|--|--|-:|
|  | {{ label }} | {{ amount | currency:EUR }} |
:::

:::table header=false borders=rows widths="* 4.4 2.8"
|  |  |  |
|--|--|-:|
|  | **Total** | **{{ total | currency:EUR }}** |
:::

## Terms

- Prices are in euro. The total includes VAT; a reverse charge applies to customers with a VAT number in another EU country.
- {{ paymentTerms }}
- Questions? Write to {{ contact.name }} at [{{ contact.email }}](mailto:{{ contact.email }}), quoting `{{ number }}`.

## Acceptance

To accept, sign below and return this quote before {{ validUntil | date:d MMMM yyyy }}.

:::table borders=rows widths="* *"
| For {{ client.name }} | For Helix Labs |
|:----------------------|:---------------|
| Name and date: | {{ contact.name }}, {{ issued | date:d MMMM yyyy }} |
| Signature: |  |
:::
