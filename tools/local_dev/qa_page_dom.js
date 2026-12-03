// ARC-DEV-3841: the least DOM that tools/local_dev/qa_page.html needs, with a fake QA server behind fetch, so test_qa.py can run
// the page's own script under JavaScriptCore (macOS) or node. A focus event does not bubble; focusin and a click do.
const server = {
  active: null, posts: [],
  steps: [1, 2, 3].map(n => ({ id: "ARC-T-1#" + n, step: "step", expected: "ok", status: "open", listStatus: "open", note: "", report: null, answered: false })),
};
class Element {
  constructor(tag) { this.tagName = tag.toUpperCase(); this.nodeType = 1; this.children = []; this.parent = null; this.listeners = {}; this.attributes = {}; this.dataset = {}; this.className = ""; this.value = ""; this.open = false; this.text = ""; }
  setAttribute(k, v) { this.attributes[k] = v; if (k === "open") this.open = true; }
  addEventListener(name, f) { (this.listeners[name] = this.listeners[name] || []).push(f); }
  append(...kids) { for (const kid of kids) { kid.parent = this; this.children.push(kid); } }
  replaceChildren(...kids) { for (const c of this.children) c.parent = null; this.children = []; this.append(...kids); if (!document.activeElement.connected()) document.activeElement = document.body; }
  connected() { return this === document.body || !!this.parent && this.parent.connected(); }
  set textContent(v) { this.text = v; }
  get textContent() { return this.text; }
  get options() { return this.children; }
  get offsetParent() { for (let n = this.parent; n; n = n.parent) if (n.tagName === "DETAILS" && !n.open) return null; return this.parent; }
  get classList() { return { toggle: (name, on) => { const set = new Set(this.className.split(" ").filter(Boolean)); if (on) set.add(name); else set.delete(name); this.className = [...set].join(" "); } }; }
  all() { return this.children.flatMap(c => c.tagName ? [c, ...c.all()] : []); }
  scrollIntoView() {}
  fire(name, event) { for (const f of this.listeners[name] || []) f(event); }
  focus() { if (document.activeElement === this) return; const old = document.activeElement; document.activeElement = this; old.fire("blur", { target: old }); this.fire("focus", { target: this }); this.bubble("focusin"); }
  bubble(name) { for (let n = this; n; n = n.parent) n.fire(name, { target: this }); }
  blur() { if (document.activeElement !== this) return; document.activeElement = document.body; this.fire("blur", { target: this }); }
  click() { this.bubble("click"); }
}
const body = new Element("body");
const byId = {};
for (const [id, tag] of [["section", "select"], ["meta", "span"], ["banners", "div"], ["list", "div"], ["reload", "button"]]) { byId[id] = new Element(tag); body.append(byId[id]); }
const documentListeners = [], windowListeners = {};
const document = {
  body, activeElement: body,
  createElement: tag => new Element(tag),
  createTextNode: text => ({ text, parent: null }),
  getElementById: id => byId[id],
  addEventListener: (name, f) => documentListeners.push([name, f]),
  querySelectorAll(selector) {
    if (selector === ".step") return body.all().filter(n => n.className.split(" ").includes("step"));
    if (selector.startsWith(".filters")) return [];
    throw new Error("unknown selector " + selector);
  },
  querySelector(selector) {
    const m = /^\.step\[data-id="([^"]*)"\](?: (\w+))?$/.exec(selector);
    if (!m) throw new Error("unknown selector " + selector);
    const step = this.querySelectorAll(".step").find(n => n.dataset.id === m[1]);
    return (step && m[2] ? step.all().find(n => n.tagName === m[2].toUpperCase()) : step) || null;
  },
};
const window = { addEventListener: (name, f) => (windowListeners[name] = windowListeners[name] || []).push(f) };
const CSS = { escape: s => s };
function alert(text) { throw new Error(text); }
async function fetch(path, options) {
  const sent = options.body === undefined ? null : JSON.parse(options.body);
  const find = id => server.steps.find(s => s.id === id);
  let reply;
  if (path === "/api/state") reply = { ref: "test", commit: "0", sections: [{ code: "ARC-T-1", title: "T", steps: server.steps }], warning: null, problems: [], badLines: 0, reports: [] };
  else if (path === "/api/reports") reply = { reports: [] };
  else if (path === "/api/active") { server.active = sent.step; server.posts.push(sent.step); reply = { active: sent.step }; }
  else if (path === "/api/result") { Object.assign(find(sent.step), { status: sent.status, note: sent.note, answered: sent.status !== "open" }); reply = { status: sent.status, note: sent.note, report: sent.report }; }
  else if (path === "/api/reopen") { Object.assign(find(sent.step), { status: "open", answered: false }); reply = {}; }
  else throw new Error("unknown path " + path);
  const text = JSON.stringify(reply);
  return { ok: true, json: async () => JSON.parse(text) };
}

// what the scenarios use
async function settle() { for (let i = 0; i < 500; i++) await null; }
const node = n => document.querySelector('.step[data-id="ARC-T-1#' + n + '"]');
const button = (n, status) => node(n).all().find(b => b.tagName === "BUTTON" && b.dataset.s === status);
const highlighted = () => document.querySelectorAll(".step").filter(n => n.className.split(" ").includes("sel")).map(n => n.dataset.id);
function key(type, name) {
  const event = { key: name, target: document.activeElement, preventDefault() {} };
  for (const [kind, f] of documentListeners) if (kind === type) f(event);
}
async function press(name) { key("keydown", name); key("keyup", name); await settle(); }
async function click(element) { element.focus(); element.click(); await settle(); }
async function tabTo(element) { key("keydown", "Tab"); element.focus(); key("keyup", "Tab"); await settle(); }
async function windowComesBack() {        // the browser refocuses the focused element when the owner returns from the game
  const at = document.activeElement;
  for (const f of windowListeners.blur || []) f();
  at.fire("blur", { target: at }); at.fire("focus", { target: at }); at.bubble("focusin");
  await settle();
}
const seen = () => ({ active: server.active, highlighted: highlighted() });
