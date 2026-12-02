/* The toast stack's lift (the TOAST LIFT block in app.js), driven with a stand-in document.
 *
 * WHY THIS EXISTS. Issue 29 (1.3.0): after the Gale review dialog closed, every toast landed
 * mid-screen instead of at the foot of the page. modalClose leaves a fading copy of the dialog
 * behind (fadeGhost, 220 ms) and then measures the lift; the copy still carried the open class,
 * so the function found the ghost's button row and kept the lift at the dialog's height until
 * the next dialog or a resize. Rules 1 to 6 keep that fix: a live dialog lifts the stack, a ghost
 * on its own does not, a ghost beside a live dialog is ignored whichever of the two the document
 * lists first, a dialog taller than the page is capped, an empty page writes 0px, and the CSS
 * still reads the variable the function writes.
 *
 * Issue 35 (1.3.4): the lift moved the whole stack, toasts on screen included, every time a
 * dialog opened. A press that fired toasts and then opened another dialog (the Hexium consent
 * after a pasted link, the Gale review back after a row's install) threw them up, down and up
 * again, and a toast fired inside a dialog's OK was born at the closing dialog's lift and slid
 * down. Owner decision D2: toasts keep lifting above an open dialog's buttons, a toast already on
 * screen never travels upward, and a toast fired by a dialog's OK is born after that dialog has
 * closed. Rules 7 to 17 hold that, with the real toast(), the real toastBirth and the real
 * modalOpen, modalClose and confirmModal, against a stand-in page that lays the stack out the way
 * the stylesheet does (40 px toasts, 8 px apart, newest at the foot).
 *
 * THE CODE UNDER TEST is cut out of app.js by its own lines: the TOAST LIFT block, the TOASTS
 * block up to the end of toast(), and the dialog block from MODAL_REDRAW to the launch guard.
 * Nothing else of the page is loaded. Time, timers and microtasks are the test's own, and there
 * is no requestAnimationFrame at all, which is a hidden window: anything that waited for a
 * frame would never happen.
 *
 * The rules:
 *   1. A live dialog: the stack is lifted to sit just above its button row.
 *   2. Only a ghost (the fading copy, class reveal-ghost, still open): the lift is 0px.
 *   3. A ghost listed before a live dialog: the live one is measured, the ghost is skipped.
 *   4. A dialog whose button row reaches the top of the page: the lift is capped inside the page.
 *   5. No dialog at all: 0px, and the value is always written (never left from before).
 *   6. The CSS: .toasts sits at calc(<base>px + var(--toast-lift,0px)) and the base matches the
 *      constant in app.js.
 *   7. A dialog opens while a toast stands at the foot and the stack does not reach its buttons:
 *      the lift is not written up; it is written, with no slide, once that toast has gone.
 *   8. A dialog closes while a toast born above its buttons stands: 0px is written at once, eased
 *      (issue 29 still holds).
 *   9. The real confirmModal OK (onOk, then modalClose): a toast fired in onOk is born after the
 *      dialog closed, at 0px; with an older toast easing down, the newcomer waits the slide out
 *      rather than riding it.
 *  10. An up is waiting and a toast is fired mid-dialog: no toast travels. Born at the foot it
 *      stays clear of the buttons, so it is born there; when it would cover them, the toasts on
 *      screen leave and it is born above the buttons once they have gone.
 *  11. The cover rule: three toasts at the foot and a dialog whose buttons they cover: they leave
 *      where they stand, nothing is written while any is on screen, and the lift is written once
 *      the stack is empty. No toast covers a button of the dialog after that.
 *  12. A toast born within 200 ms of a write made on an empty stack is born at its final place:
 *      that write had the slide switched off.
 *  13. Four toasts in one task leave three, the oldest first out, through the deferral.
 *  14. No frame is ever asked for: toast(), the lift and the birth never name
 *      requestAnimationFrame, and in a page with none a toast still appears and still expires.
 *  15. A language switch draws the open dialog again with toasts on screen: nothing moves them.
 *  16. The dialog changes height where it stands: an empty stack follows it, a stack on screen
 *      follows rules 7, 8 and 11, and once the dialog has closed its watcher writes nothing.
 *  17. Held still (Reduce motion or the Windows setting): every write is made with no slide, no
 *      toast waits for one, and the stylesheet makes a toast's coming and going a plain fade.
 *
 * Prints one line per rule and exits non zero on any failure.
 *
 *     node scripts/ui/toast_lift_selftest.js
 */

