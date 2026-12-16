## Context

The playground is a Blazor WebAssembly app (`Net.Code.Pdf.Playground`): two `<textarea>`s bound in `App.razor`, a
debounced render through `PlaygroundRenderer`, a small `wwwroot/js/playground.js` for downloads and links, styled by
the site's CSS. The library runs in the same process (WebAssembly), so the editor can ask it directly. The template
parser reports errors with a line; `template-diagnostics` adds warnings and suggestions, `template-data-schema` adds
declared and inferred data shapes.

## Goals / Non-Goals

**Goals:** completion, inline diagnostics and snippets in the playground; the logic in the library, testable in C#;
no CDN; licences shipped.

**Non-Goals:** VS Code, public API, hover docs, formatting, outline.

## Decisions

### Editor: CodeMirror 6

CodeMirror 6 (MIT): modular, small, accessible, with completion, lint and snippet support built in, and
`@codemirror/lang-markdown` and `@codemirror/lang-json`. Alternatives: Monaco (MIT, several MB, web workers, heavy
for a static site); a textarea with an overlay (completion and markers would be ours to build). A small extension
highlights `{{ … }}` and `:::` lines on top of the Markdown mode.

Packaging: `tools/playground-editor/` holds `package.json` with exact versions, the lock file and `build.sh`, which
runs esbuild to write one ES module, `wwwroot/lib/codemirror/editor.js`, and collects each package's licence into
`wwwroot/lib/codemirror/LICENSES.txt`. The bundle is committed, so the .NET build, CI and the site build need no
Node. A test checks that the bundle and the licence file exist and that the bundle's recorded package versions match
`package.json`.

### Language service: in the library, internal

`TemplateLanguageService` (internal, `InternalsVisibleTo` the playground and the tests):

```csharp
IReadOnlyList<Diagnostic> Diagnose(string template, string? data);          // line, severity, code, message
IReadOnlyList<Completion> Complete(string template, int offset, string? data); // label, kind, detail, insert text, replace range
```

Kept internal: the public API is versioned, and a second consumer (a VS Code extension) should shape it before it
is published. The playground calls it through `[JSInvokable]` methods. Blazor WebAssembly runs .NET on the browser's UI thread,
so a call blocks typing while it runs: completion works on local text and the last good parse (cheap), and diagnosis
runs only after the same debounce as the render, not on every key.

### Completion context

Found from the text around the offset, without requiring the template to parse (it is being typed):
- inside the front matter: the section path from indentation, then key or value;
- a body line starting with `:::`: directive name, or attribute names and values on that line; a bare `:::` under
  a directive that is still open is its closing line, so while typing it offers nothing and Enter ends the line; on
  request (Ctrl+Space, `context.explicit`) it offers the directive names;
- inside an unclosed `{{`: a path (segments split at `.`), or after `|` a filter, or after `filter:` its argument;
- in `rowsFrom=` or `condition=` values: a path.

For paths the service parses what it can (the front matter for `data:`; the last version of the template that parsed
for the table around the cursor) and falls back to the sample data's first record (a `JsonElement` walk) and then to
the inferred shape. Filter arguments: a fixed list of common ISO 4217 codes and a few date formats.

### Diagnostics

Errors carry a line today; they mark the whole line. Warnings come with their line from `template-diagnostics`.
Data: `JsonDocument` parse errors give a line; record checks against `data:` give a path, mapped to the line of
that field in the data text where it can be found, else line 1. Diagnosis runs after the same debounce as the
render (both from one parse where possible).

### Snippets

Defined once in the service (name, description, text with `${1:placeholder}` stops), so the Insert menu and the
completion list show the same set; CodeMirror's snippet support handles the Tab stops.

## Risks / Trade-offs

- [A JavaScript build step in a .NET repository] → Only to refresh the vendored bundle; documented in
  `tools/playground-editor/README.md`; the bundle's versions are checked by a test.
- [Completion on text that doesn't parse] → Context from local text, shapes from the last good parse; tests cover
  half-typed templates.
- [A long parse blocks the editor] → Diagnosis after the debounce only; completion never parses the whole template.
- [Bundle size on the site] → About 610 KB minified (lang-markdown brings the HTML, CSS and JavaScript languages for
  embedded code); loaded only by the playground page.

## Migration Plan

Additive to the playground. Share links keep their format; the editors read and write the same text.

## Open Questions

- None.
