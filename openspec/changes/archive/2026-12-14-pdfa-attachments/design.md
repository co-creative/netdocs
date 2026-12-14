> Superseded in part: the PdfPig writer described here was replaced by the library's own PDF writer
> (change `own-pdf-writer`, archived). The requirements in `specs/` still hold.

## Context

See proposal.md. The PdfPig 0.1.16 writer supports `ArchiveStandard` (A1A/A1B/A2A/A2B/A3A/A3B: output intent and
XMP identification), a settable `DocumentInformation` and an `XmpMetadata` property, but has no API for embedded
files or the document-level `/AF` (associated files) array. A spike on 2026-11-17 confirmed that A3B output
contains the output intent and `pdfaid:part 3`.

## Goals / Non-Goals

**Goals:** PDF/A-2b/3b that passes veraPDF; generic attachments; deterministic bytes.
**Non-Goals:** see proposal; no general PDF editing API.

## Decisions

### D1. Conformance via PdfPig's `ArchiveStandard`
Map none/pdfa-2b/pdfa-3b to `PdfAStandard.None/A2B/A3B`. Before painting, the validator checks that every resolved
font is an embedded TrueType font (standard fonts fail) and that attachments are only combined with 3b or none.

### D2. Attachments as an incremental update written by us
After PdfPig builds the document, an `AttachmentWriter` appends one incremental update containing, per
attachment, an `/EmbeddedFile` stream (Flate-compressed, `/Subtype` MIME as a PDF name, `/Params` with `/Size`,
`/ModDate`, `/CheckSum` MD5), a file specification (`/F`, `/UF`, `/Desc`, `/AFRelationship`, `/EF`), plus a new
catalog object revision with `/Names /EmbeddedFiles` (name tree sorted by file name) and `/AF`. The update gets its
own cross-reference section and a trailer with `/Prev`, `/Root` and the same `/ID`. Incremental updates are allowed
by PDF/A. Objects are written with PdfPig's token writer to stay byte-compatible with its serialisation.
- *Alternatives:* contribute attachment support to PdfPig's builder (preferred long term; we'll open an issue/PR
  and switch when released); rewrite the whole file ourselves (more code, no gain).

### D3. Custom XMP
The caller's XMP (`XDocument`) is merged with the generated packet with PdfPig's `XmpWriter.MergeXmpXdocuments`;
library entries win on conflict. The merged packet is set on the builder before `Build()`.

### D4. Determinism
Attachment order = order supplied; name tree sorted ordinally; dates from settings (fixed default); the `/ID`
patch from `pdfpig-layout-engine` runs last over the complete file (base document plus update).

### D5. Verification
CI renders the samples (no conformance, 2b, 3b with an XML attachment) and runs veraPDF (`verapdf/cli` Docker image)
on them; a failing profile fails the build. Unit tests extract attachments with PdfPig and compare bytes.

## Risks / Trade-offs

- [Our update writer produces a subtly invalid structure] → veraPDF in CI, plus opening the samples in Acrobat
  Reader, Chrome/pdf.js and macOS Preview during review.
- [PdfPig changes its serialisation in a later version] → pinned version; the real-render and veraPDF checks catch
  it on upgrade.
- [veraPDF in CI adds a Docker pull to the build] → only in the conformance job, cached image.

## Migration Plan

Additive; default output unchanged (no conformance, no attachments).

## Implementation Notes

Decisions taken while implementing (2026-11-18), consistent with D1-D5:

- **API.** `RenderSettings.Conformance` (`PdfConformance?`: `None`, `PdfA2B`, `PdfA3B`; `null` keeps the template's
  front matter `conformance: none|pdfa-2b|pdfa-3b`), `RenderSettings.Attachments` (`IReadOnlyList<PdfAttachment>`)
  and `RenderSettings.XmpMetadata` (`XDocument?`). `PdfAttachment` is a sealed record (file name, `ReadOnlyMemory<byte>`
  content, MIME type; init-only relationship, description and modification date) with `FromStream`/`FromStreamAsync`.
  `PdfConformanceNames` parses and formats the names shared by front matter and CLI. `DocumentTemplate.Validate`
  takes optional `RenderSettings` to check them without rendering. CLI: `--conformance pdfa-2b|pdfa-3b|none` on
  `template render` and `template validate`.
