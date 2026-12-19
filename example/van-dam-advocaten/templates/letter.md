---
documentTitle: "{{ ourReference }}: {{ subject }}"
# Times, the margins, the black accent, justified paragraphs, the footer and the nl-BE culture: Van Dam Advocaten's
# brand, shared with the fee note. The brand is locked, so this template sets none of them.
brand: ../van-dam-advocaten.yml
data:
  lawyer:
    name: string
    title: string
    email: string
  recipient:
    name: string
    company: string
    street: string
    city: string
  date: date
  yourReference: string?
  ourReference: string
  subject: string
  salutation: string
  opening: string
  body: string
  closing: string
  enclosures[]:
    name: string
checks:
  - name: at most two pages
    pages: { max: 2 }
  - name: signed on the last page
    onPage: { field: lawyer.name, page: last }
  - name: addressed and referenced
    shown: [recipient.name, recipient.street, ourReference, subject, date]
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
{{ recipient.company }}
t.a.v. {{ recipient.name }}
{{ recipient.street }}
{{ recipient.city }}
:::

:::spacer spacingCm=3.0
:::

:::table header=true borders=rows widths="* * 4.2"
| Uw kenmerk | Ons kenmerk | Datum |
|:-----------|:------------|:------|
| {{ yourReference | default:"-" }} | {{ ourReference }} | {{ date | date:d MMMM yyyy }} |
:::


**Betreft: {{ subject }}**


{{ salutation }},

{{ opening }}

{{ body }}

{{ closing }}

Met hoogachting,



**{{ lawyer.name }}**
*{{ lawyer.title }}*

:::if condition="enclosures"
:::table rowsFrom=enclosures header=false borders=none widths="2.4 *"
|  |  |
|--|--|
| *Bijlage* | {{ name }} |
:::
:::
