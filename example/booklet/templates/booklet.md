---
documentTitle: "{{ title }}"
culture: en-GB
# A booklet: eight A5 pages, printed on two A4 sheets, folded and stapled. The inner margin is at the fold.
page:
  size: A5
  marginTop: 2.0
  marginOuter: 1.5
  marginBottom: 2.0
  marginInner: 1.9
  facingPages: true
  footnotes: page
fonts:
  Fraunces:
    regular: ../../fonts/Fraunces/Fraunces9pt-Regular.ttf
    italic: ../../fonts/Fraunces/Fraunces9pt-Italic.ttf
    bold: ../../fonts/Fraunces/Fraunces9pt-SemiBold.ttf
theme:
  fontName: Fraunces
  fontSize: 10
  accentColor: "#8A4B1F"
  pageNumberText: "{page}"
  headerText: "{h1}"
  lineHeight: 1.35
  hyphenate: true
styles:
  # Every chapter starts a page; the cover holds only blocks at a fixed position, and that counts as a page too.
  h1: { fontSize: 22, pageBreakBefore: true, spaceAfter: 0.4 }
  h2: { fontSize: 13, spaceBefore: 0.5 }
  paragraph: { alignment: justify, spaceAfter: 0, firstLineIndent: 0.5 }
  # The space around every figure; it comes below the caption of a figure that has one.
  image: { alignment: center, spaceBefore: 0.3, spaceAfter: 0.4 }
  caption: { italic: true, fontSize: 9, alignment: center }
  quote: { background: "#FBF3E6", border: none, padding: 0.3, spaceBefore: 0.3 }
  # What '---' looks like.
  divider: { text: "* * *", spaceBefore: 0.3, spaceAfter: 0.3 }
markdown:
  breaks: false
outline: 2
data:
  title: string
  subtitle: string
  author: string
  edition: string
  ingredients[]:
    name: string
    grams: number
    share: number
  schedule[]:
    time: string
    step: string
checks:
  - name: two sheets, eight pages
    pages: { exactly: 8 }
    when: { count: schedule, max: 6 }
  - name: cover complete
    shown: [title, subtitle, author, edition]
  - name: no layout problems
    noEvents: all
  - name: every field used
    allFieldsShown: true
---

<!-- The cover: a drawing to the edges of the page with the title over it. A comment like this one is never printed. -->

:::page header=false footer=false
:::

:::image path="../assets/booklet-cover.svg" left=0 top=0 width=14.8 height=21 alt="A round loaf with a curved score on a wooden board"
:::

:::paragraph left=1.5 top=2.2 width=11.8 fontSize=38 bold=true alignment=center color="#5B3418"
{{ title }}
:::

:::paragraph left=1.5 top=4.5 width=11.8 fontSize=13 italic=true alignment=center color="#5B3418"
{{ subtitle }}
:::

:::paragraph left=1.5 top=18.4 width=11.8 fontSize=12 alignment=center color="#FBF3E6"
{{ author }}
:::

# In this booklet {#contents}

:::toc levels=1
:::

<!-- One divider with its own look; the others in the booklet are the style's. -->

:::divider text="" width=3 thickness=2 color="#B3462B" alignment=left spaceBefore=0.6 spaceAfter=0.6
:::

## One day, one night

:::table rowsFrom=schedule borders=none widths="1.6 *"
| Time | Step |
|---|---|
| {{ time }} | {{ step }} |
:::

:::spacer height=0.5
:::

:::paragraph fontSize=9 italic=true firstLineIndent=0 alignment=left
{{ edition }}. The times are for a kitchen at about 21 °C.
:::

# The starter {#starter}

A sourdough starter is flour and water in which wild yeast and bacteria live. The yeast makes the gas that lifts the
bread; the bacteria make the acids that give it its taste.[^acids] Feed it flour and water, and it grows.

Put a rubber band around the jar at the level of the starter after each feeding. It shows at a glance how far the
starter has come.

## Starting one

Stir 50 grams of wholemeal flour into 50 grams of water in a clean jar, and put the lid on loosely. Every day, throw away
half and stir in the same amounts of fresh flour and water.

The first days are unruly: a burst of bubbles on day two, then nothing. That is normal. After a week or two the starter rises
and falls at the same pace after every feeding, and smells of yoghurt and apples.

## Feeding

<!-- float=section: the figure doesn't fit below this heading, so it goes to the top of the next page and the text goes on
here. The next heading of this level, "Keeping it", waits for it. -->

