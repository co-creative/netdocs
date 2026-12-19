---
documentTitle: "Invitation : {{ event }}"
# Fraunces, centred paragraphs, the olive accent, the footer and the fr-BE culture: Maison Verte's brand, shared with
# the menu.
brand: ../maison-verte.yml
data:
  guest: string
  event: string
  starts: datetime
  winemaker:
    name: string
    domain: string
    region: string
  courses[]:
    course: string
    dish: string
    wine: string
  price: number
  seats: integer
  rsvpBy: date
  rsvpEmail: string
checks:
  - name: one page
    pages: { exactly: 1 }
    when: { count: courses, max: 6 }
  - name: addressed and dated
    onPage: { field: guest, page: first }
  - name: everything a guest needs
    shown: [event, starts, price, rsvpBy, rsvpEmail, "courses[].dish", "courses[].wine"]
  - name: no layout problems
    noEvents: all
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/maison-verte-frame.svg" left=1 top=1 width=19
:::

:::spacer spacingCm=2.6
:::

:::image path="../assets/maison-verte-mark.svg" width=3.4 alignment=center
:::

:::paragraph italic=true fontSize=12
Maison Verte a le plaisir d'inviter
:::

:::paragraph fontSize=20 bold=true
{{ guest }}
:::

:::paragraph italic=true fontSize=12
à son
:::

:::paragraph fontSize=30 bold=true
{{ event }}
:::

:::image path="../assets/maison-verte-rule.svg" width=6 alignment=center
:::

:::paragraph fontSize=13
le {{ starts | date:dddd d MMMM yyyy }} à {{ starts | date:H'h'mm }}
:::

:::paragraph fontSize=11
en présence de **{{ winemaker.name }}**, {{ winemaker.domain }} ({{ winemaker.region }})
:::

:::spacer spacingCm=0.6
:::

:::table rowsFrom=courses header=false borders=none widths="3.2 * *"
|  |  |  |
|:-:|:-:|:-:|
| *{{ course }}* | **{{ dish }}** | {{ wine }} |
:::

:::spacer spacingCm=0.6
:::

:::image path="../assets/maison-verte-rule.svg" width=6 alignment=center
:::

:::paragraph fontSize=11
{{ price | currency:EUR }} par personne, vins compris · {{ seats }} couverts seulement
:::

:::paragraph fontSize=11
Merci de répondre avant le **{{ rsvpBy | date:d MMMM }}** à [{{ rsvpEmail }}](mailto:{{ rsvpEmail }})
:::
