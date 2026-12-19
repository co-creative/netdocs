# Example: Typography

This folder renders the same lorem ipsum document in four fonts, to show how text flows: justified paragraphs,
`#`/`##`/`###` headings, an italic paragraph, a thematic break (`---`), a link, and headings that stay with the block after them at a page
break.

| Template | Font |
|---|---|
| `templates/typography-lato.md` | Lato, declared TrueType (regular, bold, italic, bold italic), embedded as a subset |
| `templates/typography-helvetica.md` | Helvetica, PDF standard font (not embedded) |
| `templates/typography-times.md` | Times, PDF standard font |
| `templates/typography-courier.md` | Courier, PDF standard font (monospaced) |
| `brand.yml` | The look the four share: page size and margins, font size, accent colour, footer, page numbers, justified paragraphs |

The templates differ only in their front matter, and there only in the font and the header: the rest of the look
comes from the brand file they name with `brand: ../brand.yml`. The body is the same. Lato comes from
`example/fonts` (SIL Open Font License, `OFL.txt` there). The templates have no placeholders,
so the data is a single empty record (`data/sample.json`).

Because each font has its own metrics, the page breaks fall in different places. Look at the bottom of each page:
a heading is never the last line on a page. It moves to the next page unless at least the first line of the paragraph
below it fits (Times, page 1, shows that case). There is no widow or orphan control beyond that, so a page can end
or begin with a single line of a paragraph.

## Render

```powershell
foreach ($font in 'lato', 'helvetica', 'times', 'courier') {
  dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\typography\templates\typography-$font.md --data example\typography\data\sample.json --output example\typography\output\typography-$font.pdf --force
}
```
