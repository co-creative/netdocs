## Why

The Markdown already says what each piece of text is: a heading of level 2, a list item, a table header cell, an
image with alt text. The PDF throws that away: it is text at positions. Screen readers can't navigate it, text
extraction guesses the reading order, and public bodies increasingly require accessible documents (PDF/UA, the
European Accessibility Act). An agent or a tool reading the PDF back also gets a flat text stream.

Since the meaning is already in the source, writing it into the PDF costs authors nothing.

## What Changes

- **Tagged PDF:** with `tagged: true` in the front matter (or `RenderSettings.Tagged`, or `--tagged`), the writer
  adds a structure tree from the template's blocks: `H1`–`H6`, `P`, `L`/`LI`/`Lbl`/`LBody`, `BlockQuote`, `Code`,
  `Table`/`THead`/`TBody`/`TR`/`TH`/`TD` (header cells with `Scope`), `Figure` with `Alt` from the image's alt text,
  `Link` with its annotation, and marks the page header, footer and page numbers as artifacts. Content is marked with
  `MCID`s in reading order; the document gets `/MarkInfo`, `/Lang` (from `culture`, else `en`) and shows its title.
- **PDF/UA-1:** `accessibility: pdfua-1` (front matter, `RenderSettings.Accessibility`, `--accessibility pdfua-1`)
  implies `tagged: true` and adds the PDF/UA rules to validation: every font declared and embedded (no standard fonts,
  as for PDF/A), `documentTitle` set, headings don't skip levels; an image with empty alt text is decorative
  (an artifact) and gets a `DECORATIVE_IMAGE` warning so a reviewer sees it. It combines
  with `conformance: pdfa-2b|pdfa-3b`; the XMP gets the PDF/UA identification.
- **CI:** the conformance job validates a PDF/UA sample with veraPDF's PDF/UA-1 profile.

**CLI surface:** two new options on `template render`. **Template format:** two new optional keys; untagged output
is unchanged byte for byte. **Non-breaking.**

**Non-goals:** tagging PDFs made by split and merge; PDF/UA-2; Well-Tagged PDF; tagging SVG content inside a figure
(the figure is one `Figure`); making tagged output the default (a later decision once it is proven).

## Capabilities

### New Capabilities

- `tagged-pdf`: the structure tree, artifacts, PDF/UA-1 rules and their validation.

### Modified Capabilities

(none; `pdf-archiving` keeps its requirements, PDF/UA identification is added in the XMP by this capability)

## Impact

- `Net.Code.Pdf.Templating`: block roles carried to layout (alongside the source of `add-layout-report`, or on their
  own if it is not applied yet), `Rendering/Pdf/Structure/` (structure tree, parent tree, `MCID` marking in content
  streams), artifacts in `PdfPainter`, validation rules, XMP extension.
- `Net.Code.Pdf`: `--tagged`, `--accessibility`.
- CI: `conformance` job runs veraPDF `--flavour ua1` on a sample.
- Examples: a PDF/UA sample under `example/archiving/` (or a new `example/accessible/`), added to the site build.
- Docs: `template-format.md` (Accessibility), `CLI.md`, `library-usage.md`, `EXAMPLES.md`, release notes.
- No new dependencies. Tagged files are somewhat larger (structure tree).

## Order

Independent; easiest after `add-layout-report` (block kinds and source are carried to layout there).
