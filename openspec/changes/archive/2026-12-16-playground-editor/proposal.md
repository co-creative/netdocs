## Why

The playground's template and data editors are plain text areas: no completion, no highlighting, and an error shows
only as a message under the preview. Authors have to know directive names, attributes, filters and field names by
heart, and find the line of an error themselves. The playground is where people learn the template format, so that
is where completion and inline errors help most.

## What Changes

- The two text areas become code editors (CodeMirror 6): Markdown with placeholder and directive highlighting for the
  template, JSON for the data.
- **Completion** (Ctrl+Space, and while typing) in the template editor:
  - front-matter keys and their values (`page.size`, `conformance`, `markdown.breaks`, `data:` types, ...);
  - directive names after `:::`, and each directive's attributes and their values;
  - field paths inside `{{ }}`, `rowsFrom` and conditions: from the template's `data:` declaration, else from the
    sample data, else the inferred shape; inside a data-driven table the item's fields first;
  - filter names after `|` and their arguments (common currency codes, date formats).
- **Inline diagnostics:** errors and warnings underlined at their line with the message on hover and in a list,
  updated as the user types; data errors (invalid JSON, a record that fails the `data:` declaration) in the data
  editor.
- **Snippets:** an Insert menu and snippet completions for a data-driven table, a static table, `:::if`, an image, a
  positioned paragraph, a spacer, a page break, a list, a code block, a link and a `data:` declaration.
- A **language service** in the library (internal for now) gives the playground its completions and diagnostics, so
  the same logic can later serve a VS Code extension.

**CLI surface:** none. **Template format:** unchanged.

**New dependency (playground only, not the library or the package):** CodeMirror 6 (MIT) with its Markdown and JSON
language packages (MIT), vendored as one prebuilt JavaScript bundle with their licence files; esbuild (MIT) only to
build that bundle. Nothing is loaded from a CDN.

**Non-goals:** a VS Code extension or language server (later; the service is built for it); a public language
service API; hover documentation for every key; formatting or automatic fixes; an outline view; mobile-specific
editing.

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `playground`: adds completion, inline diagnostics and snippets to the editors.

## Impact

- `Net.Code.Pdf.Templating`: an internal `TemplateLanguageService` (completions at an offset, diagnostics with
  lines), visible to the playground and the tests. It uses the parser, `template-diagnostics`' warnings and
  `template-data-schema`'s shapes; it works without them, with fewer features.
- `Net.Code.Pdf.Playground`: editors in `App.razor` and `wwwroot/js`, JS interop for completion and diagnostics, the
  vendored bundle in `wwwroot/lib/codemirror` with licences, `tools/playground-editor/` (pinned `package.json` and
  lock file, build script) to rebuild it.
- Site build size grows by the bundle (about 610 KB minified, less compressed).
- Docs: the playground page text, release notes.

## Order

Apply in this order: `markdown-line-layout`, `template-diagnostics`, `template-data-schema`, `playground-editor`.
Each later change builds on the earlier ones (blank-line counts, warnings and suggestions, data shapes).
