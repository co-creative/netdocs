---
documentTitle: "Factuur {{ invoiceNo }}"
culture: nl-BE
page:
  size: A4
  margins: [1.8, 1.8, 1.8, 1.8]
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
# The data each record has: checked when the template is parsed and before each record is rendered.
data:
  invoiceNo: string
  issueDate: date
  dueDate: date
  # optional: may be missing or null
  reference: string?
  customer:
    name: string
    address1: string
    city: string
  items[]:
    description: string
    quantity: number
    unitPrice: number
    taxRate: number
    amount: number
  totals[]:
    label: string
    amount: number
  notes: string
  paymentTerms: string
# What must be true of every invoice: 'netpdf template check' verifies it on the layout of each record.
# The logo above the title has its own space.
styles:
  h1: { spaceBefore: 0 }
checks:
  - name: fits one page
    pages: { max: 1 }
    when: { count: items, max: 15 }
  - name: totals on the last page
    onPage: { field: "totals[].amount", page: last }
  - name: key fields shown
    shown: [invoiceNo, customer.name, dueDate, "items[].description", "items[].amount"]
  - name: no layout problems
    noEvents: all
  - name: every field used
    allFieldsShown: true
---

:::image path="../assets/logo.png" width=2.8 keepAspectRatio=true
:::

# Factuur {{ invoiceNo }}

{{ customer.name }}, {{ customer.address1 }}, {{ customer.city }}

Factuurdatum: {{ issueDate | date:d MMMM yyyy }} - Vervaldag: {{ dueDate | date:d MMMM yyyy }} - Uw referentie: {{ reference | default:"-" }}

:::table rowsFrom=items zebra=true widths="7.4 2 3 2 3"
| Omschrijving | Aantal | Eenheidsprijs | Btw | Bedrag |
|:-------------|-------:|--------------:|----:|-------:|
| {{ description }} | {{ quantity | number }} | {{ unitPrice | currency:EUR }} | {{ taxRate | percent }} | {{ amount | currency:EUR }} |
:::

:::table rowsFrom=totals header=false borders=none widths="10.4 4 3"
|  |  |  |
|--|--|-:|
|  | {{ label }} | {{ amount | currency:EUR }} |
:::

:::spacer height=0.3
:::

{{ notes }}

{{ paymentTerms }}
