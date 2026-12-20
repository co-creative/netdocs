## MODIFIED Requirements

### Requirement: Brand file
A brand file SHALL be YAML in the front-matter syntax and SHALL accept the keys `page.*`, `fonts.*`, `theme.*`,
`styles.*`, `culture` and `locked`. Any other key (such as `data`, `checks` or `documentTitle`) SHALL fail parsing
naming the brand file, the line and the accepted keys. Font paths in a brand file SHALL resolve relative to the brand
file's folder. A template's `styles` SHALL override the brand's property by property.

#### Scenario: Brand with fonts
- **WHEN** `brand/acme.yml` declares `fonts.Lato.regular: fonts/Lato-Regular.ttf` and `theme.fontName: Lato`
- **THEN** a template using the brand embeds `brand/fonts/Lato-Regular.ttf` and sets its text in Lato

#### Scenario: Content key in a brand
- **WHEN** a brand file has `data:`
- **THEN** parsing fails naming the brand file and the line

#### Scenario: Style overridden by property
- **WHEN** the brand sets `styles.h1: { fontSize: 24, color: "#312E81" }` and the template sets `styles.h1.fontSize: 20`
- **THEN** `#` headings are 20 pt and indigo