"use strict";

const fs = require("fs");
const path = require("path");
const vm = require("vm");
const assert = require("assert");

const ROOT = path.resolve(__dirname, "..", "..");
const APP_JS = path.join(ROOT, "ValheimBakaLoader", "WebUI", "app.js");
const APP_CSS = path.join(ROOT, "ValheimBakaLoader", "WebUI", "app.css");

const src = fs.readFileSync(APP_JS, "utf8").replace(/\r\n/g, "\n");
const css = fs.readFileSync(APP_CSS, "utf8").replace(/\r\n/g, "\n");
const start = src.indexOf("const TOAST_BASE=");
const endMarker = "function setToastLift(){updateToastLift();}";
const end = src.indexOf(endMarker);
assert.ok(start > 0 && end > start, "could not find updateToastLift in app.js");
const block = src.slice(start, end + endMarker.length);

function cut(from, to, what) {
  const a = src.indexOf(from);
  assert.ok(a > 0, "app.js no longer has " + what);
  const b = to === null ? src.indexOf("\n}\n", a) + 3 : src.indexOf(to, a);
  assert.ok(b > a, "app.js no longer ends " + what + " where this test expects");
  return src.slice(a, b);
}
const toastsBlock = cut("const TOAST_MAX=", null, "the TOASTS block");
const toastFn = toastsBlock.slice(toastsBlock.indexOf("function toast(msg,opts){"));
const modalBlock = cut("let MODAL_REDRAW=null;", "/* ---------- LAUNCH GUARD", "the dialog block");

/* ---------- rules 1 to 6: the measurement, with a stand-in document.querySelector ---------- */

/* The stand-in document. A dialog is a class list plus the box of its button row; the
   selector's first compound is matched against the class list, the rest of the selector
   (" .modal .mbtns") means that dialog's button row. */
function makeDocument(dialogs, app) {
  const writes = [];
  function parseCompound(sel) {
    const first = sel.trim().split(/\s+/)[0];
    const need = [], ban = [];
    const re = /:not\(\.([\w-]+)\)|\.([\w-]+)/g;
    let m;
    while ((m = re.exec(first))) {
      if (m[1]) ban.push(m[1]); else need.push(m[2]);
    }
    return { need, ban };
  }
  return {
    writes,
    documentElement: { style: { setProperty(k, v) { writes.push([k, v]); } } },
    querySelector(sel) {
      const { need, ban } = parseCompound(sel);
      for (const d of dialogs) {
        const has = new Set(d.classes);
        if (need.every(c => has.has(c)) && !ban.some(c => has.has(c))) return d.mbtns;
      }
      return null;
    },
    app,
  };
}

function run(dialogs, app) {
  const document = makeDocument(dialogs, app);
  const ctx = {
    document,
    Math,
    $(sel) { return sel === "#app" ? app : null; },
  };
  vm.createContext(ctx);
  vm.runInContext(block + "\nupdateToastLift();", ctx);
  const last = document.writes[document.writes.length - 1];
  /* A top-level const does not become a property of the context, so it is read back as a script. */
  const base = vm.runInContext("TOAST_BASE", ctx);
  return { lift: last ? last[1] : null, base, writes: document.writes.length };
}

const app = { getBoundingClientRect: () => ({ top: 0, bottom: 800, height: 800 }) };
const row = (top, height) => ({ getBoundingClientRect: () => ({ top, height }) });
const live = { classes: ["modal-bg", "open"], mbtns: row(600, 40) };
/* The ghost's row sits higher than the live one, so a selector that matched the ghost would
   give a different number rather than the right one by luck. */
