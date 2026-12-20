# Example: Maison Verte

A fictional Brussels bistro's menu and dinner invitations, sharing one brand file. The bistro, its chef, the
winemaker and the guests are made up.

| File | What |
|---|---|
| `maison-verte.yml` | The brand: Fraunces in three faces, wide margins, centred headings and paragraphs, heading sizes (`styles`), an olive accent colour, the footer, no page numbers and the `fr-BE` culture |
| `assets/maison-verte-mark.svg` | The mark: an olive branch, with leaves in a linear gradient reused with `use`, and olives in a radial gradient with a highlight |
| `assets/maison-verte-frame.svg` | The page frame: a double rule, the outer one in a gradient from olive to gold, and a sprig in each corner |
| `assets/maison-verte-rule.svg` | A divider: two fine rules fading out to the ends, a leaf and an olive |
| `templates/menu.md` | The menu: the lunch formula in a box, the chef's suggestions shown only when there are some (`:::if condition="suggestions"`), then starters, mains and desserts from the data, each with its price |
| `templates/invitation.md` | A personal invitation to a wine dinner: the guest's name, the date and time in French, the courses with their wines, the price and how to reply |
| `data/menu.json` | One menu |
| `data/invitation.json` | Two guests: two invitations, named after each record's `id` |

Prices and dates are formatted by the brand's culture: `{{ price | currency:EUR }}` prints `24,00 €` and
`{{ starts | date:dddd d MMMM yyyy }}` prints `samedi 13 février 2027`. The frame is a positioned image drawn first,
so the text sits on top of it; the mark and the dividers are flow images centred with `alignment=center`. The
name of the restaurant and of the event are `#` headings and the menu's section titles `##` headings, sized and
centred by the brand's `styles`: they read as headings in the PDF's structure too, without a `:::paragraph` per title.

The templates' `checks` say that the menu and each invitation are exactly one page, every dish has its price, a
guest gets every dish, wine and the address to reply to, and nothing overflows. The known limits that
`template check --cases` finds are recorded next to each template (`*.known-cases.txt`).

Font: [Fraunces](https://github.com/undercasetype/Fraunces) (Undercase Type) in its static 9 pt optical size, under
the SIL Open Font License, in `example/fonts/Fraunces` with its licence.

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\maison-verte\templates\menu.md --data example\maison-verte\data\menu.json --output example\maison-verte\output\menu.pdf --force
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\maison-verte\templates\invitation.md --data example\maison-verte\data\invitation.json --output example\maison-verte\output --name "invitation-{id}.pdf" --force
```
