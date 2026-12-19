# Example: Aurora Studio

A fictional design agency's proposal and invoice, sharing one brand file. The studio, its client and the people are
made up.

| File | What |
|---|---|
| `aurora-studio.yml` | The brand: one font family, *Aurora*, made of two typefaces (below); generous margins, a deep teal accent colour, justified paragraphs, the footer, page numbers and the `en-IE` culture |
| `assets/aurora-mark.svg` | The mark: a night sky in a radial gradient with three arcs of light in a linear gradient, a horizon and a star |
| `assets/aurora-cover.svg` | The proposal's cover: ribbons of light across the page, bands between two curves with linear gradients and opacity, and thin gold lines |
| `templates/proposal.md` | A proposal: a cover of positioned blocks over the ribbons, then sections with a pull quote, goals, a timeline, the team, the scope with zebra rows, the totals and the next steps |
| `templates/invoice.md` | An invoice for the first phase: the mark and a large serif "Invoice", a billing block, the lines, totals and the payment details |
| `data/*.json` | One record each |

**Serif headings with a sans-serif text.** A template has one text font (`theme.fontName`), and headings are set in
its bold face. The brand declares the family *Aurora* with Source Sans 3 as its regular and italic faces and DM Serif
Display as its bold face, so headings, table headers and `**bold**` text are set in the serif and everything else in
the sans-serif. That's a choice with consequences: bold text in a paragraph is serif too.

The cover is page 1: positioned paragraphs (the title at 32 pt) and the ribbons as a positioned image, then a
`:::pageBreak`. The templates set no look of their own: everything comes from the brand, so `template validate` gives
no `BRAND_OVERRIDE` warnings.

The templates' `checks` say that the proposal stays within four pages up to 8 scope items and names the client on
the cover, the invoice fits one page up to 10 lines with its payment details, and nothing overflows. The known limits
that `template check --cases` finds are recorded next to each template (`*.known-cases.txt`).

Fonts, both under the SIL Open Font License, in `example/fonts` with their licence:
[Source Sans 3](https://github.com/adobe-fonts/source-sans) (Adobe) and
[DM Serif Display](https://github.com/google/fonts/tree/main/ofl/dmserifdisplay) (Colophon Foundry).

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\aurora-studio\templates\proposal.md --data example\aurora-studio\data\proposal.json --output example\aurora-studio\output\proposal.pdf --force
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\aurora-studio\templates\invoice.md --data example\aurora-studio\data\invoice.json --output example\aurora-studio\output\invoice.pdf --force
```