const ghost = { classes: ["modal-bg", "open", "reveal-ghost"], mbtns: row(300, 40) };
const tall = { classes: ["modal-bg", "open"], mbtns: row(0, 40) };

let failed = 0, ran = 0;
function rule(n, text, fn) {
  ran++;
  try { fn(); console.log(`rule ${n} ok: ${text}`); }
  catch (e) { failed++; console.log(`rule ${n} FAIL: ${text}\n    ${e.message}`); }
}

const base = run([], app).base;

rule(1, "a live dialog lifts the stack above its button row", () => {
  const r = run([live], app);
  assert.strictEqual(r.lift, `${800 - 600 + 12 - base}px`);
});
rule(2, "only a ghost of a closed dialog: the lift is 0px", () => {
  const r = run([ghost], app);
  assert.strictEqual(r.lift, "0px");
});
rule(3, "a ghost listed before a live dialog: the live one is measured", () => {
  const r = run([ghost, live], app);
  assert.strictEqual(r.lift, `${800 - 600 + 12 - base}px`);
});
rule(4, "a dialog reaching the top of the page: the lift is capped inside the page", () => {
  const r = run([tall], app);
  assert.strictEqual(r.lift, `${800 - base - 160}px`);
});
rule(5, "no dialog: 0px, and the value is written every time", () => {
  const r = run([], app);
  assert.strictEqual(r.lift, "0px");
  assert.strictEqual(r.writes, 1);
});
rule(6, "the CSS reads the variable and its base matches the constant", () => {
  const m = css.match(/\.toasts\{[^}]*bottom:calc\((\d+)px \+ var\(--toast-lift,0px\)\)/);
  assert.ok(m, ".toasts does not read --toast-lift");
  assert.strictEqual(Number(m[1]), base);
});

/* ---------- rules 7 to 17: the stand-in page ---------- */

const APP_H = 800, APP_W = 1000, TOAST_H = 40, GAP = 8;

function classes(owner) {
  return {
    add(...c) { const s = new Set(owner.className.split(/\s+/).filter(Boolean)); c.forEach(x => s.add(x)); owner.className = [...s].join(" "); },
    remove(...c) { owner.className = owner.className.split(/\s+/).filter(x => x && !c.includes(x)).join(" "); },
    contains(c) { return owner.className.split(/\s+/).includes(c); },
    toggle(c, on) { if (on === undefined) on = !this.contains(c); if (on) this.add(c); else this.remove(c); return on; },
  };
}

