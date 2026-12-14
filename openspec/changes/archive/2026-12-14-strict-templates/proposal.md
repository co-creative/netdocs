## Why

The 2026-12 review left owner decisions open. The owner chose (2026-12-14): breaking changes are acceptable;
templates are strict (a condition on a missing field is an error); where usability and security pull apart, pick
the option that is both; keep headings with the paragraph that follows.

## What Changes

- **Public API trimmed (breaking):** the CLI batch layer and parser models become internal
  (`TemplateRenderService`, `ITemplateRenderService`, `RenderOptions`, `ITemplateFileSystem`/`TemplateFileSystem`,
  `IDocumentTemplateRenderer`, `Document*Spec` and anything else the `DocumentTemplate` API doesn't need). The
  batch layer reports `DocumentTemplateException` instead of converting it.
- **Strict conditions, usable data:** `::: if` on a missing field stays an error; arrays are allowed in conditions
  (non-empty is true) so "if items" needs no extra flag; `default` applies to null, missing and empty strings.
- **Literal braces:** `\{{` and `\}}` write `{{` and `}}`.
- **Asset confinement:** image paths that come from record data resolve inside the asset root (template directory
  by default); the CLI adds `--assets <dir>` to choose the root. Paths written in the template itself stay as today.
  `data:` URIs are unaffected. Usable (one option) and safe by default.
- **Case-insensitive duplicate outputs on every OS (kept, documented):** outputs stay portable to Windows and macOS
  and can't overwrite each other on a case-insensitive file system.
- **Keep with next:** a heading moves to the next page when the first line of the following block doesn't fit
  after it.
- **Smaller fixes:** template-level validation runs once per template, not per record; `RenderSettings` holds XMP
  immutably; merge accepts inputs starting with `-` after `--`; Ctrl+C always cleans up temporary files; the fiscal
  example's signature no longer overlaps the paragraph below; a conformance sample with a font that forbids
  subsetting (whole-font embedding) runs through veraPDF.

## Non-goals

- Manual viewer checks (Acrobat, Preview) and the owner's look sign-off stay with the owner.
