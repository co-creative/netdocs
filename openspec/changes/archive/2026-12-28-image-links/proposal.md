# Images that are links

## Why
A book has QR codes at its figures. On paper readers scan them; on a screen they expect to click them, and an image can't be a link yet.

## What Changes

```md
:::image path="qr.svg" alt="The shop" link="https://shop.example"
Scan or click.
:::

[![The shop](qr.svg)](https://shop.example)
```

- `:::image` takes `link`, with the destinations and the checks of a link in the text, placeholders included.
- An image alone in a link that is alone in its paragraph is that link. It failed before.
- All of the drawn image is clickable, wherever it is placed. The caption isn't, and keeps its own links.
- In a tagged PDF the `Figure` is in a `Link` element, described by the image's alternative text.

## Decisions
- **Without alternative text** the destination describes the figure and the link: a link can't be decorative, and PDF/UA wants both described.
  The `DECORATIVE_IMAGE` warning says so.
- **Not in the SVG:** links to parts of an image, or taken from the SVG file, are left out.

## Impact
- Additive, a minor version. Templates that rendered before don't change by a byte.
- Public API, CLI, dependencies and targets: none.