function page(opts) {
  const H = { now: 1000, timers: [], micro: [], writes: [], births: [], seq: 0, reduced: false, lift: 0, observers: [],
    buttons: { top: 500, bottom: 530, left: 300, right: 700, height: 30 } };
  const box = { className: "toasts", children: [], parentNode: null };
  box.classList = classes(box);
  Object.defineProperty(box, "firstElementChild", { get() { return box.children[0] || null; } });
  Object.defineProperty(box, "offsetHeight", { get() { return box.children.length * TOAST_H; } });
  box.appendChild = t => {
    if (t.parentNode) t.remove();
    t.parentNode = box; box.children.push(t);
    H.births.push({ text: t.text, lift: H.lift, at: H.now, easing: vm.runInContext("TOAST_LIFT_EASING_UNTIL", ctx) });
    return t;
  };
  function toastEl() {
    const t = { className: "", style: {}, parentNode: null, innerHTML: "" };
    t.classList = classes(t);
    t.remove = () => { const p = t.parentNode; if (!p) return; p.children.splice(p.children.indexOf(t), 1); t.parentNode = null; };
    t.getBoundingClientRect = () => {
      const n = box.children.length, i = box.children.indexOf(t);
      const bottom = APP_H - 42 - H.lift - (n - 1 - i) * (TOAST_H + GAP);
      return { top: bottom - TOAST_H, bottom, left: APP_W - 14 - 420, right: APP_W - 14, height: TOAST_H };
    };
    Object.defineProperty(t, "text", { get() { const m = /<span>([^<]*)<\/span><span class="tt">/.exec(t.innerHTML); return m ? m[1] : ""; } });
    return t;
  }
  /* A dialog: its button row's box is H.buttons as it stands at the moment of reading. */
  function modalEl() {
    const m = { className: "modal", listeners: {}, buttons: {} };
    m.classList = classes(m);
    m.addEventListener = (k, fn) => { (m.listeners[k] = m.listeners[k] || []).push(fn); };
    m.removeEventListener = (k, fn) => { m.listeners[k] = (m.listeners[k] || []).filter(f => f !== fn); };
    const btn = id => m.buttons[id] = m.buttons[id] || { id, listeners: [], addEventListener(k, fn) { if (k === "click") this.listeners.push(fn); }, disabled: false };
    const mbtns = { getBoundingClientRect: () => Object.assign({}, H.buttons) };
    m.querySelector = sel => sel === ".mbtns" ? mbtns : (sel === "#mOk" || sel === "#mCancel") ? btn(sel.slice(1)) : null;
    m.mbtns = mbtns;
    return m;
  }
  const modalBg = { className: "modal-bg", _html: "", firstElementChild: null, addEventListener() {} };
  modalBg.classList = classes(modalBg);
  Object.defineProperty(modalBg, "innerHTML", {
    get() { return modalBg._html; },
    set(h) { modalBg._html = h; modalBg.firstElementChild = h ? modalEl() : null; },
  });
  const document = {
    documentElement: { style: { setProperty(k, v) {
      if (k !== "--toast-lift") return;
      const value = parseFloat(v);
      H.writes.push({ value, from: H.lift, n: box.children.length, settle: box.classList.contains("settle"), at: H.now });
      H.lift = value;
    } } },
    createElement: () => toastEl(),
    querySelector(sel) {
      if (sel !== ".modal-bg.open:not(.reveal-ghost) .modal .mbtns") return null;
      return modalBg.classList.contains("open") && modalBg.firstElementChild ? modalBg.firstElementChild.mbtns : null;
    },
  };
  class ResizeObserver {
    constructor(fn) { this.fn = fn; this.live = true; H.observers.push(this); }
    observe(el) { this.el = el; }
    disconnect() { this.live = false; }
  }
  const ctx = {
    document, console, Array, Math, String, Number, Object,
    Date: { now: () => H.now },
    ResizeObserver,
    modalBg,
    $(sel) { return sel === "#app" ? { getBoundingClientRect: () => ({ top: 0, bottom: APP_H, height: APP_H }) } : sel === "#toasts" ? box : null; },
    esc: s => String(s), T: k => k, clock: () => "12:00",
    revealReduced: () => H.reduced,
    setTimeout(fn, ms) { const id = ++H.seq; H.timers.push({ id, at: H.now + (ms || 0), fn }); return id; },
    clearTimeout(id) { H.timers = H.timers.filter(t => t.id !== id); },
    queueMicrotask(fn) { H.micro.push(fn); },
    wgTipClose() {}, releaseModalScrollCues() {}, fadeGhost() { return null; }, esWire() {}, wireDialogSwitches() {},
    refreshScrollCues() {}, reveal() {},
  };
  vm.createContext(ctx);
  vm.runInContext(block + "\n" + toastsBlock + "\n" + modalBlock, ctx);
  H.ctx = ctx; H.box = box; H.modalBg = modalBg;
  H.drain = () => { while (H.micro.length) H.micro.shift()(); };
  H.advance = ms => {
    const until = H.now + ms;
    for (;;) {
      H.timers.sort((a, b) => a.at - b.at || a.id - b.id);
      const t = H.timers[0];
      if (!t || t.at > until) break;
      H.timers.shift();
      H.now = t.at;
      t.fn();
      H.drain();
    }
    H.now = until;
  };
  /* A press: what it runs, then the microtasks queued in it, the way a browser task ends. */
  H.press = fn => { fn(); H.drain(); };
  H.toast = text => H.press(() => ctx.toast(text));
  H.open = (buttons, onOk) => {
    if (buttons) H.buttons = buttons;
    H.press(() => ctx.confirmModal("title", "body", "ok", onOk || (() => {})));
  };
  H.ok = () => { const m = modalBg.firstElementChild; assert.ok(m, "no dialog is open to press OK on"); H.press(() => m.buttons.mOk.listeners.forEach(fn => fn())); };
  H.close = () => H.press(() => ctx.modalClose());
  H.texts = () => box.children.filter(t => !t.classList.contains("out")).map(t => t.text);
  H.lastBirth = text => H.births.filter(b => b.text === text).pop();
  /* D2: the stack never moves up while anything stands in it. */
  H.noTravelUp = () => {
    for (const w of H.writes)
      assert.ok(!(w.value > w.from && w.n > 0), `the lift went up from ${w.from}px to ${w.value}px with ${w.n} toast(s) on screen`);
  };
  H.covered = () => box.children.some(t => {
    if (t.classList.contains("out")) return false;
    const r = t.getBoundingClientRect(), b = H.buttons;
    return r.top < b.bottom && r.bottom > b.top && r.left < b.right && r.right > b.left;
  });
  return H;
}

