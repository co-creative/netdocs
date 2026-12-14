## Why

Documents that are archived (invoices at posting, signed-off reports) are best kept as PDF/A, and PDF/A-3 lets a
document carry the machine-readable data it was generated from (an XML or JSON file, a CSV) inside the PDF. The
renderer can't produce either today. Both are generic: what is attached, and why, is the caller's business (a UBL
invoice, a Factur-X/ZUGFeRD CII file, a data export).

Depends on `pdfpig-layout-engine` (embedded fonts, deterministic output) and `document-generation-api` (render
settings).

## What Changes

- Render settings (and front matter) select a conformance level: none (default), PDF/A-2b or PDF/A-3b. A
  conformant render embeds every font, adds an sRGB output intent and XMP metadata, and fails validation when the
  document can't conform (for example a standard, non-embedded font).
- With PDF/A-3b, callers can attach files: name, content (bytes or stream), MIME type, an optional description,
  modification date and the relationship to the document (`Source`, `Data`, `Alternative`, `Supplement`,
  `Unspecified`). Attachments are listed in the document's attachment list and associated with the document.
- Callers can add their own XMP metadata (for example an extension schema that a profile such as Factur-X
  requires); the library merges it with its own.
- Output stays byte-deterministic with attachments and conformance.
- CLI: `template render --conformance pdfa-2b|pdfa-3b` (attachments are library-only). Not breaking.

## Non-goals

- Built-in Factur-X, ZUGFeRD, XRechnung or Peppol support: no knowledge of invoice formats or their profiles;
  applications build them with attachments and custom XMP.
- PDF/A level "a" (tagged, accessible PDF) and PDF/UA; PDF/A-1 (no transparency, no attachments).
- Validating the attached files' content.

## Capabilities

### New Capabilities

- `pdf-archiving`: PDF/A-2b/3b conformance, file attachments with their relationship, custom XMP metadata.

### Modified Capabilities

(none: `pdf-rendering` and `document-generation` from the earlier changes are used, not changed)

## Impact

- Code: conformance and attachment settings; an attachment writer on top of PdfPig's output; validator rules for
  conformance; CLI option.
- CI: a conformance check of rendered samples with veraPDF (the reference PDF/A validator, run as a CI-only Docker
  tool, not a dependency).
- Docs: `library-usage.md` (archiving and attachments, with a UBL invoice as the example).
