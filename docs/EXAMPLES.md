# Examples

The repository's [`example/`](https://github.com/co-creative/netdocs/tree/master/example) folder holds complete,
runnable templates. Every PDF below is rendered from them each time this site is built, so it shows what the
current version produces.

## Invoice

A Dutch (Belgian) invoice: `culture: nl-BE` formatting (`€ 49,99`, `10 februari 2026`), a logo, an embedded font,
an item table with zebra rows, a totals table without borders and Dutch page numbers. Two records give two files.

- PDFs: [INV-2026-001.pdf](https://co-creative.github.io/netdocs/examples/invoices/INV-2026-001.pdf), [INV-2026-002.pdf](https://co-creative.github.io/netdocs/examples/invoices/INV-2026-002.pdf)
  (no customer reference, so `default:"-"` prints `-`)
- Source: [template](https://github.com/co-creative/netdocs/blob/master/example/invoices/templates/invoice.md),
  [data](https://github.com/co-creative/netdocs/blob/master/example/invoices/data/invoices.batch.json)
- Try it: [open the invoice in the playground](https://co-creative.github.io/netdocs/playground/?sample=invoice)

## Markdown

A release note that shows the Markdown a template can hold: headings, bold, italic and inline code, links (one from
the data), a nested bullet list, an ordered list with code blocks in its items, a block quote, a pipe table with rows
from the data, a thematic break and an SVG logo. Code is set in a declared monospace font, JetBrains Mono, so CI can
validate the note as PDF/A-2b with veraPDF.

- PDF: [release-note.pdf](https://co-creative.github.io/netdocs/examples/markdown/release-note.pdf)
- Source: [template](https://github.com/co-creative/netdocs/blob/master/example/markdown/templates/release-note.md),
  [brand](https://github.com/co-creative/netdocs/blob/master/example/brands/northwind.yml) (shared with the letter),
  [data](https://github.com/co-creative/netdocs/blob/master/example/markdown/data/release.json)
- Try it: [open the release note in the playground](https://co-creative.github.io/netdocs/playground/?sample=markdown)

## Accessible (PDF/UA)

A council notice rendered as a tagged PDF that follows PDF/UA-1 and PDF/A-2b at once (`accessibility: pdfua-1`,
`conformance: pdfa-2b`): headings, paragraphs, a list with a link, a quote and two tables are in the structure tree
in reading order, the logo is a figure with its alternative text, and the header, footer, page numbers and the
calendar's repeated header row on page 2 are artifacts. Open it with a screen reader, or look at the tags panel of
your PDF viewer. CI validates it with [veraPDF](https://verapdf.org/) against PDF/UA-1 and PDF/A-2b.

- PDF: [notice.pdf](https://co-creative.github.io/netdocs/examples/accessible/notice.pdf)
- Source: [template](https://github.com/co-creative/netdocs/blob/master/example/accessible/templates/notice.md),
  [brand](https://github.com/co-creative/netdocs/blob/master/example/brands/northwind.yml),
  [data](https://github.com/co-creative/netdocs/blob/master/example/accessible/data/notice.json)

## Archiving (PDF/A)

The invoice rendered through the library as an archival PDF/A file. The PDF/A-3b version has the invoice's UBL XML
attached; open the attachments panel of your PDF viewer to see it. Every change to netpdf is tested by validating these
files with [veraPDF](https://verapdf.org/), the reference PDF/A validator.

- PDFs: [invoice.pdfa-3b.pdf](https://co-creative.github.io/netdocs/examples/archiving/invoice.pdfa-3b.pdf) (with the XML),
  [invoice.pdfa-2b.pdf](https://co-creative.github.io/netdocs/examples/archiving/invoice.pdfa-2b.pdf), [invoice.pdf](https://co-creative.github.io/netdocs/examples/archiving/invoice.pdf) (plain)
- Source: [render-pdfa.cs](https://github.com/co-creative/netdocs/blob/master/example/archiving/render-pdfa.cs)
- Try it: [the invoice as PDF/A-3b in the playground](https://co-creative.github.io/netdocs/playground/?sample=invoice&conformance=pdfa-3b)

## Letterhead

A letter with a company logo in SVG: the PDF holds it as vector paths, with a radial and a linear gradient, a faded
group and a shape with one opacity over its fill and outline. CI validates its PDF/A-2b version with veraPDF.

- PDF: [letter.pdf](https://co-creative.github.io/netdocs/examples/letterhead/letter.pdf)
- Source: [template](https://github.com/co-creative/netdocs/blob/master/example/letterhead/templates/letterhead.md),
  [logo](https://github.com/co-creative/netdocs/blob/master/example/letterhead/assets/mark.svg),
  [brand](https://github.com/co-creative/netdocs/blob/master/example/brands/northwind.yml) (shared with the release note),
  [data](https://github.com/co-creative/netdocs/blob/master/example/letterhead/data/letter.json)
- Try it: [open the letter in the playground](https://co-creative.github.io/netdocs/playground/?sample=letterhead)

## Aurora Studio: a proposal and an invoice

A design agency's two documents sharing one [brand file](https://github.com/co-creative/netdocs/blob/master/example/aurora-studio/aurora-studio.yml).
The brand's font family pairs Source Sans 3 for the text with DM Serif Display as its bold face, so headings and
table headers are serif. The proposal opens with a cover: positioned text over ribbons of light drawn as an SVG with
gradients and opacity; then a pull quote, a timeline, the team, the scope and the investment. The invoice shares the
mark, the type and the deep teal accent.

- PDFs: [proposal.pdf](https://co-creative.github.io/netdocs/examples/aurora-studio/proposal.pdf), [invoice.pdf](https://co-creative.github.io/netdocs/examples/aurora-studio/invoice.pdf)
- Source: [templates](https://github.com/co-creative/netdocs/tree/master/example/aurora-studio/templates),
  [data](https://github.com/co-creative/netdocs/tree/master/example/aurora-studio/data)
- Try it: [open the proposal in the playground](https://co-creative.github.io/netdocs/playground/?sample=aurora)

## Helix Labs: release notes and a quote

A software start-up's two documents sharing one [brand file](https://github.com/co-creative/netdocs/blob/master/example/helix-labs/helix-labs.yml):
IBM Plex Sans for text and IBM Plex Mono for code (declared and embedded), a dark indigo accent and heading colour and
an SVG page header with gradients. The release notes repeat the letterhead on every page (`pages=all`) with the
release's name on later pages (`pages=following`), set a section per highlight with `:::each`, have tables from the
data, settings in code spans and code blocks in an ordered list, and are **PDF/A-2b and PDF/UA-1** at once (CI validates them with veraPDF). The quote has a summary row, zebra
item rows, totals and an acceptance table, and checks that it fits one page.

- PDFs: [release-notes.pdf](https://co-creative.github.io/netdocs/examples/helix-labs/release-notes.pdf), [quote.pdf](https://co-creative.github.io/netdocs/examples/helix-labs/quote.pdf)
- Source: [templates](https://github.com/co-creative/netdocs/tree/master/example/helix-labs/templates),
  [data](https://github.com/co-creative/netdocs/tree/master/example/helix-labs/data)
- Try it: [open the release notes in the playground](https://co-creative.github.io/netdocs/playground/?sample=helix)

## Maison Verte: a menu and invitations

A bistro's menu and wine-dinner invitations sharing one [brand file](https://github.com/co-creative/netdocs/blob/master/example/maison-verte/maison-verte.yml):
Fraunces, centred paragraphs, an olive accent and the `fr-BE` culture, so prices print as `24,00 €` and dates as
`samedi 13 février 2027`. An SVG frame with gradient rules and corner sprigs sits behind the text, with an olive
branch and leaf dividers. The menu shows the chef's suggestions only when there are some; the invitations are one per
guest, from two records.

- PDFs: [menu.pdf](https://co-creative.github.io/netdocs/examples/maison-verte/menu.pdf), [invitation-dumont.pdf](https://co-creative.github.io/netdocs/examples/maison-verte/invitation-dumont.pdf),
  [invitation-peeters.pdf](https://co-creative.github.io/netdocs/examples/maison-verte/invitation-peeters.pdf)
- Source: [templates](https://github.com/co-creative/netdocs/tree/master/example/maison-verte/templates),
  [data](https://github.com/co-creative/netdocs/tree/master/example/maison-verte/data)
- Try it: [open the menu in the playground](https://co-creative.github.io/netdocs/playground/?sample=maison)

## Van Dam Advocaten: a letter and a fee note

A law firm's formal letter and fee note sharing one [brand file](https://github.com/co-creative/netdocs/blob/master/example/van-dam-advocaten/van-dam-advocaten.yml)
that is **locked** (`locked: true`): a template that sets one of its keys doesn't parse, so every document keeps the
firm's look. Times only (a PDF standard font, nothing embedded), black as the accent colour and the `nl-BE` culture
(`€ 1.192,99`, `14 december 2026`). The letterhead is a monogram drawn in SVG with positioned text; the letter puts
the address in the envelope window and lists its enclosures only when there are some.

- PDFs: [letter.pdf](https://co-creative.github.io/netdocs/examples/van-dam-advocaten/letter.pdf), [fee-note.pdf](https://co-creative.github.io/netdocs/examples/van-dam-advocaten/fee-note.pdf)
- Source: [templates](https://github.com/co-creative/netdocs/tree/master/example/van-dam-advocaten/templates),
  [data](https://github.com/co-creative/netdocs/tree/master/example/van-dam-advocaten/data)
- Try it: [open the letter in the playground](https://co-creative.github.io/netdocs/playground/?sample=vandam)

## Book

A short book on A5 pages: a title page, a table of contents with page numbers and links, chapters with footnotes,
links to headings and bookmarks for two heading levels. The template has one record of data, for its title page; a
book without data renders without `--data`.

- PDF: [book.pdf](https://co-creative.github.io/netdocs/examples/book/book.pdf)
- Source: [template](https://github.com/co-creative/netdocs/blob/master/example/book/templates/book.md),
  [data](https://github.com/co-creative/netdocs/blob/master/example/book/data/book.json)

## Booklet

*Slow Bread*: eight A5 pages to fold and staple, with a drawn cover, a table of contents and short chapters. It shows what a
printed page asks for: figures that move to the next page but stay in their section, a picture next to its text in
columns, space around every figure, footnotes at the bottom of the page, and dividers with a look of their own.

- PDF: [booklet.pdf](https://co-creative.github.io/netdocs/examples/booklet/booklet.pdf)
- Source: [template](https://github.com/co-creative/netdocs/blob/master/example/booklet/templates/booklet.md),
  [data](https://github.com/co-creative/netdocs/blob/master/example/booklet/data/booklet.json)
- Try it: [open the booklet in the playground](https://co-creative.github.io/netdocs/playground/?sample=booklet)

## Typography

The same lorem ipsum text in four fonts: justified paragraphs, headings at three levels, italic text, a thematic
break and a link.
The page breaks fall in different places for each font; a heading never ends a page on its own. The four templates
share their look through a [brand file](https://github.com/co-creative/netdocs/blob/master/example/typography/brand.yml) and
set only their font and header.

- PDFs: [Lato](https://co-creative.github.io/netdocs/examples/typography/typography-lato.pdf) (embedded TrueType),
  [Helvetica](https://co-creative.github.io/netdocs/examples/typography/typography-helvetica.pdf), [Times](https://co-creative.github.io/netdocs/examples/typography/typography-times.pdf),
  [Courier](https://co-creative.github.io/netdocs/examples/typography/typography-courier.pdf) (PDF standard fonts)
- Source: [templates](https://github.com/co-creative/netdocs/tree/master/example/typography/templates)
- Try it: [the Lato version in the playground](https://co-creative.github.io/netdocs/playground/?sample=typography)
