## ADDED Requirements
### Requirement: Links on images
In a tagged PDF an image with a link SHALL be a `Link` element with the `Figure` and the annotation. The figure's `Alt` and the annotation's
`Contents` SHALL be the alternative text, or the destination without one. Under PDF/UA an image with a link and no alternative text
SHALL give the `DECORATIVE_IMAGE` warning.

#### Scenario: Image with a link
- **WHEN** a tagged template has `[![Shop](shop.png)](https://shop.example)`
- **THEN** the structure tree has a `Link` with a `Figure`, and both are described as "Shop"
