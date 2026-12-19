## 1. Roles

- [x] 1.1 `StructureRole` on layout blocks (headings by level, list parts, quote, code, table parts, figure, link); tests

## 2. Writer

- [x] 2.1 Structure tree, parent tree, `MCID` marked content; elements spanning pages
- [x] 2.2 Artifacts: header, footer, page numbers, repeated table headers, decorative shapes and images
- [x] 2.3 Catalog: `/MarkInfo`, `/Lang`, `DisplayDocTitle`; untagged bytes unchanged (test)

## 3. PDF/UA-1

- [x] 3.1 `accessibility` key, settings and CLI option; validation rules (fonts, title, heading levels) and `DECORATIVE_IMAGE`
- [x] 3.2 XMP `pdfuaid:part`; combination with PDF/A
- [x] 3.3 PDF/UA sample; CI veraPDF `--flavour ua1`; site build and `EXAMPLES.md`

## 4. Docs

- [x] 4.1 `template-format.md` (Accessibility), `CLI.md`, `library-usage.md`, release notes
