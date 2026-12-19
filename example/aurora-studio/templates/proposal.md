---
documentTitle: "{{ title }}: a proposal for {{ client.name }}"
# Fonts (Source Sans 3 with DM Serif Display as its bold face), margins, size, accent colour, footer, justified
# paragraphs and the en-IE culture: Aurora Studio's brand, shared with the invoice.
brand: ../aurora-studio.yml
data:
  reference: string
  title: string
  date: date
  validUntil: date
  client:
    name: string
    contact: string
  context: string
  promise: string
  goals[]:
    title: string
    text: string
  approach: string
  scope[]:
    deliverable: string
    description: string
    days: number
    amount: number
  phases[]:
    phase: string
    start: date
    end: date
    milestone: string
  team[]:
    name: string
    role: string
  totals[]:
    label: string
    amount: number
  total: number
  author:
    name: string
    role: string
    email: string
checks:
  - name: cover and body
    pages: { max: 4 }
    when: { count: scope, max: 8 }
  - name: the cover names the client
    onPage: { field: client.name, page: first }
  - name: scoped and planned
    shown: ["scope[].deliverable", "scope[].amount", "phases[].phase", total]
  - name: no overflow
    noEvents: [OVERFLOW]
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/aurora-mark.svg" alt="Aurora Studio" left=2.8 top=2.4 width=1.5
:::

:::paragraph left=4.6 top=2.6 width=10 fontSize=16 bold=true
Aurora Studio
:::

:::paragraph left=4.6 top=3.35 width=10 fontSize=9 italic=true
Brand, product and service design
:::

:::paragraph left=2.8 top=6.4 width=15.4 fontSize=11 italic=true
Proposal {{ reference }}
:::

:::paragraph left=2.8 top=7.2 width=15.4 fontSize=32 bold=true alignment=left
{{ title }}
:::

:::paragraph left=2.8 top=10.0 width=15.4 fontSize=15 italic=true alignment=left
for {{ client.name }}, attention of {{ client.contact }}
:::

:::paragraph left=2.8 top=11.0 width=15.4 fontSize=9.5 alignment=left
{{ date | date:d MMMM yyyy }} · valid until {{ validUntil | date:d MMMM yyyy }}
:::

:::image path="../assets/aurora-cover.svg" left=0 top=14.6 width=21
:::

:::pageBreak
:::

# Where you are

{{ context }}

> *{{ promise }}*


## What we'll achieve together

:::table rowsFrom=goals header=false borders=rows widths="4.4 *"
|  |  |
|--|--|
| **{{ title }}** | {{ text }} |
:::


# How we work

{{ approach }}


## Timeline

:::table rowsFrom=phases borders=rows widths="4.4 2.8 2.8 *"
| Phase | From | To | Milestone |
|:------|:-----|:---|:----------|
| **{{ phase }}** | {{ start | date:d MMM }} | {{ end | date:d MMM }} | {{ milestone }} |
:::


## Your team

:::table rowsFrom=team header=false borders=none widths="4.4 *"
|  |  |
|--|--|
| **{{ name }}** | *{{ role }}* |
:::


# Scope and investment

:::table rowsFrom=scope zebra=true borders=rows widths="* 1.6 2.8"
| Deliverable | Days | Amount |
|:------------|-----:|-------:|
| **{{ deliverable }}**: {{ description }} | {{ days | number }} | {{ amount | currency:EUR }} |
:::

:::table rowsFrom=totals header=false borders=none widths="* 4 2.8"
|  |  |  |
|--|--|-:|
|  | {{ label }} | {{ amount | currency:EUR }} |
:::

:::table header=false borders=rows widths="* 4 2.8"
|  |  |  |
|--|--|-:|
|  | **Investment** | **{{ total | currency:EUR }}** |
:::


## Next steps

1. We talk the proposal through with you, and adjust the scope where you need it.
2. You confirm by signing and returning it before {{ validUntil | date:d MMMM yyyy }}.
3. We start with the discovery workshop within two weeks of your confirmation.

With warm regards,

**{{ author.name }}**
*{{ author.role }}, Aurora Studio* · [{{ author.email }}](mailto:{{ author.email }})
