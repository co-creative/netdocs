# Example: Helix Labs

A fictional software start-up's release notes and quote, sharing one brand file. The company, its product Relay and
the people are made up.

| File | What |
|---|---|
| `helix-labs.yml` | The brand: IBM Plex Sans (SemiBold as its bold face) for text and IBM Plex Mono for code, both declared and embedded; margins, font size, a dark indigo accent and heading colour, the footer, page numbers and the `en-GB` culture |
| `assets/helix-header.svg` | The page header, 21 cm wide: a gradient bar along the top edge, a faint gradient wedge in the corner and the mark, two helix strands with gradient strokes. The wordmark next to it is text, set by the templates |
| `templates/release-notes.md` | Release notes: the letterhead on every page (`pages=all`) and the release's name on later pages (`pages=following`), a section per highlight (`:::each`), the breaking changes and all changes as tables from the data, settings in code spans, an ordered list with code blocks, a quote and a link from the data. Rendered as **PDF/A-2b and PDF/UA-1** at once |
| `templates/quote.md` | A quote: a summary row, the items with zebra rows, totals without borders, a total under a rule, terms with a `mailto:` link and an acceptance table |
| `data/*.json` | One record each |

The two templates set no look of their own: everything comes from the brand, so `template validate` gives no
`BRAND_OVERRIDE` warnings. The release notes declare `conformance: pdfa-2b` and `accessibility: pdfua-1`; the header
graphic has alternative text (`alt="Helix Labs"`), so it's a figure in the structure tree. CI validates the PDF with
veraPDF against PDF/A-2b and PDF/UA-1.

The templates' `checks` say that the version is on the first page, every change and highlight is listed, the quote
fits one page up to 8 items and has its total and items shown, and nothing overflows. The known limits that
`template check --cases` finds are recorded next to each template (`*.known-cases.txt`).

Fonts: [IBM Plex](https://github.com/IBM/plex) under the SIL Open Font License, in `example/fonts/IBMPlexSans` and
`example/fonts/IBMPlexMono` with their licence.

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\helix-labs\templates\release-notes.md --data example\helix-labs\data\release-notes.json --output example\helix-labs\output\release-notes.pdf --force
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\helix-labs\templates\quote.md --data example\helix-labs\data\quote.json --output example\helix-labs\output\quote.pdf --force
```

`template explain --template example\helix-labs\templates\quote.md --effective` shows which look keys come from the
brand.
