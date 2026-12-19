# Example: Accessible (PDF/UA-1)

A two-page council notice rendered as a tagged PDF that follows PDF/UA-1 and PDF/A-2b
(`accessibility: pdfua-1`, `conformance: pdfa-2b`). The council, the address and the reference are fictional.

| File | What |
|---|---|
| `templates/notice.md` | The notice: a logo with alternative text, headings, a charges table, an ordered list with a link, a block quote, and a collection calendar that runs onto page 2 |
| `data/notice.json` | One record: the address, the charges and 52 collection days |
| `../brands/northwind.yml` | The brand file shared with the letter and the release note: Lato regular and bold, so every font is declared and embedded |

The PDF has a structure tree in the template's order: `H1` and `H2` headings, `P` paragraphs, `L`/`LI`/`Lbl`/`LBody`
for the list, `BlockQuote`, `Table`/`THead`/`TBody`/`TR`/`TH`/`TD` for the tables, a `Link` with its annotation, and a
`Figure` with the logo's alternative text. The header, footer, page numbers, table borders and the header row repeated
on page 2 are artifacts, which assistive technology skips. The document language (`/Lang`) is `en-GB`, from
`culture`.

CI renders the notice and validates it with veraPDF against PDF/UA-1 and PDF/A-2b (the `conformance` job in
`.github/workflows/ci.yml`).

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\accessible\templates\notice.md --data example\accessible\data\notice.json --output example\accessible\output\notice.pdf --force
```
