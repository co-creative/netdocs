# Example: Booklet

*Slow Bread*, a booklet of eight A5 pages (two A4 sheets, folded and stapled): a drawn cover, a table of contents and five
short chapters with figures. The text and the author are fictional; the font is Fraunces (`example/fonts`).

| File | What |
|---|---|
| `templates/booklet.md` | The booklet, with the parts of the template format that make a printed page (below) |
| `assets/booklet-*.svg` | The cover and the figures; the labels of `booklet-rise.svg` use `<tspan>` |
| `data/booklet.json` | One record: the cover's text, the ingredients and the schedule |

What to look for in the template:

- the cover: an image and text at a fixed position; the next chapter (`h1` with `pageBreakBefore`) starts on page 2
- `:::image float=section` in "The starter": the figure moves to the next page, the text fills this one, and "Keeping it" waits
- `:::columns`: a picture next to its text in "The dough", two lists next to each other in "Shape and rest"
- `styles.image`: the space around every figure, also the ones without a caption
- `styles.divider` prints `* * *` for `---`; `:::divider` draws a line with its own look
- `firstLineIndent=0` on the small print under the schedule
- comments (`<!-- ... -->`), which are never printed

The template's `checks` state that the booklet has eight pages, a complete cover and no layout problems. CI runs them.

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\booklet\templates\booklet.md --data example\booklet\data\booklet.json --output example\booklet\output\booklet.pdf --force
```
