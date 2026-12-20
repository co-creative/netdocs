# Example: Van Dam Advocaten

A fictional Brussels law firm's letter and fee note (*staat van kosten en ereloon*), sharing one **locked** brand
file. The firm, its client, the other party and the matter are made up.

| File | What |
|---|---|
| `van-dam-advocaten.yml` | The brand, with `locked: true`: Times (a PDF standard font), black as the accent colour, heading sizes and justified paragraphs (`styles`), the margins, the footer, Dutch page numbers and the `nl-BE` culture |
| `assets/van-dam-monogram.svg` | The monogram: a V and a D drawn as strokes in a square with a double rule, in black only |
| `assets/van-dam-rule.svg` | The rule under the letterhead: a heavy rule fading from black to grey and a hairline |
| `templates/letter.md` | A formal letter: the letterhead as positioned blocks, the address in the envelope window, a reference table, the subject, the text, the signature and the enclosures (shown only when there are some) |
| `templates/fee-note.md` | A fee note: the services with date, hours (`number:2`) and amount, the costs, the totals, the advance paid and the balance |
| `data/*.json` | One record each |

**A locked brand.** With `locked: true`, a template that sets one of the brand's keys doesn't parse: every letter and
fee note of the firm keeps the same look. For example, `theme.fontSize: 12` in the letter gives

```text
theme.fontSize can't be set here: the brand '../van-dam-advocaten.yml' is locked and sets it (line 11 of the brand file). Remove it from the template.
```

**Standard fonts only.** Times needs no font file, and the PDF doesn't embed it, so the files are small. In
exchange, the text is limited to the WinAnsi characters (validation names any other character), and the documents
can't be PDF/A or PDF/UA, which require embedded fonts. Amounts and dates follow `nl-BE`: `€ 1.192,99`,
`14 december 2026`.

The templates' `checks` say that the letter is at most two pages, signed on the last page and addressed, the fee note
is at most two pages up to 25 services with the balance on the last page, and nothing overflows. The known limits
that `template check --cases` finds are recorded next to each template (`*.known-cases.txt`).

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\van-dam-advocaten\templates\letter.md --data example\van-dam-advocaten\data\letter.json --output example\van-dam-advocaten\output\letter.pdf --force
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\van-dam-advocaten\templates\fee-note.md --data example\van-dam-advocaten\data\fee-note.json --output example\van-dam-advocaten\output\fee-note.pdf --force
```
