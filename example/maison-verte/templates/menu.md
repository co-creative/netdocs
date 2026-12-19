---
documentTitle: "Maison Verte: {{ title }}"
# Fraunces, centred paragraphs, the olive accent, the footer and the fr-BE culture: Maison Verte's brand, shared with
# the invitation.
brand: ../maison-verte.yml
data:
  title: string
  validFrom: date
  lunch:
    twoCourses: number
    threeCourses: number
  suggestions[]:
    name: string
    description: string
    price: number
  starters[]:
    name: string
    description: string
    price: number
  mains[]:
    name: string
    description: string
    price: number
  desserts[]:
    name: string
    description: string
    price: number
  chef: string
checks:
  - name: one page
    pages: { exactly: 1 }
    when: { count: mains, max: 6 }
  - name: every dish has its price
    shown: ["starters[].price", "mains[].price", "desserts[].price", "suggestions[].price"]
  - name: no overflow
    noEvents: [OVERFLOW]
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/maison-verte-frame.svg" left=1 top=1 width=19
:::

:::image path="../assets/maison-verte-mark.svg" width=2.6 alignment=center
:::

:::paragraph fontSize=28 bold=true
Maison Verte
:::

:::paragraph italic=true fontSize=11
Bistro de saison · Bruxelles
:::

:::spacer spacingCm=0.2
:::

:::paragraph fontSize=9
{{ title }}, à partir du {{ validFrom | date:d MMMM yyyy }}
:::

:::spacer spacingCm=0.2
:::

:::table header=false borders=grid
|  |
|:-:|
| **Formule du midi**, du mardi au vendredi : entrée et plat {{ lunch.twoCourses | currency:EUR }} · entrée, plat et dessert {{ lunch.threeCourses | currency:EUR }} |
:::

:::if condition="suggestions"
:::paragraph fontSize=13 bold=true
Suggestions du chef
:::

:::table rowsFrom=suggestions header=false borders=none widths="* 2.2"
|  |  |
|--|-:|
| **{{ name }}** · *{{ description }}* | {{ price | currency:EUR }} |
:::
:::

:::spacer spacingCm=0.25
:::

:::image path="../assets/maison-verte-rule.svg" width=4.5 alignment=center
:::

:::paragraph fontSize=13 bold=true
Entrées
:::

:::table rowsFrom=starters header=false borders=none widths="* 2.2"
|  |  |
|--|-:|
| **{{ name }}** · *{{ description }}* | {{ price | currency:EUR }} |
:::

:::spacer spacingCm=0.25
:::

:::image path="../assets/maison-verte-rule.svg" width=4.5 alignment=center
:::

:::paragraph fontSize=13 bold=true
Plats
:::

:::table rowsFrom=mains header=false borders=none widths="* 2.2"
|  |  |
|--|-:|
| **{{ name }}** · *{{ description }}* | {{ price | currency:EUR }} |
:::

:::spacer spacingCm=0.25
:::

:::image path="../assets/maison-verte-rule.svg" width=4.5 alignment=center
:::

:::paragraph fontSize=13 bold=true
Desserts
:::

:::table rowsFrom=desserts header=false borders=none widths="* 2.2"
|  |  |
|--|-:|
| **{{ name }}** · *{{ description }}* | {{ price | currency:EUR }} |
:::

:::spacer spacingCm=0.3
:::

:::paragraph italic=true fontSize=9
Cuisine de {{ chef }} et de son équipe. Prix service et TVA compris. Demandez-nous la liste des allergènes.
:::
