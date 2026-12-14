## MODIFIED Requirements

### Requirement: Images
Image blocks SHALL accept PNG, JPEG and SVG files, sized by width and/or height with the aspect ratio kept unless
disabled, either flowing (with alignment) or at an absolute position. Other formats SHALL fail validation.

#### Scenario: BMP rejected
- **WHEN** an image block refers to a .bmp file
- **THEN** validation fails with an error stating that only PNG, JPEG and SVG are supported

#### Scenario: SVG logo
- **WHEN** an image block refers to an SVG file with a `viewBox` and a width of 3 cm is given
- **THEN** the image is drawn 3 cm wide with the height following the `viewBox` aspect ratio
