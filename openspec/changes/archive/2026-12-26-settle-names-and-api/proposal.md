# Settle the names and the API before 1.0

## Why

A review of every template key and public type, and a real book set with the library, found names that a stable version
would freeze: a margin list in an order nobody expects (`[top, left, bottom, right]`), lengths that carry a `Cm` suffix in
one place and not in another, two spellings for the same directive attribute, and result types whose constructors make every
new property a breaking change. After 1.0 each fix would need a major version. Now it costs one edit, which `netpdf template
fix` makes.

## What Changes

- **BREAKING** Page lengths lose their suffix: `page.width`, `page.height`, `page.marginTop`, ... `page.marginsCm` becomes
  `page.margins`, in CSS order (top, right, bottom, left), or one number for all four.
- **BREAKING** One spelling per directive attribute: `left`, `top`, `width`, `height`, `padding`, `path`; `:::spacer` takes `height`.
- An old name fails with the new one in the message, and `template fix` replaces it (and reorders the margins).
- `:::paragraph` takes the text properties of the styles: `fontName`, `color`, `spaceBefore`, `spaceAfter`, `lineHeight`, `hyphenate`.
- The body of `:::image` is its caption, as inline Markdown.
- Level-6 headings, with `styles.h6`.
- An unknown key lists the keys that exist, and common guesses (`title`, `language`, `theme.font`, `src`, `depth`) name the right one.
- An error in a directive says "parsing failed", as every other template error does.
- **BREAKING** Every public type is in the namespace `Net.Code.Pdf.Templating`.
- **BREAKING** Result types (reports, diagnostics, fixes, `ValidationResult`, `RenderedDocument`) are made by the library only:
  their constructors are internal. The reports' version constants become static properties (`JsonVersion`).
- `ValidationResult.Diagnostics` gives each error with its line and code.

## Capabilities

### Modified Capabilities

- `markdown-templates`: names, directive attributes, captions, heading levels.
- `document-generation`: the public API.

## Impact

Every template with `marginsCm`, a `Cm` key or a spacer needs an edit: run `netpdf template fix`. Callers change their
`using` lines. The rendered output stays the same. No new dependencies, no cost.

## Non-goals

Text beside images, floating figures, HTML comments and a styled divider: they can be added later without breaking anything.
