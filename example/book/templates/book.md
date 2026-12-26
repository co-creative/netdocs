---
documentTitle: "{{ title }}"
culture: en-GB
# A book: A5 pages, a table of contents, footnotes, links to headings and bookmarks (the PDF outline).
# Facing pages: the inner margin is at the binding, and the even pages mirror it.
page:
  size: A5
  marginTop: 2.0
  marginOuter: 1.5
  marginBottom: 2.2
  marginInner: 2.1
  facingPages: true
  # Notes at the bottom of the page that refers to them.
  footnotes: page
fonts:
  Fraunces:
    regular: ../../fonts/Fraunces/Fraunces9pt-Regular.ttf
    italic: ../../fonts/Fraunces/Fraunces9pt-Italic.ttf
    bold: ../../fonts/Fraunces/Fraunces9pt-SemiBold.ttf
  # Fraunces has no subscript digits and no arrows: they come from IBM Plex Sans (theme.fallbackFonts).
  IBM Plex Sans:
    regular: ../../fonts/IBMPlexSans/IBMPlexSans-Regular.ttf
    italic: ../../fonts/IBMPlexSans/IBMPlexSans-Italic.ttf
    bold: ../../fonts/IBMPlexSans/IBMPlexSans-SemiBold.ttf
theme:
  fontName: Fraunces
  fallbackFonts: [IBM Plex Sans]
  fontSize: 10
  accentColor: "#7A3E1D"
  pageNumberText: "{page}"
  # The running header: the chapter of the page.
  headerText: "{h1}"
  # Book leading: lines 1.35 times the font size apart.
  lineHeight: 1.35
  # Long words break at the end of a line, in the language of the culture; justified lines get smaller gaps.
  hyphenate: true
# Book paragraphs: justified, no space between them, the first line indented after a paragraph. Side notes are block
# quotes in a box; image titles are captions.
styles:
  paragraph: { alignment: justify, spaceAfter: 0, firstLineIndent: 0.5 }
  quote: { background: "#F6EFE8", border: none, padding: 0.3, spaceAfter: 0.1 }
  caption: { italic: true }
# Prose: a newline inside a paragraph is a space, as in CommonMark.
markdown:
  breaks: false
outline: 2
# What must be true of the book: 'netpdf template check' verifies it on the layout.
checks:
  - name: short book
    pages: { max: 12 }
  - name: title shown
    shown: [title, subtitle, author, edition]
  - name: no layout problems
    noEvents: all
---

:::page header=false footer=false
:::

# {{ title }} {#title}

:::paragraph fontSize=13
*{{ subtitle }}*
:::

{{ author }}

{{ edition }}

:::pageBreak side=right
:::

:::page header=false
:::

## Contents {#contents}

:::toc levels=2
:::

:::pageBreak side=right
:::

# Before the press {#before-the-press}

For most of history a book was copied by hand. A scribe could copy a few pages a day, so a book was rare and
expensive, and every copy differed a little from the one it was made from.[^copies]

## Woodblocks

Printing from carved wooden blocks came first. The printer cut a whole page, text and pictures, into one block, inked
it and pressed paper onto it. A block printed thousands of copies, but a new page needed a new block, and a mistake
meant carving it again.[^woodblock]

## Movable type

Movable type splits the page into its letters. Each letter is a small piece, set in lines and locked in a frame;
after printing, the pieces go back into their case for the next page. Type made of baked clay, and later of wood and
metal, was used long before it reached Europe.

# The press {#the-press}

A press brings paper and inked type together under even pressure. The early presses were built like the screw
presses used for grapes and olives: the printer pulled a bar, the screw turned and the platen came down on the
paper.[^screw]

## Metal type

Good printing needs every letter of a font to be the same height and to stand square. Type cast from a mould in an
alloy of lead, tin and antimony was exact, cheap to make in quantity and could be melted down and cast again.
[Ink](#ink) had to change with it: the water-based inks of the copyists ran off metal.

## Ink

Printers' ink is closer to paint than to writing ink: soot ground in boiled linseed oil, which dries on the
paper.[^ink]

# Paper {#paper}

Paper is a mat of plant fibres. Rags were beaten to a pulp in water, a mould with a fine mesh was dipped into the
vat and lifted out level, and the water drained away to leave a sheet. The sheets were pressed between felts, dried
and sized with gelatine, so ink stays on the surface.

## Sizes

![A sheet folded once, twice and three times](../assets/folding.svg "Folio, quarto and octavo: one sheet folded once, twice and three times.")

A sheet folded once gives two leaves, a folio; folded twice, four leaves, a quarto; three times, eight leaves, an
octavo. The names still describe book sizes, and the A sizes of this book follow the same idea: an A5 page is an A4
sheet folded once.[^sizes]

> **Why "octavo"?** The name is Latin for "in eighths": each leaf is an eighth of the sheet it was printed on.

# After the press {#after-the-press}

Cheap printed books changed who could read, what they read and how quickly news and ideas travelled. The chapters
[before the press](#before-the-press) and [on the press itself](#the-press) describe the tools; their effect is a
subject for a longer book.

[^copies]: A copy of a copy carries the mistakes of both, which is why scholars compare manuscripts to find the
    oldest reading.
[^woodblock]: The oldest dated printed book that survives was printed from woodblocks.
[^screw]: The platen is the flat plate that presses the paper onto the type.
[^ink]: Linseed oil dries by taking up oxygen (O₂) from the air, not by evaporating.
[^sizes]: An A0 sheet has an area of one square metre; each next size is half of the one before: A0 → A1 → A2.
