# brand-files Specification

## Purpose
The look of templates (page, fonts, theme, defaults, culture) declared once in a brand file that templates name with `brand:`; overrides are visible, and `template explain --effective` shows where each value comes from.

## Requirements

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

### Requirement: Template uses a brand
The front matter SHALL accept `brand: <path>`, resolved through the template's asset provider. The brand's values
SHALL apply first and the template's values SHALL override them key by key. A missing or unreadable brand file SHALL
fail parsing naming the path.

#### Scenario: Brand values apply
- **WHEN** a template has `brand: acme.yml` and no `theme:` keys, and the brand sets `theme.accentColor: "#C8102E"`
- **THEN** links and accents render in `#C8102E`

### Requirement: Overrides are reported
A template value that overrides a brand value SHALL give a warning `BRAND_OVERRIDE` naming the key, the template's
value and the brand's value. When the brand file has `locked: true`, an override SHALL fail parsing instead.

#### Scenario: Override warned
- **WHEN** the brand sets `theme.fontSize: 10` and the template sets `theme.fontSize: 11`
- **THEN** the template renders at 11 points and `validate` prints a `BRAND_OVERRIDE` warning

#### Scenario: Locked brand
- **WHEN** the brand has `locked: true` and the template sets `theme.accentColor`
- **THEN** parsing fails naming the key and the brand file

### Requirement: Effective values
`template explain --effective` SHALL print, before the outline, every look key in effect with its value and its
source (`brand <path>`, `template` or `default`).

#### Scenario: Sources shown
- **WHEN** `explain --effective` runs on a template that uses a brand and overrides `theme.fontSize`
- **THEN** the output lists `theme.fontSize = 11 (template)` and `theme.accentColor = #C8102E (brand acme.yml)`
