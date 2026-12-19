# Example: Letterhead

A one-page letter with a company logo in SVG. The company and the people are fictional.

| File | What |
|---|---|
| `templates/letterhead.md` | The letter: the logo as a positioned image, sender and date as positioned paragraphs, then the text |
| `assets/mark.svg` | The logo: a radial gradient (the sun), a faded group of waves with a linear gradient, a rotated sail with one opacity over its fill and outline, and a wordmark drawn as bars |
| `data/letter.json` | One record |
| `../brands/northwind.yml` | Northwind Atelier's brand file, shared with the release note (`example/markdown`): Lato, the font size and the accent colour. The template adds its margins and footer. |

The PDF holds the logo as vector paths: gradients become PDF shading patterns and opacity over a group becomes a
transparency group. CI renders the letter as PDF/A-2b and validates it with veraPDF.

The template's `checks` state that the letter is exactly one page, signed on the last page, addressed (recipient,
subject and body shown) and free of overflow, widows and orphans. CI runs them:

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template check --template example\letterhead\templates\letterhead.md --data example\letterhead\data\letter.json
```

## Render

```powershell
dotnet run --project Net.Code.Pdf\Net.Code.Pdf.csproj -- template render --template example\letterhead\templates\letterhead.md --data example\letterhead\data\letter.json --output example\letterhead\output\letter.pdf --force
```

Add `--conformance pdfa-2b` for the archival version.
