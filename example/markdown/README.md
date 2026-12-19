# Example: Markdown

A one-page release note that uses the Markdown a template can hold: headings, bold and italic text, inline code,
links (from the data too), a nested bullet list, an ordered list with code blocks in its items, a block quote, a
pipe table with rows from the data, a thematic break and an SVG image. The product and the company are fictional.

| File | What |
|---|---|
| `templates/release-note.md` | The note. Text in Lato, code in JetBrains Mono (`theme.codeFontName`) |
| `data/release.json` | One record: the version, the release date, links and the list of changes |
| `../brands/northwind.yml` | Northwind Atelier's brand file, shared with the letter (`example/letterhead`): Lato regular and bold, the font size and the accent colour. The template adds Lato's italics and the code font. |

Both fonts are declared and embedded, so the note renders as PDF/A too; CI renders it as PDF/A-2b and validates it
with veraPDF. The fonts are in `example/fonts` (SIL Open Font License; JetBrains Mono with its own `OFL.txt` in
`example/fonts/JetBrainsMono`). The logo is the letterhead example's `mark.svg`.

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\markdown\templates\release-note.md --data example\markdown\data\release.json --output example\markdown\output\release-note.pdf --force
```

Add `--conformance pdfa-2b` for the archival version.
