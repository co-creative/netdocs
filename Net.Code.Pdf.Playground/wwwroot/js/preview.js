// Net.Code.Pdf playground: the live preview. .NET sends the record's pages as SVG (one layout, the same the PDF
// paints) and only the pages that changed; this module puts them in the page in place, so the scroll position stays.
// Every <text> carries its template line (data-line) and the placeholder ranges with their data paths
// (data-segments: [[offset, length, "path"], ...]), which make clicks, hover and the editor's cursor line into
// source navigation. Comments are boxes drawn on a page; .NET keeps them (share link, review.json).
import { revealSource, revealLine, onCursorLine, lineText } from "./editors.js";

const svgNs = "http://www.w3.org/2000/svg";
const parser = new DOMParser();

let bridge = null;
let host = null;
let info = null;
let commenting = false;
let comments = [];
let cursorLine = 0;
let hovered = null;
let drag = null;

/** Wires the preview host (#pages) to `dotnet` (PreviewBridge) and to the template editor's cursor. */
export function init(dotnet) {
  bridge = dotnet;
  host = document.getElementById("pages");
  info = document.getElementById("source-info");
  host.addEventListener("click", onClick);
  host.addEventListener("pointermove", onPointerMove);
  host.addEventListener("pointerleave", () => setHover(null));
  host.addEventListener("pointerdown", onPointerDown);
  host.addEventListener("pointerup", onPointerUp);
  host.addEventListener("pointercancel", cancelDraft);
  document.addEventListener("keydown", event => {
    if (event.key === "Escape" && (drag || host.querySelector(".comment-form"))) {
      event.preventDefault();
      cancelDraft();
    }
  }, true);
  onCursorLine(line => {
    cursorLine = line;
    drawHighlight();
  });
}

/**
 * Shows `count` pages: `svgs[i]` replaces page `indexes[i]` (0-based), pages past `count` go, the others stay as
 * they are. `fontFaces` (CSS @font-face rules shared by every page) replaces the fonts' style when not null.
 */
export function update(count, indexes, svgs, fontFaces) {
  if (!host) return;
  if ((drag && (Number(drag.page.dataset.page) > count || indexes.includes(Number(drag.page.dataset.page) - 1))) ||
      [...host.querySelectorAll(".comment-form")].some(form => {
        const page = Number(form.closest(".page").dataset.page);
        return page > count || indexes.includes(page - 1);
      })) cancelDraft();
  if (fontFaces !== null && fontFaces !== undefined) {
    let style = document.getElementById("preview-fonts");
    if (!style) {
      style = Object.assign(document.createElement("style"), { id: "preview-fonts" });
      document.head.append(style);
    }
    style.textContent = fontFaces;
  }
  while (host.childElementCount > count) host.lastElementChild.remove();
  indexes.forEach((index, i) => {
    while (host.childElementCount <= index) {
      const page = document.createElement("div");
      page.className = "page";
      page.dataset.page = String(host.childElementCount + 1);
      host.append(page);
    }
    const page = host.children[index];
    const parsed = parser.parseFromString(svgs[i], "image/svg+xml").documentElement;
    if (parsed.namespaceURI !== svgNs) return;
    const sheet = document.importNode(parsed, true);
    sheet.classList.add("sheet");
    sheet.setAttribute("role", "img");
    sheet.setAttribute("aria-label", `Page ${index + 1}`);
    const overlay = document.createElementNS(svgNs, "svg");
    overlay.setAttribute("class", "overlay");
    overlay.setAttribute("viewBox", sheet.getAttribute("viewBox"));
    overlay.setAttribute("aria-hidden", "true");
    for (const layer of ["highlight", "focus", "comments", "hover", "draft"]) {
      const group = document.createElementNS(svgNs, "g");
      group.setAttribute("class", layer);
      overlay.append(group);
    }
    page.replaceChildren(sheet, overlay);
  });
  hovered = null;
  for (const page of host.children) layer(page, "hover")?.replaceChildren();
  host.classList.remove("stale");
  drawHighlight();
  drawComments();
}

/** Dims the pages while the text doesn't render (they stay, with their scroll position). */
export function setStale(stale) {
  host?.classList.toggle("stale", stale);
}

/** Turns drawing comment boxes on or off. */
export function setCommenting(on) {
  commenting = on;
  host?.classList.toggle("commenting", on);
  if (!on) cancelDraft();
}

/** The pinned comments (the JSON array .NET keeps), drawn as numbered boxes. */
export function setComments(json) {
  comments = JSON.parse(json);
  drawComments();
}

/**
 * Shows a region (the events and checks panel, a comment): scrolls page `page` (1-based) to the box (points from
 * the top-left corner; null for the whole page), marks it for a moment and moves the template editor to `line`.
 */