:::image path="../assets/booklet-rise.svg" width=10 float=section alt="Three jars: just fed, doubled and domed, and sunk in the middle"
The band marks where the starter stood after feeding.
:::

Keep a spoonful of the old starter, and stir in equal weights of flour and water. In a warm kitchen it doubles in four
to six hours. Use it at its highest point, when the top is domed and full of bubbles.

---

What you throw away at a feeding is good for pancakes, crackers and waffles. Keep it in a second jar in the fridge.

## Keeping it

A starter that lives in the fridge needs a feeding about once a week. Give it one more the day before you bake.

Grey liquid on top is harmless: the starter is hungry. Pour it off, or stir it in for a sharper taste. Pink or orange
streaks, or mould, mean the jar has to go.

> **Is it ready?** Drop a teaspoon of starter into a glass of water. If it floats, it holds enough gas to lift a loaf.

# The dough {#dough}

Bakers count in percentages of the flour. The flour is always 100%, so a recipe grows or shrinks without new sums.

:::spacer height=0.3
:::

:::table rowsFrom=ingredients borders=rows widths="* 2.2 2.2"
| Ingredient | Grams | Share |
|---|---:|---:|
| {{ name }} | {{ grams | number:0 }} | {{ share | percent }} |
:::

:::spacer height=0.3
:::

Mix the flour and the water first, and leave them alone for half an hour. Then work in the starter and the
salt.[^autolyse]

## Folding

<!-- A picture next to its text. -->

:::columns gap=0.6 alignment=middle
:::column width=3.6
:::image path="../assets/booklet-fold.svg" width=3.6 spaceBefore=0 spaceAfter=0 alt="One side of the dough is lifted and laid over the middle"
:::
:::
:::column
**Lift, stretch, lay over.** Wet your hand, take one side of the dough, pull it up and lay it over the middle. Turn the
bowl a quarter and do the same, four times in all.
:::
:::

:::spacer height=0.3
:::

Fold every half hour, four rounds long. The dough starts out slack and sticky; by the last round it holds its shape.
Then let it rest until it is half as big again.

# Shape and rest {#shape}

Tip the dough onto a floured table. Fold the sides in to a ball, turn it over, and pull it towards you with both hands
so the skin tightens. Lay it upside down in a floured basket.

The night in the fridge does two things. The cold slows the yeast, so the loaf waits until you are ready; and the bacteria
work on, so the taste deepens.

## Two ways to wait

:::columns gap=0.6
:::column
**In the fridge**

- 12 to 16 hours
- fuller taste
- firm, easy to score
:::
:::column
**On the table**

- 2 to 3 hours
- milder taste
- bread the same day
:::
:::

---

Press a floured finger into the loaf. If the dent springs back at once, wait; if it comes back slowly, bake.

# The oven {#oven}

Heat the oven to 240 °C with a cast-iron pot inside, for at least half an hour. The closed pot holds the steam of
the dough itself, which keeps the crust soft while the loaf rises.

:::image path="../assets/booklet-scores.svg" width=10 float=section alt="Three round loaves: one curved cut, a cross and three straight lines"
Three ways to score a loaf.
:::

## Scoring

Cut the top about a centimetre deep with a razor blade, in one quick movement. The loaf opens along the cut instead of
tearing where it likes.

## Baking

1. Lower the loaf into the hot pot and close the lid.
2. Bake for 25 minutes.
3. Take off the lid, turn the oven down to 220 °C and bake for another 20 minutes, until the crust is dark brown.

> **Take care.** The pot stays hot long after it leaves the oven.

# At the table {#table}

Let the loaf cool on a rack for at least an hour. Inside, it is still setting: cut too early, the crumb is gummy.

Keep it cut side down on a board, or in a cloth. After three days it makes the best toast; after five, breadcrumbs.

:::divider width=3 thickness=2 text="" color="#B3462B" spaceBefore=0.6 spaceAfter=0.6
:::

## Notes for the next loaf

:::table borders=rows widths="4 *"
| What happened | What to try |
|---|---|
| Flat and dense | A riper starter, or a longer rest |
| Flat and sticky | A shorter rest |
| Pale crust | Ten more minutes without the lid |
| Burnt base | A baking tray under the pot |
:::

[^acids]: Mostly lactic acid, which is mild, and acetic acid, which is sharp.
[^autolyse]: Bakers call this rest the *autolyse*. The gluten starts to form without any kneading.