const SMALL = { top: 500, bottom: 530, left: 300, right: 700, height: 30 };   // a short dialog: the foot stack never reaches it
const LOW = { top: 600, bottom: 630, left: 300, right: 700, height: 30 };     // three toasts at the foot reach it
const liftFor = b => APP_H - b.top + 12 - base;

rule(7, "a dialog opening over a toast at the foot does not lift it; the lift waits for it to go", () => {
  const H = page();
  H.toast("first");
  assert.strictEqual(H.lastBirth("first").lift, 0);
  H.open(SMALL);
  assert.strictEqual(H.lift, 0, "the toast on screen travelled up to the dialog");
  assert.strictEqual(vm.runInContext("TOAST_LIFT_PENDING", H.ctx), liftFor(SMALL), "the dialog's lift is not waiting");
  H.advance(4800 + 320);
  assert.strictEqual(H.box.children.length, 0, "the toast did not leave");
  const w = H.writes[H.writes.length - 1];
  assert.strictEqual(w.value, liftFor(SMALL), "the waiting lift was not written once the stack was empty");
  assert.ok(w.settle && w.n === 0, "the waiting lift was written with a slide or over a toast");
  H.noTravelUp();
});

rule(8, "a dialog closing under a toast born above its buttons brings the stack down at once, eased", () => {
  const H = page();
  H.open(SMALL);
  assert.strictEqual(H.lift, liftFor(SMALL));
  H.toast("mid dialog");
  assert.strictEqual(H.lastBirth("mid dialog").lift, liftFor(SMALL), "a toast fired mid-dialog did not clear its buttons");
  H.close();
  const w = H.writes[H.writes.length - 1];
  assert.strictEqual(w.value, 0, "the lift stayed up after the dialog closed (issue 29)");
  assert.ok(!w.settle && w.n === 1, "the way down was not eased with the toast on screen");
  H.noTravelUp();
});

rule(9, "a toast fired in confirmModal's OK is born after the dialog closed, at the foot, riding no slide", () => {
  const H = page();
  H.open(SMALL, () => H.ctx.toast("from ok"));
  H.ok();
  assert.ok(!H.modalBg.classList.contains("open"), "OK did not close the dialog");
  const b = H.lastBirth("from ok");
  assert.ok(b, "the toast never reached the screen");
  assert.strictEqual(b.lift, 0, "the toast was born at the closing dialog's lift (" + b.lift + "px) and slid down");
  /* Again with an older toast standing above the buttons: the way down is eased, and the
     newcomer waits the slide out instead of being born on it. */
  const G = page();
  G.open(SMALL, () => G.ctx.toast("second from ok"));
  G.toast("older");
  G.ok();
  assert.strictEqual(G.lastBirth("second from ok"), undefined, "the newcomer was born while the stack was still sliding down");
  G.advance(200);
  const n = G.lastBirth("second from ok");
  assert.ok(n && n.lift === 0 && n.at >= n.easing, "the newcomer was not born at the foot once the slide was over");
  G.noTravelUp();
});

