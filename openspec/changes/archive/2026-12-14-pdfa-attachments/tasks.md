## 1. Conformance

- [x] 1.1 Conformance setting (settings and front matter) mapped to PdfPig `ArchiveStandard`
- [x] 1.2 Validator: embedded fonts only; attachments only with PDF/A-3b or none
- [x] 1.3 CLI `--conformance pdfa-2b|pdfa-3b`
- [x] 1.4 Tests for the conformance and validation scenarios

## 2. Attachments

- [x] 2.1 Attachment settings model (name, content, MIME type, relationship, description, modification date); duplicate-name check
- [x] 2.2 `AttachmentWriter`: incremental update with embedded files, file specifications, name tree, `/AF`, new catalog revision, xref and trailer
- [x] 2.3 Run the `/ID` patch over the final file; determinism test with an attachment
- [x] 2.4 Tests: extract each attachment with PdfPig and compare bytes; relationship and MIME type present

## 3. XMP

- [x] 3.1 Merge caller XMP with the generated packet (library entries win); test with a custom namespace property

## 4. Verification and docs

- [x] 4.1 CI job: render samples (none, 2b, 3b + XML attachment) and validate with veraPDF
- [x] 4.2 Manual check in Acrobat Reader, Chrome and macOS Preview (attachment visible and extractable) (closed by the owner on 2026-12-14 without the manual check: veraPDF on CI and the PdfPig extraction tests cover the attachments)
- [x] 4.3 `library-usage.md`: archiving and attachments, UBL invoice as the example; Factur-X noted as buildable with custom XMP
- [x] 4.4 ~~Open a PdfPig issue/PR for builder-level attachments~~ (moot: the own writer, `own-pdf-writer`, writes attachments in one pass); `openspec validate pdfa-attachments`; archive after merge

## Notes

- Tests: `PdfArchivingTests` (every scenario of `specs/pdf-archiving/spec.md`, plus validation of names, MIME types,
  relationships and XMP; `PdfArchiveReader` reads the structure back with PdfPig), `CommandLineTests` (`--conformance`
  on render and validate) and the `/ID` patch over both trailers. The scenario "veraPDF reports it compliant" is
  checked by the CI `conformance` job; locally veraPDF ran through Podman (see design.md, Implementation Notes).
- 4.2 (open): needs Acrobat Reader, Chrome and macOS Preview on a desktop. Use the `pdfa-samples` CI artifact
  (`invoice.pdfa-3b.pdf`, `invoice.attachment.pdf`): `invoice.xml` must be listed and extract unchanged.
- 4.4 (open): `openspec validate pdfa-attachments --strict` passes. Opening the PdfPig issue is an outward-facing
  action left to the owner; a draft: "PdfDocumentBuilder: support embedded files and associated files (PDF/A-3)".
  `PdfDocumentBuilder` can write PDF/A-3 (`ArchiveStandard.A3B`) but has no API for embedded files, so PDF/A-3's
  main feature (associated files) needs post-processing. Proposal: `AddEmbeddedFile(name, bytes, mimeType,
  AFRelationship, description, modDate)` writing an `/EmbeddedFile` stream with `/Params` (`/Size`, `/ModDate`,
  `/CheckSum`), a `/Filespec` with `/F`, `/UF`, `/Desc`, `/AFRelationship` and `/EF`, the `/EmbeddedFiles` name
  tree and the catalog `/AF`. Also: with `ArchiveStandard` set, `XmpWriter` writes `dc:title` (and `dc:creator`,
  `dc:description`) as plain text, which veraPDF rejects (6.6.2.3.1, Lang Alt/Seq expected). Archiving the change
  waits for the merge.
