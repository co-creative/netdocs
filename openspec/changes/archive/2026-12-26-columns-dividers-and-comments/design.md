# Design

- **A column is a container**, as a quote or list item is, so blocks stay a flat list. The engine sets its indents, because they
  depend on the text width.
- **A row is placed as one block.** Its columns are measured first; the row moves to the next page when it doesn't fit, and then
  every column starts at the row's top. Nothing inside can break the page.
- **A row taller than a page** can't be next to each other without splitting columns over pages. The columns follow each other
  instead, with an overflow event: content is never lost, and a check can refuse it.
- **`:::column` is explicit**, not "every block is a column": two paragraphs in one column would silently become two.
- **A divider that may be left out** stays at the bottom of a page without the block after it; else it would always move and vanish.