rule(10, "an up waiting and a toast fired mid-dialog: nothing travels, and the newcomer never sits on the buttons", () => {
  /* Clear of the buttons where the stack stands: born there. */
  const H = page();
  H.toast("one");
  H.open(SMALL);
  H.toast("two");
  assert.strictEqual(H.lastBirth("two").lift, 0, "the newcomer was not born where the stack stands");
  assert.ok(!H.covered(), "a toast sits on the dialog's buttons");
  H.noTravelUp();
  /* It would cover them: the two on screen leave where they stand, and it is born above. */
  const G = page();
  G.toast("one"); G.toast("two");
  G.open(LOW);
  assert.ok(!G.covered(), "two toasts at the foot already cover the low dialog; the case is not the one asked");
  G.toast("three");
  assert.deepStrictEqual(G.texts(), [], "the toasts on screen did not leave, or the newcomer was born on the buttons");
  assert.strictEqual(G.lift, 0, "the lift went up under the leaving toasts");
  G.advance(320);
  const b = G.lastBirth("three");
  assert.ok(b && b.lift === liftFor(LOW), "the newcomer was not born above the buttons once the others had gone");
  assert.ok(!G.covered(), "a toast sits on the dialog's buttons");
  G.noTravelUp();
});

rule(11, "three toasts covering a dialog's buttons leave where they stand, and the lift follows the empty stack", () => {
  const H = page();
  H.toast("a"); H.toast("b"); H.toast("c");
  H.open(LOW);
  assert.strictEqual(H.lift, 0, "the toasts travelled up to the dialog");
  assert.strictEqual(H.box.children.length, 3, "the toasts vanished instead of fading where they stood");
  assert.ok(H.box.children.every(t => t.classList.contains("out")), "a toast that covers the buttons did not start to leave");
  H.advance(319);
  assert.strictEqual(H.lift, 0, "the lift was written while a toast was still on screen");
  H.advance(1);
  assert.strictEqual(H.box.children.length, 0);
  assert.strictEqual(H.lift, liftFor(LOW), "the lift was not written once the stack was empty");
  H.toast("after");
  assert.ok(!H.covered(), "a toast covers a button of the dialog");
  H.noTravelUp();
});

rule(12, "a toast born just after a write on an empty stack is born where it ends, with no slide", () => {
  const H = page();
  H.toast("a"); H.toast("b"); H.toast("c");
  H.open(LOW);
  H.advance(320);
  const w = H.writes[H.writes.length - 1];
  assert.ok(w.settle, "the write on the empty stack kept its slide, so a toast born now would ride it");
  H.advance(50);
  H.toast("soon after");
  const b = H.lastBirth("soon after");
  assert.ok(b && b.lift === liftFor(LOW) && b.at === w.at + 50, "the toast waited or was born off its final place");
});

rule(13, "four toasts in one task leave three, the oldest first out", () => {
  const H = page();
  H.press(() => { ["1", "2", "3", "4"].forEach(t => H.ctx.toast(t)); });
  assert.deepStrictEqual(H.box.children.map(t => t.text), ["2", "3", "4"]);
});

rule(14, "no frame is asked for, and a page that paints none still gets its toasts and loses them", () => {
  for (const [what, body] of [["toast()", toastFn], ["the TOAST LIFT block", block]])
    assert.ok(!/requestAnimationFrame/.test(body), what + " asks for a frame, which a hidden window never paints");
  const H = page();
  assert.strictEqual(typeof H.ctx.requestAnimationFrame, "undefined");
  H.toast("hidden");
  assert.deepStrictEqual(H.texts(), ["hidden"], "the toast did not appear without a frame");
  H.advance(4800);
  assert.ok(H.box.children[0].classList.contains("out"), "the toast did not start to leave");
  H.advance(320);
  assert.strictEqual(H.box.children.length, 0, "the toast never left");
});

rule(15, "a language switch drawing the open dialog again moves no toast", () => {
  const H = page();
  H.open(SMALL);
  H.toast("standing");
  const from = H.writes.length;
  H.press(() => assert.ok(H.ctx.redrawOpenModal(), "the dialog was not drawn again"));
  assert.ok(H.writes.length > from, "the redraw did not measure");
  for (const w of H.writes.slice(from)) assert.strictEqual(w.value, liftFor(SMALL), "the redraw moved the stack");
  assert.strictEqual(H.observers.filter(o => o.live).length, 1, "the redraw left the old dialog's watcher running");
});

