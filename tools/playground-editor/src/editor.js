// The CodeMirror 6 API the playground uses (Net.Code.Pdf.Playground/wwwroot/js/editors.js), bundled by build.mjs into
// one ES module. Add an export here when the playground needs more.
export { EditorState, StateEffect, StateField, Compartment } from "@codemirror/state";
export {
  EditorView, keymap, lineNumbers, highlightActiveLine, highlightActiveLineGutter, highlightSpecialChars,
  drawSelection, dropCursor, rectangularSelection, crosshairCursor, placeholder,
  Decoration, ViewPlugin, MatchDecorator,
} from "@codemirror/view";
export { defaultKeymap, history, historyKeymap } from "@codemirror/commands";
export { searchKeymap, highlightSelectionMatches } from "@codemirror/search";
export {
  autocompletion, completionKeymap, closeBrackets, closeBracketsKeymap, snippet, startCompletion,
} from "@codemirror/autocomplete";
export { linter, lintKeymap, lintGutter, forceLinting, setDiagnostics } from "@codemirror/lint";
export {
  syntaxHighlighting, indentOnInput, bracketMatching, foldKeymap, HighlightStyle, defaultHighlightStyle,
} from "@codemirror/language";
export { classHighlighter, tags } from "@lezer/highlight";
export { markdown, markdownLanguage } from "@codemirror/lang-markdown";
export { json } from "@codemirror/lang-json";