- **D1, title.** PdfPig 0.1.16 writes `DocumentInformation.Title` into XMP as a plain `dc:title`, which veraPDF
  rejects (6.6.2.3.1: `dc:title` is a language alternative). With a conformance level the title goes into the
  document information dictionary through `CustomMetadata["Title"]`, and the library writes `dc:title` (`rdf:Alt`,
  `x-default`) itself, plus `xmp:CreateDate`, `xmp:ModifyDate` and `xmp:MetadataDate` equal to the creation date.
  Without a conformance level the output is byte-identical to before.
- **D1, validation.** Conformance needs the document's font family (`theme.fontName`) to be a declared TrueType
  font; the error names the standard font (Helvetica for `Arial`, or for no `theme.fontName`). A front matter
  `conformance` with a standard font fails parsing; a conformance level from settings fails before binding. All
  settings errors are reported together in one `DocumentTemplateException`.
- **Attachments.** File names are compared case-insensitively for the duplicate check (readers and file systems often
  ignore case) and may not contain `/`, `\` or control characters; MIME types are `type/subtype` without parameters
  (they become a PDF name). The default modification date is the document's creation date (deterministic).
  `/F` and `/UF` hold the same text string (literal for printable ASCII, UTF-16BE with BOM otherwise); the name tree
  is sorted by the encoded key bytes, `/AF` keeps the caller's order.
- **D2, writer.** The catalog is read back with PdfPig (`Structure.Catalog`, `Structure.Trailer`,
  `Structure.XrefOffset`) and rewritten with PdfPig's `TokenWriter`; the update's cross-reference section lists only
  the new and changed objects (no entry 0), the trailer has `/Size`, `/Root`, `/Info`, `/ID` and `/Prev`.
  PdfPig's `TokenWriter.WriteCrossReferenceTable` isn't used because it writes `/Size` as the number of entries
  (wrong for an update) and a random `/ID`.
- **D3.** `XmpWriter.MergeXmpXdocuments` is internal to PdfPig, so `XmpMetadataWriter` builds the extra packet
  passed as `PdfDocumentBuilder.XmpMetadata`: library entries first, then the caller's `rdf:Description`s without
  the properties the library or PdfPig write (`pdfaid:*`, `dc:title`, `dc:format`, `xmp:*Date`, `pdf:Producer`,
  `pdf:PDFVersion`; elements and attribute shorthand), with the caller's namespace declarations copied onto each
  description so its prefixes survive. PdfPig's own merge then drops anything it already has. Caller XMP needs a
  conformance level (only PDF/A has an XMP packet) and an `rdf:RDF` element; both are validated.
- **D4.** `DeterministicPdfId` follows the trailer chain along `/Prev` and writes the same content-derived
  identifier into every trailer (separate refactor commit). Embedded files are compressed with `ZLibStream`,
  deterministic for a given runtime.
- **D5.** CI job `conformance` (ubuntu): `dotnet run example/archiving/render-pdfa.cs` renders the samples (none,
  none with an attachment, PDF/A-2b, PDF/A-3b with the UBL invoice and a custom XMP property with its extension
  schema) and the CLI renders the fiscal certificate example with `--conformance pdfa-3b`; `verapdf/cli:v1.30.3`
  validates the PDF/A files (exit code 1 fails the job) and the samples are uploaded as the `pdfa-samples`
  artifact for the manual reader check. The plain samples aren't given to veraPDF (they don't claim PDF/A); their
  structure is checked by the unit tests. The image is pulled per run, not cached: the pull is a few seconds.
- **Verification so far.** veraPDF 1.30.3/1.30.4, run locally through Podman, reports all PDF/A samples compliant
  (invoice 2b and 3b with attachments and custom XMP; both fiscal certificates as 3b). `PdfArchivingTests` check the
  structure with PdfPig (XMP identification, output intent, embedded fonts, embedded files, `/AF`, relationship,
  MIME type, `/Params`, trailer IDs).