rule(16, "the dialog changing height where it stands: an empty stack follows, a standing one keeps 7, 8 and 11", () => {
  const H = page();
  H.open(SMALL);
  const ro = H.observers.filter(o => o.live).pop();
  assert.ok(ro && ro.el === H.modalBg.firstElementChild, "modalOpen does not watch the dialog");
  /* Empty stack, the dialog grew and its buttons went down. */
  H.buttons = { top: 560, bottom: 590, left: 300, right: 700, height: 30 };
  H.press(() => ro.fn());
  assert.strictEqual(H.lift, liftFor(H.buttons), "an empty stack did not follow the dialog");
  /* A toast stands; the buttons go up (higher lift): nothing moves, rule 7. */
  H.toast("on screen");
  H.buttons = { top: 520, bottom: 550, left: 300, right: 700, height: 30 };
  H.press(() => ro.fn());
  assert.strictEqual(H.lift, liftFor({ top: 560 }), "the toast on screen travelled up");
  /* Down again, below where it stands: eased, rule 8. */
  H.buttons = { top: 640, bottom: 670, left: 300, right: 700, height: 30 };
  H.press(() => ro.fn());
  const w = H.writes[H.writes.length - 1];
  assert.ok(w.value === liftFor(H.buttons) && !w.settle, "the stack did not come down with the dialog, eased");
  /* The scale-in ending is one more measure. */
  H.press(() => H.modalBg.firstElementChild.listeners.animationend.forEach(fn => fn()));
  /* Up past the stack so the toast covers the buttons: it leaves where it stands, rule 11. */
  H.buttons = { top: 700, bottom: 730, left: 300, right: 700, height: 30 };
  H.press(() => ro.fn());
  assert.ok(H.box.children.every(t => t.classList.contains("out")), "a covering toast did not leave");
  const dlg = H.modalBg.firstElementChild, onEnd = dlg.listeners.animationend[0];
  H.close();
  assert.ok(!ro.live, "modalClose left the watcher connected");
  assert.strictEqual((dlg.listeners.animationend || []).length, 0, "modalClose left the scale-in listener on");
  const n = H.writes.length;
  H.press(() => { ro.fn(); onEnd(); });
  assert.strictEqual(H.writes.length, n, "a closed dialog's watcher still wrote the lift");
  H.noTravelUp();
});

rule(17, "held still: no slide, no wait, and the stylesheet's coming and going is a plain fade", () => {
  const H = page();
  H.reduced = true;
  H.open(SMALL, () => H.ctx.toast("still"));
  H.toast("older");
  H.ok();
  const w = H.writes[H.writes.length - 1];
  assert.ok(w.value === 0 && w.settle, "the way down slid under Reduce motion");
  assert.ok(H.lastBirth("still") && H.lastBirth("still").lift === 0, "a toast waited for a slide that is not there");
  assert.ok(/html\.still \.toasts\{transition:none\}/.test(css), "the stack's slide is not switched off when held still");
  assert.ok(/html\.still \.toast\{animation-name:fadeIn\}/.test(css), "a toast still rises in when held still");
  assert.ok(/html\.still \.toast\.out\{animation-name:revealOut\}/.test(css), "a toast still sinks out when held still");
  assert.ok(/@keyframes fadeIn\{from\{opacity:0\}to\{opacity:1\}\}/.test(css), "fadeIn is not a plain fade");
  assert.ok(/@keyframes revealOut\{to\{opacity:0\}\}/.test(css), "revealOut is not a plain fade");
  assert.ok(/\.toasts\.settle\{transition:none\}/.test(css), "the settle write has no rule that takes the slide off");
});

console.log(failed ? `toast lift selftest: ${failed} rule(s) FAILED` : `toast lift selftest: ${ran} rules pass`);
process.exit(failed ? 1 : 0);
