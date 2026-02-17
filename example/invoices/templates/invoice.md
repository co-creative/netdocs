---
documentTitle: "Invoice {{ invoiceNo }}"
page:
  size: A4
  marginsCm: [1.8, 1.8, 1.8, 1.8]
theme:
  fontName: "Arial"
  fontSize: 10
  accentColor: "#11558F"
  footerText: "Contoso Ltd - BE0123.456.789"
---

:::image path="../assets/logo.bmp" width=2.8 keepAspectRatio=true
:::

# Invoice {{ invoiceNo }}

:::table rowsFrom=items zebra=true
columns:
  - header: "Description"
    align: left
    widthCm: 8.5
  - header: "Qty"
    align: right
    widthCm: 2.0
  - header: "Unit"
    align: right
    widthCm: 3.0
  - header: "Tax %"
    align: right
    widthCm: 2.0
cells:
  - "{{ description }}"
  - "{{ quantity }}"
  - "{{ unitPrice }}"
  - "{{ taxRate }}"
:::

:::spacer spacingCm=0.3
:::

{{ notes }}

{{ paymentTerms }}
