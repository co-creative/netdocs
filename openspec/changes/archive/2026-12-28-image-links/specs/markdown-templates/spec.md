## ADDED Requirements
### Requirement: Image links
`:::image` SHALL accept `link`, and an image alone in a link that is alone in its paragraph SHALL be an image with that link. The
destination SHALL follow the rules of a link in the text: `http`, `https`, `mailto` or `#id`, placeholders bound per record, and the same errors.

#### Scenario: Link on the directive
- **WHEN** a `:::image` has `link="{{ url }}"` and the record's url is `https://shop.example`
- **THEN** the image links to `https://shop.example`

#### Scenario: Markdown form
- **WHEN** a paragraph consists only of `[![Shop](shop.png)](https://shop.example)`
- **THEN** the image is drawn as `![Shop](shop.png)` is, and links to `https://shop.example`

#### Scenario: Unsafe image link
- **WHEN** a `:::image` has `link="javascript:alert(1)"`
- **THEN** validation fails naming the links that are supported

## MODIFIED Requirements
### Requirement: Every construct is rendered or rejected
Each CommonMark construct SHALL be rendered, or SHALL fail validation with a message naming the construct and the
template line. Raw HTML (blocks and inline) other than `<br>` and comments, an image inside running text (one alone in a link that is alone in
its paragraph isn't), and a link whose
destination isn't `http:`, `https:`, `mailto:` or `#id` SHALL fail validation.

#### Scenario: Raw HTML
- **WHEN** a template contains `<div class="note">`
- **THEN** validation fails stating that HTML isn't supported, with the line

#### Scenario: Anchor link
- **WHEN** a paragraph contains `[see totals](totals.md#totals)`
- **THEN** validation fails naming the links that are supported

#### Scenario: Image alone in a paragraph
- **WHEN** a paragraph consists only of `![Logo](../assets/logo.png)`
- **THEN** the image is drawn at its natural size in the flow, left-aligned

#### Scenario: Image inside text
- **WHEN** a paragraph reads `Signed ![](sig.png) by us`
- **THEN** validation fails stating that images must be alone in their paragraph