export function focus(page, x, y, width, height, line) {
  const element = host?.children[page - 1];
  if (element) {
    const box = x === null || x === undefined ? null : { x, y, width, height };
    const group = layer(element, "focus");
    group.replaceChildren();
    if (box) {
      group.append(rect(box, "focus-box", 3));
      const sheet = element.querySelector("svg.sheet");
      const scale = sheet.getBoundingClientRect().height / sheet.viewBox.baseVal.height;
      const top = element.offsetTop - host.offsetTop + box.y * scale;
      host.scrollTo({ top: Math.max(0, top - host.clientHeight / 3), behavior: "smooth" });
      setTimeout(() => group.replaceChildren(), 2500);
    } else {
      host.scrollTo({ top: element.offsetTop - host.offsetTop, behavior: "smooth" });
    }
  }
  if (line) revealLine(line);
}

// ---- source navigation ----

function onClick(event) {
  if (commenting) return;
  const text = event.target.closest?.("text");
  if (!text || !host.contains(text)) return;
  event.preventDefault();
  const line = Number(text.dataset.line) || null;
  const path = pathAt(text, event);
  const page = Number(text.closest(".page").dataset.page);
  showInfo(page, line, path);
  if (line) revealSource(line, path);
}

// The data path of the placeholder under the pointer; the nearest one on the text when the pointer is on fixed text.
function pathAt(text, event) {
  const segments = text.dataset.segments ? JSON.parse(text.dataset.segments) : [];
  if (segments.length === 0) return null;
  let index = -1;
  try {
    index = text.getCharNumAtPosition(toPoint(text.ownerSVGElement, event));
  } catch {
    index = -1;
  }
  if (index < 0) return segments[0][2];
  const distance = ([offset, length]) => index < offset ? offset - index : index >= offset + length ? index - offset - length + 1 : 0;
  return segments.reduce((best, segment) => distance(segment) < distance(best) ? segment : best)[2];
}

function showInfo(page, line, path) {
  if (!info) return;
  const parts = [`Page ${page}`, line ? `template line ${line}` : "no template line (header or footer)"];
  if (path) parts.push(`data ${path}`);
  info.textContent = parts.join(" · ");
}

function onPointerMove(event) {
  if (drag) {
    moveDraft(event);
    return;
  }
  if (commenting) return;
  const text = event.target.closest?.("text");
  setHover(text && host.contains(text) ? text : null);
}

function setHover(text) {
  if (text === hovered) return;
  if (hovered) layer(hovered.closest(".page"), "hover")?.replaceChildren();
  hovered = text;
  if (text) layer(text.closest(".page"), "hover").append(rect(pad(text.getBBox(), 1), "hover-box"));
}

// The texts of the block on the cursor's line: the nearest data-line at or above it, when no blank line (outside a
// fenced code block) separates the two, so a table's rows light up from any line of the table.
function drawHighlight() {
  if (!host) return;
  for (const page of host.children) layer(page, "highlight")?.replaceChildren();
  const line = blockLine(cursorLine);
  if (!line) return;
  for (const text of host.querySelectorAll(`text[data-line="${line}"]`)) {
    layer(text.closest(".page"), "highlight").append(rect(pad(text.getBBox(), 1), "highlight-box"));
  }
}

