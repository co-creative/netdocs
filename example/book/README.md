# Example: Book

A short book on A5 pages: a title page, a table of contents with page numbers, chapters with footnotes, links to
headings and bookmarks in the PDF. The text and the author are fictional; the font is Fraunces (`example/fonts`).

| File | What |
|---|---|
| `templates/book.md` | The book: A5, `outline: 2` (bookmarks for two heading levels), `:::toc levels=2`, footnotes at the bottom of the page (`page.footnotes`), links such as `[Ink](#ink)`; facing pages (`page.facingPages`) with the chapter in the header (`{h1}`), a title page without header and page number (`:::page`), the contents and the first chapter on a right-hand page (`:::pageBreak side=right`); book typesetting: `theme.lineHeight`, `theme.hyphenate`, justified paragraphs with `firstLineIndent`, a side note as a boxed quote, an image with a caption |
| `assets/folding.svg` | The figure: a sheet folded once, twice and three times |
| `data/book.json` | One record: the title page. A book without data renders without `--data`. |

The template's `checks` state that the book stays short, shows its title page and is free of overflow, widows and
orphans. CI runs them:

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template check --template example\book\templates\book.md --data example\book\data\book.json
```

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\book\templates\book.md --data example\book\data\book.json --output example\book\output\book.pdf --force
```
