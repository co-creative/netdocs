// Net.Code.Pdf playground: the template and data editors (CodeMirror 6, vendored in ../lib/codemirror, see
// tools/playground-editor). Completion and diagnostics come from the library's language service in .NET, through the
// [JSInvokable] methods of EditorBridge: Complete on request and while typing, Diagnose after a pause in typing.
import {
  EditorState, EditorView, keymap, lineNumbers, highlightActiveLine, highlightActiveLineGutter, highlightSpecialChars,
  drawSelection, Decoration, ViewPlugin, defaultKeymap, history, historyKeymap, searchKeymap, highlightSelectionMatches,
  autocompletion, completionKeymap, closeBrackets, closeBracketsKeymap, snippet, startCompletion, linter, lintKeymap,
  lintGutter, setDiagnostics, syntaxHighlighting, indentOnInput, bracketMatching, classHighlighter, markdown,
  markdownLanguage, json,
} from "../lib/codemirror/editor.js";

// The render waits as long after the last key (App.razor), so markers and preview change together.
const lintDelay = 400;

let bridge = null;
let template = null;
let data = null;
let setting = false;
let diagnosis = { key: null, result: null };
let cursorListener = null;
const shown = { template: [], data: [] };

// ---- editor look: the site's colours (CSS variables), so the light/dark switch needs no script ----

const theme = EditorView.theme({
  "&": {
    color: "var(--text)", backgroundColor: "var(--panel)", border: "1px solid var(--line)", borderRadius: "8px",
    fontSize: ".84rem", height: "100%",
  },
  "&.cm-focused": { outline: "none", borderColor: "var(--accent)" },
  ".cm-scroller": { fontFamily: "var(--mono)", lineHeight: "1.55", fontVariantLigatures: "none" },
  ".cm-content": { caretColor: "var(--accent)", padding: ".55rem 0" },
  ".cm-cursor, .cm-dropCursor": { borderLeftColor: "var(--accent)" },
  ".cm-gutters": { backgroundColor: "transparent", color: "var(--muted)", border: "none", borderRadius: "8px 0 0 8px" },
  ".cm-activeLine, .cm-activeLineGutter": { backgroundColor: "color-mix(in srgb, var(--accent) 7%, transparent)" },
  "&.cm-focused > .cm-scroller > .cm-selectionLayer .cm-selectionBackground, .cm-selectionBackground, ::selection": {
    backgroundColor: "color-mix(in srgb, var(--accent) 28%, transparent)",
  },
  ".cm-tooltip": { backgroundColor: "var(--panel)", color: "var(--text)", border: "1px solid var(--line-strong)", borderRadius: "6px" },
  ".cm-tooltip-autocomplete > ul > li[aria-selected]": { backgroundColor: "var(--accent)", color: "var(--accent-ink)" },
  ".cm-completionDetail": { color: "var(--muted)", fontStyle: "normal", marginLeft: "1em" },
  ".cm-snippetField": { backgroundColor: "color-mix(in srgb, var(--accent) 18%, transparent)" },
  ".cm-panels": { backgroundColor: "var(--panel)", color: "var(--text)" },
});

// Placeholders, directive lines and the front matter, on top of the Markdown highlighting.
const placeholderMark = Decoration.mark({ class: "np-placeholder" });
const directiveMark = Decoration.mark({ class: "np-directive" });
const frontMatterLine = Decoration.line({ class: "np-front-matter" });
const keyMark = Decoration.mark({ class: "np-key" });

