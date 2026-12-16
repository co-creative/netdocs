## 1. Language service (library, internal)

- [x] 1.1 `TemplateLanguageService.Diagnose`: parse errors and warnings with lines; data JSON errors; record checks against `data:` mapped to data lines
- [x] 1.2 Completion context detection on half-typed text (front matter, directive line, `{{ }}`, filter, filter argument, `rowsFrom`/`condition` values); tests
- [x] 1.3 Completions: front-matter keys and values, directives and attributes, paths (declared, sample data, inferred; row fields first), filters and arguments; tests
- [x] 1.4 Snippet catalogue (one definition for the menu and completion); tests that every snippet, filled with its defaults, parses
- [x] 1.5 A bare `:::` closing an open directive: no completions while typing, the directive names on request (Ctrl+Space, `context.explicit` passed to `Complete`); tests

## 2. Editor bundle

- [x] 2.1 `tools/playground-editor/`: pinned `package.json` and lock file (CodeMirror 6, lang-markdown, lang-json, esbuild), `build.sh`, README; check every licence is MIT
- [x] 2.2 Build `wwwroot/lib/codemirror/editor.js` and `LICENSES.txt`; commit; test for the files and the versions

## 3. Playground

- [x] 3.1 Replace the text areas with the editors (template: Markdown with placeholder and directive highlighting; data: JSON); keep share links, samples, render and download working
- [x] 3.2 Completion and lint sources calling the service through `[JSInvokable]` methods
- [x] 3.3 Insert menu with the snippets
- [x] 3.4 Check in the browser: completion in each context, markers and messages, snippets with Tab stops, offline after load, keyboard only
- [x] 3.5 `PlaygroundTests` still pass; docs (playground page, release notes)
