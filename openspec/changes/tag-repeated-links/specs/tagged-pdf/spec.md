## ADDED Requirements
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
