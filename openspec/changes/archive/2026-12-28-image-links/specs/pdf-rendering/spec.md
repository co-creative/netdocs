## ADDED Requirements
### Requirement: Clickable images
An image with a link SHALL have one link annotation over exactly the drawn image, on the page the image is placed on, also when it
floats, stands in a column or a group, has a fixed position or is repeated on later pages. Its caption SHALL NOT be part of it.

#### Scenario: Floating image with a link
- **WHEN** a floating image with a link moves to the top of the next page
- **THEN** its link annotation is on that page, over the image

#### Scenario: Link in the caption
- **WHEN** an image with a link has a caption with another link
- **THEN** the image and the caption's text each have their own link annotation
