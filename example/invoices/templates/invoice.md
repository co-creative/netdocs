---
documentTitle: "Factuur {{ invoiceNo }}"
culture: nl-BE
page:
  size: A4
  marginsCm: [1.8, 1.8, 1.8, 1.8]
fonts:
  Lato:
    regular: ../fonts/Lato-Regular.ttf
    bold: ../fonts/Lato-Bold.ttf
theme:
  fontName: "Lato"
  fontSize: 10
  accentColor: "#11558F"
  footerText: "Contoso Ltd - BE0123.456.789"
  pageNumberText: "Pagina {page} van {pages}"
---

:::image path="../assets/logo.png" width=2.8 keepAspectRatio=true
:::

# Factuur {{ invoiceNo }}

{{ customer.name }}, {{ customer.address1 }}, {{ customer.city }}

Factuurdatum: {{ issueDate | date:d MMMM yyyy }} - Vervaldag: {{ dueDate | date:d MMMM yyyy }} - Uw referentie: {{ reference | default:"-" }}

:::table rowsFrom=items zebra=true
columns:
  - header: "Omschrijving"
    align: left
    widthCm: 7.4
  - header: "Aantal"
    align: right
    widthCm: 2.0
  - header: "Eenheidsprijs"
    align: right
    widthCm: 3.0
  - header: "Btw"
    align: right
    widthCm: 2.0
  - header: "Bedrag"
    align: right
    widthCm: 3.0
cells:
  - "{{ description }}"
  - "{{ quantity | number }}"
  - "{{ unitPrice | currency:EUR }}"
  - "{{ taxRate | percent }}"
  - "{{ amount | currency:EUR }}"
:::

:::table rowsFrom=totals header=false borders=none
columns:
  - widthCm: 10.4
  - widthCm: 4.0
  - align: right
    widthCm: 3.0
cells:
  - ""
  - "{{ label }}"
  - "{{ amount | currency:EUR }}"
:::

:::spacer spacingCm=0.3
:::

{{ notes }}

{{ paymentTerms }}
