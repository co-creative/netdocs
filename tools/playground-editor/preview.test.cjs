// Run with: node tools/playground-editor/preview.test.cjs
// Exercise the real preview event handlers with a small DOM stand-in; no browser or npm packages required.
const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

function playground() {
  class Element {
    constructor(name) { this.name = name; this.children = []; this.listeners = {}; this.dataset = {}; this.style = {}; this.classList = { toggle() {} }; }
    addEventListener(name, fn) { this.listeners[name] = fn; }
    append(...children) { for (const child of children) { child.parent = this; this.children.push(child); } }
    replaceChildren(...children) { this.children = []; this.append(...children); }
    remove() { this.parent.children = this.parent.children.filter(child => child !== this); }
    setAttribute(name, value) { this[name] = value; }
    closest(selector) {
      for (let node = this; node; node = node.parent) if (selector === "." + node.className) return node;
      return null;
    }
    querySelector(selector) {
      if (selector === "svg.sheet") return this.children.find(child => child.className === "sheet");
      if (selector === ".comment-form") return this.querySelectorAll(selector)[0] || null;
      const layer = selector.match(/^svg\.overlay > g\.(.+)$/);
      if (layer) return this.children.find(child => child.className === "overlay")?.children.find(child => child.className === layer[1]);
      return null;
    }
    querySelectorAll(selector) {
      return this.children.flatMap(child => [...(selector === "." + child.className ? [child] : []), ...child.querySelectorAll(selector)]);
    }
    setPointerCapture() { this.captured = true; }
    hasPointerCapture() { return !!this.captured; }
    releasePointerCapture() { this.captured = false; }
    focus() {}
  }
  const host = new Element("div");
  const page = new Element("div"); page.className = "page"; page.dataset.page = "1";
  const sheet = new Element("svg"); sheet.className = "sheet"; sheet.viewBox = { baseVal: { width: 100, height: 100 } };
  sheet.getScreenCTM = () => ({ inverse: () => ({}) });
  const overlay = new Element("svg"); overlay.className = "overlay";
  for (const name of ["highlight", "focus", "comments", "hover", "draft"]) { const group = new Element("g"); group.className = name; overlay.append(group); }
  page.append(sheet, overlay); host.append(page);
  const document = new Element("document");
  document.getElementById = id => id === "pages" ? host : null;
  document.createElement = name => new Element(name);
  document.createElementNS = (_, name) => new Element(name);
  const code = fs.readFileSync(path.join(__dirname, "../../Net.Code.Pdf.Playground/wwwroot/js/preview.js"), "utf8")
    .replace(/^import .* from "\.\/editors\.js";$/m, "")
    .replaceAll("export function ", "function ");
  const context = vm.createContext({ document, DOMParser: class {}, DOMPoint: class { constructor(x, y) { this.x = x; this.y = y; } matrixTransform() { return this; } }, onCursorLine() {} });
  vm.runInContext(code + "\ninit(null); setCommenting(true);", context);
  const pointer = (kind, x, y) => host.listeners[kind]({ target: sheet, button: 0, pointerId: 1, clientX: x, clientY: y, preventDefault() {} });
  const escape = () => document.listeners.keydown({ key: "Escape", preventDefault() {} });
  return { host, page, overlay, pointer, escape, context };
}

test("two clicks select a box and Escape closes the comment form", () => {
  const p = playground();
  p.pointer("pointerdown", 10, 20); p.pointer("pointerup", 10, 20);
  p.pointer("pointermove", 40, 60);
  const box = p.overlay.children[4].children[0];
  assert.deepEqual([box.x, box.y, box.width, box.height], [10, 20, 30, 40]);
  p.pointer("pointerdown", 40, 60); p.pointer("pointerup", 40, 60);
  assert.ok(p.page.querySelector(".comment-form"));
  p.escape();
  assert.equal(p.page.querySelector(".comment-form"), null);
  assert.equal(p.overlay.children[4].children.length, 0);
});

test("Escape cancels an unfinished selection and dragging still opens the form", () => {
  const p = playground();
  p.pointer("pointerdown", 10, 20); p.pointer("pointerup", 10, 20);
  p.pointer("pointermove", 40, 60); p.escape();
  assert.equal(p.overlay.children[4].children.length, 0);
  p.pointer("pointerdown", 10, 20); p.pointer("pointermove", 40, 60); p.pointer("pointerup", 40, 60);
  assert.ok(p.page.querySelector(".comment-form"));
});
