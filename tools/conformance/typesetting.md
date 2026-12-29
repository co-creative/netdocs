---
documentTitle: Typesetting sample
culture: en-US
conformance: pdfa-2b
accessibility: pdfua-1
page:
  width: 12
  height: 10
  margins: 1.5
  footnotes: marked
fonts:
  Lato:
    regular: ../../example/fonts/Lato-Regular.ttf
    bold: ../../example/fonts/Lato-Bold.ttf
theme:
  fontName: Lato
  evenSpacing: true
  ligatures: true
styles:
  paragraph: { alignment: justify }
---
# What the layout splits and joins

:::paragraph left=1.5 top=0.3 width=2.5 fontSize=7 pages=all
Text on every page with [a link that wraps over two lines](https://example.com/letterhead)
:::

:::paragraph left=4.5 top=0.3 width=2.5 fontSize=7 pages=following
Continued, with [a link that is only on the following pages](https://example.com/continued)
:::

:::image path="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='30pt' height='30pt'%3E%3Crect width='30' height='30' fill='teal'/%3E%3C/svg%3E" left=8 top=0.3 width=0.8 pages=all alt="The logo on every page" link="https://example.com/all"
:::

:::image path="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='30pt' height='30pt'%3E%3Crect width='30' height='30' fill='navy'/%3E%3C/svg%3E" left=9.5 top=0.3 width=0.8 pages=following alt="The logo on the following pages" link="https://example.com/following"
:::

A row that goes on over the pages is one row in the structure[^*page]. Its notes are of two kinds[^end].

:::table splitRows=true zebra=true
| [Subject](https://example.com/subject) | Remark |
|---------|--------|
| Short | One line. |
| Long | One<br>two<br>three<br>four<br>five<br>six<br>seven<br>eight<br>nine<br>ten<br>eleven<br>twelve<br>thirteen<br>fourteen<br>fifteen<br>sixteen<br>seventeen<br>eighteen<br>nineteen<br>twenty |
:::

The office staff find the first official file difficult, so the final figures of the fifth fiscal quarter flow into a different affidavit.

[![The office](data:image/svg+xml,%3Csvg%20xmlns='http://www.w3.org/2000/svg'%20width='90pt'%20height='30pt'%3E%3Crect%20width='90'%20height='30'%20fill='teal'/%3E%3C/svg%3E "An image with a link, and [another link](https://example.com/caption)")](https://example.com/office)

:::image path="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='30pt' height='30pt'%3E%3Ccircle cx='15' cy='15' r='15'/%3E%3C/svg%3E" link="#what-the-layout-splits-and-joins" float=true
:::

[^*page]: At the bottom of the page, with a source[^end].
[^end]: At the end.
