# Example: Book

A short book on A5 pages: a title page, a table of contents with page numbers, chapters with footnotes, links to
headings and bookmarks in the PDF. The text and the author are fictional; the font is Fraunces (`example/fonts`).

| File | What |
|---|---|
| `templates/book.md` | The book: A5, `outline: 2` (bookmarks for two heading levels), `:::toc levels=2`, footnotes printed by `:::footnotes` at the end, links such as `[Ink](#ink)` |
| `data/book.json` | One record: the title page. A book without data renders with `[{}]` as its data. |

The template's `checks` state that the book stays short, shows its title page and is free of overflow, widows and
orphans. CI runs them:

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template check --template example\book\templates\book.md --data example\book\data\book.json
```

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\book\templates\book.md --data example\book\data\book.json --output example\book\output\book.pdf --force
```
