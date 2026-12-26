# Design

- **Inner and outer** share the fields of left and right in the model; the page remembers which key set them, so the check holds
  after a brand file is merged.
- **`:::group`** is a list on each block, apart from its quotes and list items, so spacing, indents and the tagged structure don't
  change. The innermost group decides over the styles.
- **Floating figures** wait in a queue. A page the layout starts places the ones that fit at its top before the block that caused the
  page goes on; a page break in the template and the end of the document place the rest first. Their structure elements are
  made where the template has them, so a tagged PDF keeps its reading order.
- A figure floats only outside lists, quotes and kept groups: inside them its place has a meaning.
- Risk: a figure after the text that refers to it. Figures only move forward, by as many pages as they need.
