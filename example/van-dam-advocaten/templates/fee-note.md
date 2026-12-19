---
documentTitle: "Staat van kosten en ereloon {{ number }}"
# Times, the margins, the black accent, justified paragraphs, the footer and the nl-BE culture: Van Dam Advocaten's
# brand, shared with the letter. The brand is locked, so this template sets none of them.
brand: ../van-dam-advocaten.yml
data:
  number: string
  date: date
  due: date
  lawyer:
    name: string
    title: string
    email: string
  client:
    name: string
    street: string
    city: string
    vatNumber: string
  matter: string
  ourReference: string
  periodFrom: date
  periodTo: date
  services[]:
    date: date
    description: string
    hours: number
    amount: number
  rate: number
  costs[]:
    description: string
    amount: number
  totals[]:
    label: string
    amount: number
  advance: number
  balance: number
  iban: string
checks:
  - name: at most two pages
    pages: { max: 2 }
    when: { count: services, max: 25 }
  - name: balance on the last page
    onPage: { field: balance, page: last }
  - name: itemised
    shown: [number, client.name, ourReference, "services[].description", "services[].amount", "costs[].amount", balance]
  - name: no layout problems
    noEvents: all
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/van-dam-monogram.svg" left=2.2 top=1.3 width=1.6
:::

:::paragraph left=4.2 top=1.45 width=8 fontSize=16 bold=true alignment=left
VAN DAM ADVOCATEN
:::

:::paragraph left=4.2 top=2.2 width=8 fontSize=9 italic=true alignment=left
Ondernemingsrecht · Bouwrecht · Geschillen
:::

:::paragraph left=12 top=1.45 width=6.8 fontSize=8.5 alignment=right
{{ lawyer.name }}, {{ lawyer.title }}
{{ lawyer.email }}
:::

:::image path="../assets/van-dam-rule.svg" left=2.2 top=3.25 width=16.6
:::

:::paragraph left=11.2 top=4.6 width=7.6 alignment=left
{{ client.name }}
{{ client.street }}
{{ client.city }}
btw {{ client.vatNumber }}
:::

:::spacer spacingCm=3.0
:::

:::paragraph fontSize=15 bold=true alignment=left
Staat van kosten en ereloon {{ number }}
:::

:::table header=true borders=rows widths="* 3.4 3.4"
| Dossier | Datum | Vervaldag |
|:--------|:------|:----------|
| {{ matter }} ({{ ourReference }}) | {{ date | date:d MMMM yyyy }} | {{ due | date:d MMMM yyyy }} |
:::


**Prestaties** van {{ periodFrom | date:d MMMM yyyy }} tot {{ periodTo | date:d MMMM yyyy }}, tegen {{ rate | currency:EUR }} per uur

:::table rowsFrom=services borders=rows widths="2.6 * 1.8 2.8"
| Datum | Omschrijving | Uren | Bedrag |
|:------|:-------------|-----:|-------:|
| {{ date | date:dd/MM/yyyy }} | {{ description }} | {{ hours | number:2 }} | {{ amount | currency:EUR }} |
:::

**Kosten**

:::table rowsFrom=costs borders=rows widths="* 2.8"
| Omschrijving | Bedrag |
|:-------------|-------:|
| {{ description }} | {{ amount | currency:EUR }} |
:::

:::table rowsFrom=totals header=false borders=none widths="* 5 2.8"
|  |  |  |
|--|--|-:|
|  | {{ label }} | {{ amount | currency:EUR }} |
:::

:::table header=false borders=rows widths="* 5 2.8"
|  |  |  |
|--|--|-:|
|  | Ontvangen provisie | – {{ advance | currency:EUR }} |
|  | **Te betalen** | **{{ balance | currency:EUR }}** |
:::


Gelieve **{{ balance | currency:EUR }}** te betalen uiterlijk op {{ due | date:d MMMM yyyy }} op rekening {{ iban }}, met vermelding van {{ number }}. Deze staat is opgesteld overeenkomstig de deontologische regels van de Orde van Vlaamse Balies; u kunt er binnen dertig dagen opmerkingen over maken.