function blockLine(line) {
  if (!line) return null;
  let best = 0;
  for (const text of host.querySelectorAll("text[data-line]")) {
    const candidate = Number(text.dataset.line);
    if (candidate <= line && candidate > best) best = candidate;
  }
  if (!best) return null;
  let fence = false;
  for (let n = best; n <= line; n++) {
    const text = lineText(n);
    if (text === null) return null;
    if (/^\s*(```|~~~)/.test(text)) fence = !fence;
    if (n > best && !fence && text.trim() === "") return null;
  }
  return best;
}

// ---- comments ----

function onPointerDown(event) {
  if (!commenting || event.button !== 0) return;
  if (event.target.closest?.(".comment-form")) return;
  if (drag) {
    moveDraft(event);
    finishDraft();
    event.preventDefault();
    return;
  }
  const page = event.target.closest?.(".page");
  if (!page) return;
  cancelDraft();
  const sheet = page.querySelector("svg.sheet");
  const start = toPoint(sheet, event);
  drag = { page, sheet, start, box: { x: start.x, y: start.y, width: 0, height: 0 } };
  host.setPointerCapture(event.pointerId);
  event.preventDefault();
}

function moveDraft(event) {
  const point = toPoint(drag.sheet, event);
  const view = drag.sheet.viewBox.baseVal;
  const x = Math.max(0, Math.min(view.width, point.x));
  const y = Math.max(0, Math.min(view.height, point.y));
  drag.box = {
    x: Math.min(drag.start.x, x), y: Math.min(drag.start.y, y),
    width: Math.abs(x - drag.start.x), height: Math.abs(y - drag.start.y),
  };
  layer(drag.page, "draft").replaceChildren(rect(drag.box, "draft-box"));
}

function onPointerUp(event) {
  if (!drag) return;
  if (host.hasPointerCapture(event.pointerId)) host.releasePointerCapture(event.pointerId);
  moveDraft(event);
  // A click starts a box; a drag still finishes it on release.
  if (drag.box.width < 4 || drag.box.height < 4) return;
  finishDraft();
}

function finishDraft() {
  const { page, sheet, box } = drag;
  if (box.width < 4 || box.height < 4) return;
  drag = null;
  openForm(page, sheet, box);
}

// The lines and data paths of the texts the box touches, in reading order.
function sourcesIn(sheet, box) {
  const lines = new Set();
  const paths = new Set();
  for (const text of sheet.querySelectorAll("text")) {
    const b = text.getBBox();
    if (b.x > box.x + box.width || b.x + b.width < box.x || b.y > box.y + box.height || b.y + b.height < box.y) continue;
    if (text.dataset.line) lines.add(Number(text.dataset.line));
    for (const [, , path] of text.dataset.segments ? JSON.parse(text.dataset.segments) : []) paths.add(path);
  }
  return { lines: [...lines].sort((a, b) => a - b), dataPaths: [...paths] };
}

function openForm(page, sheet, box) {
  const view = sheet.viewBox.baseVal;
  const form = document.createElement("form");
  form.className = "comment-form";
  form.style.left = `${(box.x / view.width) * 100}%`;
  form.style.top = `${((box.y + box.height) / view.height) * 100}%`;
  const label = Object.assign(document.createElement("label"), { textContent: "Comment" });
  const text = Object.assign(document.createElement("textarea"), { rows: 3, required: true });
  label.append(text);
  const save = Object.assign(document.createElement("button"), { type: "submit", textContent: "Pin", className: "primary" });
  const cancel = Object.assign(document.createElement("button"), { type: "button", textContent: "Cancel" });
  cancel.addEventListener("click", cancelDraft);
  form.addEventListener("submit", event => {
    event.preventDefault();
    if (!text.value.trim()) return;
    const comment = { page: Number(page.dataset.page), box, ...sourcesIn(sheet, box), text: text.value.trim() };
    cancelDraft();
    bridge?.invokeMethodAsync("AddComment", JSON.stringify(comment));
  });
  text.addEventListener("keydown", event => {
    if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) form.requestSubmit();
  });
  form.append(label, save, cancel);
  page.append(form);
  text.focus();
}

function cancelDraft() {
  drag = null;
  host?.querySelectorAll(".comment-form").forEach(form => form.remove());
  if (host) for (const page of host.children) layer(page, "draft")?.replaceChildren();
}

function drawComments() {
  if (!host) return;
  for (const page of host.children) layer(page, "comments")?.replaceChildren();
  comments.forEach((comment, index) => {
    const page = host.children[comment.page - 1];
    if (!page) return;
    const group = layer(page, "comments");
    group.append(rect(comment.box, "comment-box", 2));
    const badge = document.createElementNS(svgNs, "circle");
    badge.setAttribute("cx", comment.box.x);
    badge.setAttribute("cy", comment.box.y);
    badge.setAttribute("r", 8);
    badge.setAttribute("class", "comment-badge");
    const number = document.createElementNS(svgNs, "text");
    number.setAttribute("x", comment.box.x);
    number.setAttribute("y", comment.box.y + 3.5);
    number.setAttribute("class", "comment-number");
    number.textContent = String(index + 1);
    group.append(badge, number);
  });
}

// ---- helpers ----

function layer(page, name) {
  return page?.querySelector(`svg.overlay > g.${name}`) ?? null;
}

function rect(box, className, radius = 1.5) {
  const element = document.createElementNS(svgNs, "rect");
  element.setAttribute("x", box.x);
  element.setAttribute("y", box.y);
  element.setAttribute("width", Math.max(0, box.width));
  element.setAttribute("height", Math.max(0, box.height));
  element.setAttribute("rx", radius);
  element.setAttribute("class", className);
  return element;
}

function pad(box, by) {
  return { x: box.x - by, y: box.y - by, width: box.width + 2 * by, height: box.height + 2 * by };
}

// A pointer position in the page's points (the SVG is scaled to the preview's width).
function toPoint(svg, event) {
  return new DOMPoint(event.clientX, event.clientY).matrixTransform(svg.getScreenCTM().inverse());
}
