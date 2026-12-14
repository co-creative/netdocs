# Examples

The repository's [`example/`](https://github.com/jhgbrt/netpdf/tree/master/example) folder holds complete,
runnable templates. Every PDF below is rendered from them each time this site is built, so it shows what the
current version produces.

## Invoice

A Dutch (Belgian) invoice: `culture: nl-BE` formatting (`€ 49,99`, `10 februari 2026`), a logo, an embedded font,
an item table with zebra rows, a totals table without borders and Dutch page numbers. Two records give two files.

- PDFs: [INV-2026-001.pdf](https://jhgbrt.github.io/netpdf/examples/invoices/INV-2026-001.pdf), [INV-2026-002.pdf](https://jhgbrt.github.io/netpdf/examples/invoices/INV-2026-002.pdf)
  (no customer reference, so `default:"-"` prints `-`)
- Source: [template](https://github.com/jhgbrt/netpdf/blob/master/example/invoices/templates/invoice.md),
  [data](https://github.com/jhgbrt/netpdf/blob/master/example/invoices/data/invoices.batch.json)

## Fiscal certificate

A two-page letter: positioned blocks (a bordered box, the logo and a signature image), conditional paragraphs,
Lato in four styles and a transaction table on the second page.

- PDFs: [AT-2026-000145.pdf](https://jhgbrt.github.io/netpdf/examples/fiscal-certifications/AT-2026-000145.pdf),
  [AT-2026-000146.pdf](https://jhgbrt.github.io/netpdf/examples/fiscal-certifications/AT-2026-000146.pdf)
- Source: [template](https://github.com/jhgbrt/netpdf/blob/master/example/fiscal-certifications/templates/fiscal-certificate.md),
  [data](https://github.com/jhgbrt/netpdf/blob/master/example/fiscal-certifications/data/certificates.batch.json)

## Archiving (PDF/A)

The invoice rendered through the library as an archival PDF/A file. The PDF/A-3b version has the invoice's UBL XML
attached; open the attachments panel of your PDF viewer to see it. Every change to netpdf is tested by validating these
files with [veraPDF](https://verapdf.org/), the reference PDF/A validator.

- PDFs: [invoice.pdfa-3b.pdf](https://jhgbrt.github.io/netpdf/examples/archiving/invoice.pdfa-3b.pdf) (with the XML),
  [invoice.pdfa-2b.pdf](https://jhgbrt.github.io/netpdf/examples/archiving/invoice.pdfa-2b.pdf), [invoice.pdf](https://jhgbrt.github.io/netpdf/examples/archiving/invoice.pdf) (plain)
- Source: [render-pdfa.cs](https://github.com/jhgbrt/netpdf/blob/master/example/archiving/render-pdfa.cs)

## Typography

The same lorem ipsum text in four fonts: justified paragraphs, headings at three levels, italic text and a divider.
The page breaks fall in different places for each font; a heading never ends a page on its own.

- PDFs: [Lato](https://jhgbrt.github.io/netpdf/examples/typography/typography-lato.pdf) (embedded TrueType),
  [Helvetica](https://jhgbrt.github.io/netpdf/examples/typography/typography-helvetica.pdf), [Times](https://jhgbrt.github.io/netpdf/examples/typography/typography-times.pdf),
  [Courier](https://jhgbrt.github.io/netpdf/examples/typography/typography-courier.pdf) (PDF standard fonts)
- Source: [templates](https://github.com/jhgbrt/netpdf/tree/master/example/typography/templates)
