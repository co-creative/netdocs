## 1. Conformance

- [ ] 1.1 Conformance setting (settings and front matter) mapped to PdfPig `ArchiveStandard`
- [ ] 1.2 Validator: embedded fonts only; attachments only with PDF/A-3b or none
- [ ] 1.3 CLI `--conformance pdfa-2b|pdfa-3b`
- [ ] 1.4 Tests for the conformance and validation scenarios

## 2. Attachments

- [ ] 2.1 Attachment settings model (name, content, MIME type, relationship, description, modification date); duplicate-name check
- [ ] 2.2 `AttachmentWriter`: incremental update with embedded files, file specifications, name tree, `/AF`, new catalog revision, xref and trailer
- [ ] 2.3 Run the `/ID` patch over the final file; determinism test with an attachment
- [ ] 2.4 Tests: extract each attachment with PdfPig and compare bytes; relationship and MIME type present

## 3. XMP

- [ ] 3.1 Merge caller XMP with the generated packet (library entries win); test with a custom namespace property

## 4. Verification and docs

- [ ] 4.1 CI job: render samples (none, 2b, 3b + XML attachment) and validate with veraPDF
- [ ] 4.2 Manual check in Acrobat Reader, Chrome and macOS Preview (attachment visible and extractable)
- [ ] 4.3 `library-usage.md`: archiving and attachments, UBL invoice as the example; Factur-X noted as buildable with custom XMP
- [ ] 4.4 Open a PdfPig issue/PR for builder-level attachments; `openspec validate pdfa-attachments`; archive after merge
