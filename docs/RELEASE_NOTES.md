# Release Notes

## 0.1.0-preview.3 (unreleased)

The first version published on nuget.org, under the MIT licence. Versions `0.1.0-preview.1` and `0.1.0-preview.2`
were only built as CI artifacts.

- `DocumentTemplate`: parse a Markdown template once (from a string, file or embedded resource) and render records
  from JSON or .NET objects to a `byte[]` or a `Stream`. See [library usage](templating/library-usage.md).
- Own layout engine and PDF writer, with no package dependencies: paragraphs, headings that stay with the next
  block, tables with repeated header rows, positioned blocks, images, dividers, page breaks, conditionals.
- Fonts: declared TrueType fonts embedded as subsets (any script the font covers, no character limit), or the PDF
  standard fonts Helvetica, Times and Courier. Fonts installed on the machine are never used.
- Images: PNG (all standard variants, transparency kept) and JPEG, from files, memory, embedded resources or `data:`
  URIs.
- Formatting filters `number`, `currency`, `percent`, `date` and `default`, with the template's `culture`.
- PDF/A-2b and PDF/A-3b, with file attachments and custom XMP; validated with veraPDF on CI.
- Byte-deterministic output: the same input gives the same bytes on every operating system.
- Strict validation: every error is a `DocumentTemplateException` naming the template, line and record.