function templateDecorations(view) {
  const doc = view.state.doc;
  let frontMatterEnd = 0;
  if (doc.lines > 1 && doc.line(1).text === "---") {
    for (let n = 2; n <= doc.lines; n++) {
      if (doc.line(n).text === "---") { frontMatterEnd = n; break; }
    }
    if (!frontMatterEnd) frontMatterEnd = doc.lines;
  }

  const ranges = [];
  for (const { from, to } of view.visibleRanges) {
    for (let pos = from; pos <= to;) {
      const line = doc.lineAt(pos);
      if (line.number <= frontMatterEnd) {
        ranges.push(frontMatterLine.range(line.from));
        const key = /^\s*([^\s:#][^:]*):/.exec(line.text);
        if (key && line.number > 1) ranges.push(keyMark.range(line.from + key[0].indexOf(key[1]), line.from + key[0].length - 1));
      } else if (line.text.startsWith(":::")) {
        ranges.push(directiveMark.range(line.from, line.to));
      }
      for (const match of line.text.matchAll(/\{\{.*?\}\}/g)) {
        ranges.push(placeholderMark.range(line.from + match.index, line.from + match.index + match[0].length));
      }
      pos = line.to + 1;
    }
  }
  return Decoration.set(ranges, true);
}

const templateHighlights = ViewPlugin.fromClass(class {
  constructor(view) { this.decorations = templateDecorations(view); }
  update(update) {
    if (update.docChanged || update.viewportChanged) this.decorations = templateDecorations(update.view);
  }
}, { decorations: plugin => plugin.decorations });

// ---- completion ----

const completionTypes = {
  key: "property", value: "enum", directive: "keyword", attribute: "property", field: "variable",
  filter: "function", argument: "constant", snippet: "text",
};

async function complete(context) {
  if (!bridge) return null;
  const items = JSON.parse(await bridge.invokeMethodAsync(
    "Complete", context.state.doc.toString(), context.pos, data ? data.state.doc.toString() : "", context.explicit));
  // Snippets only on request (Ctrl+Space), so typing a word at the start of a line never inserts a block.
  const options = items.filter(item => context.explicit || !item.snippet);
  if (options.length === 0) return null;

  return {
    from: options[0].from,
    to: context.pos,
    validFor: /^[\w-]*$/,
    options: options.map((item, index) => ({
      label: item.label,
      detail: item.detail ?? undefined,
      type: completionTypes[item.kind] ?? "text",
      boost: Math.max(-99, 99 - index),
      apply: item.snippet ? snippet(item.insert) : applyAndContinue(item.insert),
    })),
  };
}

// Inserts the text; after "name=", "key: " or a directive name, asks for the next completion right away.
function applyAndContinue(text) {
  return (view, completion, from, to) => {
    view.dispatch({ changes: { from, to, insert: text }, selection: { anchor: from + text.length }, userEvent: "input.complete" });
    if (/[=: ]$/.test(text)) setTimeout(() => startCompletion(view));
  };
}

// ---- diagnostics: one Diagnose for both editors, shown as markers and in the list under the editors ----

function diagnosisKey() {
  return template.state.doc.toString() + "\u0000" + data.state.doc.toString();
}

function diagnose() {
  const templateText = template.state.doc.toString();
  const dataText = data.state.doc.toString();
  const key = templateText + "\u0000" + dataText;
  if (diagnosis.key !== key) {
    diagnosis = { key, result: bridge.invokeMethodAsync("Diagnose", templateText, dataText).then(JSON.parse) };
  }
  return diagnosis.result;
}

// A diagnostic's range (1-based line and UTF-16 column, end exclusive) as offsets in the editor; the whole line
// without one.
function offsets(doc, item) {
  const lineAt = number => doc.line(Math.min(Math.max(number, 1), doc.lines));
  if (!item.range) {
    const line = lineAt(item.line);
    return { from: line.from, to: line.to };
  }
  const position = (number, column) => {
    const line = lineAt(number);
    return Math.min(line.from + Math.max(column, 1) - 1, line.to);
  };
  const from = position(item.range.line, item.range.column);
  return { from, to: Math.max(from, position(item.range.endLine, item.range.endColumn)) };
}

// A fix's edits as one change, from positions in the text the diagnosis was made on; nothing when that text has
// changed since (the markers are about to be replaced).
function fixAction(fix, diagnosedText) {
  return {
    name: fix.title,
    apply(view) {
      const doc = view.state.doc;
      if (doc.toString() !== diagnosedText) return;
      const changes = fix.edits.map(edit => {
        const { from, to } = offsets(doc, { range: edit });
        return { from, to, insert: edit.newText };
      });
      view.dispatch({ changes, userEvent: "input.fix" });
      view.focus();
    },
  };
}

function toMarkers(view, diagnostics) {
  const doc = view.state.doc;
  const text = doc.toString();
  return diagnostics.map(item => {
    const { from, to } = offsets(doc, item);
    const marker = { from, to, severity: item.severity, source: item.code, message: item.message };
    if (item.fixes && item.fixes.length) marker.actions = item.fixes.map(fix => fixAction(fix, text));
    return marker;
  });
}

function lintSource(target) {
  return async view => {
    if (!bridge || !template || !data) return [];
    const key = diagnosisKey();
    const all = await diagnose();
    const own = all.filter(item => item.target === target);
    shown[target] = own;
    // The data is checked against the template's data declaration: a template change updates the data's markers too.
    if (target === "template" && key === diagnosisKey()) {
      shown.data = all.filter(item => item.target === "data");
      data.dispatch(setDiagnostics(data.state, toMarkers(data, shown.data)));
    }
    showList();
    return toMarkers(view, own);
  };
}

function showList() {
  const list = document.getElementById("diagnostics");
  if (!list) return;
  list.replaceChildren(...["template", "data"].flatMap(target => shown[target].map(item => {
    const button = document.createElement("button");
    button.type = "button";
    button.className = item.severity;
    button.textContent = `${target === "template" ? "Template" : "Data"} line ${item.line}: ${item.message}`;
    button.title = item.code;
    button.addEventListener("click", () => goTo(target === "template" ? template : data, item.line));
    const entry = document.createElement("li");
    entry.append(button);
    return entry;
  })));
  list.hidden = list.childElementCount === 0;
}

function goTo(view, number) {
  const line = view.state.doc.line(Math.min(Math.max(number, 1), view.state.doc.lines));
  view.dispatch({ selection: { anchor: line.from }, scrollIntoView: true });
  view.focus();
}

// ---- the editors ----

function editor(parent, text, labelledBy, extensions) {
  return new EditorView({
    parent,
    state: EditorState.create({
      doc: text,
      extensions: [
        lineNumbers(), highlightActiveLineGutter(), highlightSpecialChars(), history(), drawSelection(),
        indentOnInput(), syntaxHighlighting(classHighlighter), bracketMatching(), closeBrackets(),
        highlightActiveLine(), highlightSelectionMatches(), lintGutter(), EditorView.lineWrapping, theme,
        // Tab is left to the browser (and to snippet fields), so the keyboard can always leave the editor.
        keymap.of([...closeBracketsKeymap, ...defaultKeymap, ...searchKeymap, ...historyKeymap, ...completionKeymap, ...lintKeymap]),
        EditorView.contentAttributes.of({ "aria-labelledby": labelledBy }),
        EditorView.updateListener.of(update => {
          if (update.docChanged && !setting && bridge) {
            bridge.invokeMethodAsync("TextChanged", template.state.doc.toString(), data.state.doc.toString());
          }
        }),
        ...extensions,
      ],
    }),
  });
}

/** Creates both editors in their hosts, with the text .NET has (a sample or a share link). */
export function create(dotnet, templateText, dataText) {
  bridge = dotnet;
  template?.destroy();
  data?.destroy();
  template = editor(document.getElementById("template-editor"), templateText, "template-label", [
    markdown({ base: markdownLanguage }),
    // The cursor's line, for the preview to highlight what that line produced (preview.js).
    EditorView.updateListener.of(update => {
      if ((update.selectionSet || update.docChanged) && cursorListener) {
        cursorListener(update.state.doc.lineAt(update.state.selection.main.head).number);
      }
    }),
    templateHighlights,
    autocompletion({ override: [complete], icons: true }),
    linter(lintSource("template"), { delay: lintDelay }),
  ]);
  data = editor(document.getElementById("data-editor"), dataText, "data-label", [
    json(),
    linter(lintSource("data"), { delay: lintDelay }),
  ]);
}

/** Replaces the text of both editors (a sample was picked) without reporting it back as an edit. */
export function setText(templateText, dataText) {
  setting = true;
  try {
    for (const [view, text] of [[template, templateText], [data, dataText]]) {
      if (view && view.state.doc.toString() !== text) {
        view.dispatch({ changes: { from: 0, to: view.state.doc.length, insert: text }, selection: { anchor: 0 } });
      }
    }
  } finally {
    setting = false;
  }
}

/** Inserts a snippet (Insert menu) at the template cursor; Tab then moves through its fields. */
export function insertSnippet(text) {
  if (!template) return;
  const { from, to } = template.state.selection.main;
  snippet(text)(template, null, from, to);
  template.focus();
}

/** Calls back with the template cursor's line (1-based) whenever the cursor moves or the text changes. */
export function onCursorLine(callback) {
  cursorListener = callback;
}

/** The text of template line `number` (1-based), or null past the end. */
export function lineText(number) {
  if (!template || number < 1 || number > template.state.doc.lines) return null;
  return template.state.doc.line(number).text;
}

/**
 * Moves the template editor to what a click on the preview found: line `number` (the block's first line) or, when
 * `path` is a data path, the first line of the block from there that has a placeholder ending in the path's last name
 * (a table row's `{{ description }}` for `items[2].description`), with the cursor on that placeholder.
 */
export function revealSource(number, path) {
  if (!template) return;
  const doc = template.state.doc;
  const start = doc.line(Math.min(Math.max(number, 1), doc.lines));
  let anchor = start.from;
  const name = path ? path.replace(/\[\d*\]/g, "").split(".").pop() : null;
  if (name) {
    const escaped = name.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
    const pattern = new RegExp(`\\{\\{\\s*(?:[\\w$\\[\\]]+\\.)*${escaped}(?![\\w$])`);
    let fence = false;
    for (let n = start.number; n <= Math.min(doc.lines, start.number + 400); n++) {
      const text = doc.line(n).text;
      if (/^\s*(```|~~~)/.test(text)) fence = !fence;
      if (n > start.number && !fence && text.trim() === "") break;
      const match = pattern.exec(text);
      if (match) {
        anchor = doc.line(n).from + match.index;
        break;
      }
    }
  }
  template.dispatch({ selection: { anchor }, scrollIntoView: true });
  template.focus();
}

/** Moves the template editor to line `number` (the events and checks panel). */
export function revealLine(number) {
  if (template) goTo(template, number);
}

export function dispose() {
  template?.destroy();
  data?.destroy();
  template = data = bridge = cursorListener = null;
}
