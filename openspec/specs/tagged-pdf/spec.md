# tagged-pdf Specification

## Purpose
TBD - created by archiving change add-tagged-pdf. Update Purpose after archive.

## Requirements

### Requirement: Structure tree from the template
When tagging is on (`tagged: true`, `RenderSettings.Tagged` or `--tagged`), the PDF SHALL have a structure tree in
reading order with one element per template block: headings as `H1`–`H6` by level, paragraphs as `P`, lists as `L`
with `LI`, `Lbl` and `LBody`, block quotes as `BlockQuote`, code blocks as `Code`, tables as `Table` with `THead`,
`TBody`, `TR`, `TH` (with `Scope` `Column`) and `TD`, images as `Figure` with `Alt` from the alt text, and links as
`Link` referencing their annotation. The catalog SHALL have `/MarkInfo << /Marked true >>`, `/Lang` from the
template's `culture` (else `en`) and `/ViewerPreferences << /DisplayDocTitle true >>`. Without tagging the output SHALL
be byte-identical to before.

#### Scenario: Heading and table tagged
- **WHEN** a tagged template has `## Lines` and a pipe table with two columns and three rows
- **THEN** the structure tree has an `H2` followed by a `Table` with a `THead` of one `TR` with two `TH` and a `TBody`
  of three `TR`

#### Scenario: Table split over pages
- **WHEN** a tagged table spans two pages with its header repeated
- **THEN** the structure tree has one `Table`, and the repeated header on page 2 is an artifact

#### Scenario: Untagged unchanged
- **WHEN** a template without `tagged` renders
- **THEN** the bytes equal the bytes before this change

### Requirement: Page furniture as artifacts
A tagged PDF SHALL mark the page header, footer, page number line, repeated table headers and decorative lines and
rectangles as artifacts, which SHALL NOT appear in the structure tree.

#### Scenario: Footer is an artifact
- **WHEN** a tagged document of three pages has a footer
- **THEN** the footer text is inside `/Artifact` marked content on every page and in no structure element

### Requirement: PDF/UA-1
`accessibility: pdfua-1` (or `RenderSettings.Accessibility`, or `--accessibility pdfua-1`) SHALL turn tagging on and
fail validation when a font is not a declared, embedded TrueType font, when `documentTitle` is missing, when the
first heading is not level 1 (veraPDF's PDF/UA-1 profile, rule 7.4.2-1, requires it), or when a heading skips a level
after the first heading. An image with empty alt text (`![](rule.png)`) SHALL be written as an
artifact (decorative), and under PDF/UA SHALL give a warning `DECORATIVE_IMAGE` naming its line, so a reviewer sees
every image without a text alternative. The XMP SHALL carry `pdfuaid:part 1`. It SHALL combine with
`conformance: pdfa-2b` and `pdfa-3b`.

#### Scenario: Standard font refused
- **WHEN** a PDF/UA template sets no `theme.fontName`, so text would use Helvetica
- **THEN** validation fails stating that PDF/UA needs a declared font

#### Scenario: Decorative image
- **WHEN** a PDF/UA template has `![](rule.png)` on line 20
- **THEN** the image is written as an artifact, validation passes and a `DECORATIVE_IMAGE` warning names line 20

#### Scenario: Skipped heading level
- **WHEN** a PDF/UA template has `# Invoice` followed by `### Lines`
- **THEN** validation fails naming the `###` heading's line

#### Scenario: First heading below level 1
- **WHEN** a PDF/UA template's first heading is `## Lines`
- **THEN** validation fails naming that heading's line

#### Scenario: veraPDF passes
- **WHEN** the PDF/UA sample is rendered with `conformance: pdfa-2b` and `accessibility: pdfua-1`
- **THEN** veraPDF reports it compliant with PDF/UA-1 and PDF/A-2b

### Requirement: Links on images
In a tagged PDF an image with a link SHALL be a `Link` element with the `Figure` and the annotation. The figure's `Alt` and the annotation's
`Contents` SHALL be the alternative text, or the destination without one. Under PDF/UA an image with a link and no alternative text
SHALL give the `DECORATIVE_IMAGE` warning.

#### Scenario: Image with a link
- **WHEN** a tagged template has `[![Shop](shop.png)](https://shop.example)`
- **THEN** the structure tree has a `Link` with a `Figure`, and both are described as "Shop"

### Requirement: Links on repeated content
In a tagged PDF every link annotation SHALL belong to a `Link` element. The annotations on the copies of a block with `pages=all` or
`pages=following`, and of a repeated table header row, SHALL belong to the `Link` element of the original and SHALL have its description.
The content of the copies SHALL stay an artifact.

#### Scenario: Letterhead with a link
- **WHEN** a tagged document of three pages has a `:::paragraph` with a link and `pages=all`
- **THEN** the structure tree has one `Link` for it, with three annotations, and the text on pages 2 and 3 is an artifact

#### Scenario: Only on the following pages
- **WHEN** a tagged document of three pages has an image with a link and `pages=following` on page 1
- **THEN** its `Link` has the annotations of pages 2 and 3, described by the image's alternative text

#### Scenario: Link in a repeated header row
- **WHEN** a tagged table with a link in its header row goes on over two pages
- **THEN** the `Link` in the header cell has an annotation on both pages

#### Scenario: veraPDF
- **WHEN** a document with these three cases renders with `accessibility: pdfua-1`
- **THEN** veraPDF reports it as compliant with PDF/UA-1
