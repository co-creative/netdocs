# ADR 0001: Generic PDF Templating Pipeline

## Status
Accepted

## Context
`netpdf` already supports split/merge operations. We need templated PDF generation where users can render one or many documents from data, for scenarios like invoices, quotes, summaries, and reports.

Constraints:
- Managed .NET runtime only.
- Permissive-license dependencies.
- Keep CLI surface minimal.

## Decision
Adopt a generic document templating pipeline:
1. Markdown templates (`.md`, `.markdown`) are parsed into a `DocumentTemplateSpec`.
2. `DocumentTemplateSpec` is validated before rendering.
3. MigraDoc renders the document structure to PDF.
4. PDFsharp provides underlying PDF output and asset/font handling.
5. CLI commands:
   - `template render`
   - `template validate`

Batch behavior stays implicit in `template render`: data input is always a JSON array.

## Consequences
### Positive
- Generic document model with reusable block types.
- Invoices are supported as template content, not hardcoded domain behavior.
- Strong validation and deterministic rendering.
- One command path for single and multi-output rendering.

### Negative
- Directive syntax is custom and requires documentation discipline.
- Not an arbitrary low-level PDF drawing API.

## v1 Boundaries
Supported:
- Structural blocks: heading, paragraph, key-values, table, image, divider, spacer, page break
- Theme and page setup options
- Single and multi-output rendering from a JSON array

Not in v1:
- Visual template editor
- HTML-to-PDF pipeline
- Arbitrary PDF background/overlay composition
