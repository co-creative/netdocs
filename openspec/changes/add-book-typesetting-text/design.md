# Design

### Line height
A text block carries an optional line height factor. Without it, `LineMetrics` stays the maximum of
ascent − descent + line gap over the block's faces (today). With it, a line is `factor × font size` high and the
difference is split above and below the text (half-leading, as CSS), so the baseline moves down by half of it.
`theme.lineHeight` is the default of every text style; a style's own `lineHeight` wins. Tables, code blocks and the
header and footer bands keep the font's spacing.

### First-line indent
`TextLayouter.Layout` takes a first-line indent: the first line breaks at `width − indent` and is placed `indent`
further right; justification stretches it to its own width. The mapper sets the indent of a paragraph whose previous
block is a paragraph with the same containers and without a position or frame. A blank line between them doesn't
matter; a heading, list, quote, image, table, code block, divider, toc, notes or page break does.

### Captions
The compiler turns `![alt](path "title")` into the image block followed by a paragraph block of type caption (the
title's text; placeholders allowed). The image keeps with its caption: if the caption's first line doesn't fit under
the image, both move to the next page. The `caption` style: built-in 0.85 × body size, `spaceBefore` 0 (the image's
own 0.2 cm space after separates them), `spaceAfter` 0.25 cm, over `paragraph`. In a tagged PDF the caption is a `P`
after the `Figure`: a `Caption` element is only valid as the first or last child of a grouping element, and a `P`
keeps PDF/UA-1 simple.

### Boxed quotes
The quote rule tracking (one span per quote per page) also records the index of the page's first item of that span.
At close the box is inserted there, so it is painted under the text: a filled rectangle (`background`) and either the
left rule (today's `border: left`), a rectangle (`box`) or nothing. `padding` adds to the container's indent on both
sides, and above the first and below the last block of the quote; the box reaches the padding beyond the text.

### No data
The CLI treats an omitted `--data` as the JSON array `[{}]`. `--name` is then pointless and is rejected as before
only with several records.
