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
