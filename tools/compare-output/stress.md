---
documentTitle: Stress
culture: en-GB
page:
  width: 14.8
  height: HEIGHT
  facingPages: true
  marginTop: 1.6
  marginOuter: 1.4
  marginBottom: 1.6
  marginInner: 2.2
  footnotes: NOTES
theme:
  fontSize: 9
  headerText: "{h1} / {h2}"
  firstPageHeaderText: "First"
  footerText: "Footer {page}"
  pageNumberText: "{page} of {pages}"
  hyphenate: true
styles:
  paragraph: { alignment: justify, firstLineIndent: 0.4 }
  quote: { background: "#EEEEEE", border: box, padding: 0.2, keepTogether: KEEP }
  list: { keepTogether: true }
  divider: { atPageTop: false }
outline: 3
---

:::paragraph left=1 top=0.4 width=5 border=true pages=all
Repeated
:::

:::toc levels=3
:::

# Chapter one with a title that is long enough to be shortened in the header band of a narrow page

Money is a promise to pay[^a]. Banks create most of it[^b], and responsibility for representation lies with international organisations[^c]. See [the end](#end) and [a site](https://example.com/a-long-link-that-continues-over-the-line-because-it-is-long).

:::image path="../assets/booklet-rise.svg" width=6 float=section alt="Jars"
Figure with a note[^a] in its caption
:::

A paragraph after the figure that goes on for a couple of lines so that it can be split between pages, with two lines on each side at the least.

- One item with a note[^d]
- Two
  1. Nested
  2. Nested again, with text that is long enough to wrap onto a second line in this narrow page
-
- > A quote in a list[^b]

## Section with a table

:::table keepWithNext=true
| Name | Text | Amount |
|:-----|:----:|-------:|
| A[^a] | Text that wraps in its cell because it is long | 1 |
| B | **bold** and `code` | 2 |
| C[^e] | [link](https://example.com) | 3 |
| D | Text | 4 |
| E | Text | 5 |
:::

> A boxed quote with a paragraph.
>
> > And a quote inside it, with more text so that it wraps to another line on this page.
>
> - An item in the quote

---

```
code line 1
	tabbed line that is much longer than the width of the page so it has to be broken somewhere along the way
code line 3
code line 4
code line 5
```

:::image path="../assets/booklet-scores.svg" width=9 float=true alt="Scores"
Second figure
:::

### Columns below

:::columns gap=0.5 alignment=middle
:::column width=4
:::image path="../assets/booklet-fold.svg" width=3 alt="Fold"
:::
:::
:::column
> Boxed in a column.

Text beside it[^f], long enough to take a few lines so that the columns differ in height and the alignment matters.

- list
- in a column
:::
:::

:::group
This group stays together.

It has two paragraphs.
:::

:::paragraph keepWithNext=true
Kept with the divider.
:::

:::divider text="* * *"
:::

> > A quote that opens with a quote[^h], so both boxes start at the same text.
>
> The outer one goes on with a note of its own[^b] and enough text to take another line or two on a narrow page.

> 1. A numbered item in a box[^i]
> 2. Another, with a longer text that wraps in the box and may end at the bottom of a page[^c]

- - A list in a list
  - Second[^h]

```
short
```

## Another section

:::spacer height=1
:::

A long paragraph follows. Money is a promise to pay, and the responsibility for the representation of the organisation lies with the internationalisation committee. It meets every month and writes down what it decided. Nobody reads that, but it is there, and that is what matters to the people who asked for it. The next meeting is on a Thursday[^g].

:::pageBreak side=right
:::

# Chapter two

:::image path="../assets/booklet-rise.svg" width=5 alt="In flow"
Caption in flow
:::

:::paragraph left=2 top=3 width=4
Positioned[^a]
:::

:::table
| Name | Text |
|:-----|:-----|
| A | A row |
| B[^j] | A row whose note is longer than a low page |
| C | A row |
:::

:::columns
:::column
---

A column that starts with a divider.
:::
:::column
Text next to it.
:::
:::

:::pageBreak
:::

:::paragraph left=2 top=2 width=4 pages=following
On the later pages
:::

:::spacer height=0.5
:::

:::spacer height=0.5
:::

:::heading level=1 pageBreakBefore=true
On the page with only spacers
:::

:::pageBreak
:::

:::paragraph left=2 top=3 width=4
On this page only
:::

:::heading level=1 pageBreakBefore=true
On the page after it
:::

:::heading level=1 pageBreakBefore=left
On a left page
:::

# The end {#end}

Last words[^g].

[^a]: Note a.
[^b]: Note b is a longer note that takes more than one line at the bottom of the page, so that it can be split between two pages when there is little room.
[^c]: Note c.
[^d]: Note d with a [link](https://example.com/d).
[^e]: Note e in a table.
[^f]: Note f in a column.
[^g]: Note g, again rather long, because long notes are what makes a page layout difficult, and this one goes on for a while to take three lines.
[^h]: Note h, in a box, of a good two lines long because the text of this note simply goes on until it does not fit one line.
[^i]: Note i.
[^j]: Note j. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one. This note is long enough to fill a low page, and then it goes on over the next one.
