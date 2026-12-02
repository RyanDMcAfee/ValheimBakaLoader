/* The mod updates row's Review and its countdown (issue 36, owner decision D3), driven through
 * the real condition bar.
 *
 * WHY THIS EXISTS. The row that says mods have updates waiting stayed up after its own Review
 * button took the host to Mods, and stayed up in Mods, where the list it talks about is already
 * on screen, until Dismiss was pressed. 1.3.4: Review closes it the way Dismiss does, and while
 * the row stands with the host in Mods (raised there, or walked into with the row up) Dismiss
 * counts ten seconds down and closes it. The quiet ways that goes wrong: a count that every
 * redraw of the hall starts again (it never reaches 0), a count that keeps running behind
 * another row or in a window nobody is looking at, a count that follows the host out of Mods and
 * closes the row there, an old deadline closing a new count's row, the same count coming back
 * after it ran out, a button whose width changes every second, and a live region reading the
 * button out every second.
 *
 * THE CODE UNDER TEST is cut out of app.js by its own lines: the condition bar (CONDITION_ORDER
 * to renderConditionBar) and the MODUPD block, run with a stand-in bar, a stand-in clock that
 * the test ticks a second at a time, and the real English and pseudo catalogs.
 *
 * The rules:
 *   1. Review pressed from the Dashboard: the row closes, Mods is asked for, and the same count
 *      does not raise the row again on the next redraw.
 *   2. Raised in Mods: Dismiss reads 10 down to 1, then the row closes and the count is the one
 *      waved away, so the next redraw does not bring it back.
 *   3. The hall redrawn three times a second: the count is not started again and still closes
 *      at ten seconds.
 *   4. The pointer on the bar, or the focus in it: the count holds, and goes on when they leave.
 *   5. The window behind another one, or hidden: the count holds.
 *   6. A row that outranks it takes the bar: the count holds, and goes on with the right number
 *      when the bar comes back to it.
 *   7. Leaving Mods: the count stops, the row stays with a plain Dismiss (faded in, a press made
 *      it), and coming back starts a fresh ten.
 *   8. The number of updates changes mid count: the new row gets its own ten, the old deadline
 *      does not close it.
 *   9. Raised on the Dashboard: a plain Dismiss and no clock running; walking into Mods starts
 *      the count.
 *  10. The button keeps the width of its widest count while it counts, and lets it go after.
 *  11. Each second is plain text: no fade, no roll, and the button tells a screen reader not to
 *      read it out every second.
 *  12. Whatever takes the row away (a realm switch clears it) stops the clock.
 *  13. The catalog: cond.btn.dismiss.countdown is in English and pseudo with {seconds}, a
 *      number, and goPage tells the block about every walk once currentPage is the new hall.
 *
 * Prints one line per rule and exits non zero on any failure.
 *
 *     node scripts/ui/mod_updates_countdown_selftest.js
 */

"use strict";

const fs = require("fs");
const path = require("path");
const vm = require("vm");
const assert = require("assert");

const ROOT = path.resolve(__dirname, "..", "..");
const WEB = path.join(ROOT, "ValheimBakaLoader", "WebUI");
const APP = fs.readFileSync(path.join(WEB, "app.js"), "utf8").replace(/\r\n/g, "\n");
const EN = JSON.parse(fs.readFileSync(path.join(WEB, "i18n", "en.json"), "utf8")).keys;
const XX = JSON.parse(fs.readFileSync(path.join(WEB, "i18n", "xx.json"), "utf8")).keys;

function cut(from, to) {
  const a = APP.indexOf(from), b = APP.indexOf(to, a);
  assert.ok(a > 0 && b > a, "app.js no longer has " + from);
  return APP.slice(a, b);
}
const BAR = cut("const CONDITION_ORDER=", "/* The held-start condition");
const BLOCK = cut("/* MODUPD-BEGIN", "/* MODUPD-END */");

function words(cat, id, params) {
  const e = cat[id];
  assert.ok(e, id + " is not in the catalog");
  let s = e.lore !== undefined ? e.lore : e.translation;
  if (s && typeof s === "object") s = s.other;   // a plural: the "other" form serves the test
  for (const [k, v] of Object.entries(params || {})) s = s.split("{" + k + "}").join(String(v));
  return s;
}

function button(text, bar) {
  const b = { textContent: text, style: {}, attrs: {}, listeners: [], owner: bar };
  b.setAttribute = (k, v) => { b.attrs[k] = v; };
  b.addEventListener = (k, fn) => { if (k === "click") b.listeners.push(fn); };
  b.click = () => b.listeners.forEach(fn => fn());
  /* 7 px a character: wide enough to tell "(10)" from "(9)". */
  b.getBoundingClientRect = () => ({ width: 24 + 7 * b.textContent.length - 0.2 });
  return b;
}

function page(lang) {
  const H = { timer: null, intervals: 0, cleared: 0, fades: [], rolls: 0, hover: false, went: [], cat: lang === "xx" ? XX : EN };
  const body = { tag: "body" };
  const bar = { dataset: {}, shown: false, btns: {} };
  bar.removeAttribute = k => { if (k === "data-kind") delete bar.dataset.kind; if (k === "data-sev") delete bar.dataset.sev; };
  bar.matches = sel => sel === ":hover" && H.hover;
  bar.contains = el => !!el && el.owner === bar;
  Object.defineProperty(bar, "innerHTML", {
    get() { return bar._html || ""; },
    set(h) {
      bar._html = h; bar.btns = {};
      const re = /<button([^>]*)>([^<]*)<\/button>/g;
      let m;
      while ((m = re.exec(h))) {
        const id = /id="([^"]+)"/.exec(m[1]);
        const key = id ? "#" + id[1] : /data-cond-dismiss/.test(m[1]) ? "[data-cond-dismiss]" : null;
        if (key) bar.btns[key] = button(m[2], bar);
      }
    },
  });
  bar.querySelector = sel => bar.btns[sel] || null;
  const ctx = {
    console, Array, String, Object, Map,
    S: { windowActive: true },
    document: { hidden: false, activeElement: body, body },
    $: sel => (sel === "#launchHold" ? bar : null),
    esc: s => String(s),
    T: (id, p) => words(H.cat, id, p),
    reveal(el, show, opts) { el.shown = !!show; H.rolls++; if (opts && opts.done) opts.done(); },
    revealText(el, text) { H.fades.push(text); el.textContent = text; },
    goSection(k) { H.went.push(k); },
    setInterval(fn, ms) { assert.strictEqual(ms, 1000); H.timer = fn; H.intervals++; return 7; },
    clearInterval(id) { if (id === 7) { H.timer = null; H.cleared++; } },
  };
  vm.createContext(ctx);
  vm.runInContext("var currentPage='hearth';\n" + BAR + "\n" + BLOCK, ctx);
  H.ctx = ctx; H.bar = bar;
  H.run = code => vm.runInContext(code, ctx);
  H.walk = name => H.run(`currentPage=${JSON.stringify(name)}; modUpdOnPage(${JSON.stringify(name)});`);
  H.raise = n => H.run(`conditionModUpdates(${n})`);
  H.tick = (k = 1) => { for (let i = 0; i < k; i++) if (H.timer) H.timer(); };
  H.dismiss = () => bar.btns["[data-cond-dismiss]"];
  H.label = () => (H.dismiss() ? H.dismiss().textContent : null);
  H.up = () => bar.dataset.kind === "modUpdates";
  H.say = s => words(H.cat, "cond.btn.dismiss.countdown", { seconds: s });
  H.plain = () => words(H.cat, "cond.btn.dismiss");
  return H;
}

let failed = 0, ran = 0;
function rule(n, text, fn) {
  ran++;
  try { fn(); console.log(`rule ${n} ok: ${text}`); }
  catch (e) { failed++; console.log(`rule ${n} FAIL: ${text}\n    ${e.message}`); }
}

rule(1, "Review from the Dashboard closes the row, asks for Mods, and the count stays waved away", () => {
  const H = page();
  H.raise(3);
  assert.ok(H.up(), "the row was not raised");
  H.bar.btns["#cbMods"].click();
  assert.ok(!H.up() && !H.bar.shown, "Review left the row up");
  assert.deepStrictEqual(H.went, ["mods"], "Review did not take the host to Mods");
  H.walk("mods");
  H.raise(3);
  assert.ok(!H.up(), "the next redraw raised the same count again");
  assert.strictEqual(H.run("MOD_UPDATES_HIDDEN"), "3");
  assert.strictEqual(H.timer, null, "a clock runs for a row that is gone");
});

rule(2, "raised in Mods: 10 down to 1, then closed, and the count stays waved away", () => {
  const H = page();
  H.walk("mods");
  H.raise(2);
  assert.strictEqual(H.label(), H.say(10));
  const seen = [];
  for (let i = 0; i < 9; i++) { H.tick(); seen.push(H.label()); }
  assert.deepStrictEqual(seen, [9, 8, 7, 6, 5, 4, 3, 2, 1].map(H.say));
  assert.ok(H.up(), "the row closed early");
  H.tick();
  assert.ok(!H.up(), "the row did not close at 0");
  assert.strictEqual(H.run("MOD_UPDATES_HIDDEN"), "2");
  assert.strictEqual(H.timer, null, "the clock outlived the row");
  H.raise(2);
  assert.ok(!H.up(), "the same count came back after it ran out");
});

rule(3, "redraws three times a second do not start the count again", () => {
  const H = page();
  H.walk("mods");
  H.raise(4);
  for (let s = 0; s < 9; s++) { H.raise(4); H.raise(4); H.raise(4); H.tick(); }
  assert.strictEqual(H.label(), H.say(1), "a redraw put the count back");
  H.raise(4); H.tick();
  assert.ok(!H.up(), "the row did not close at ten seconds");
  assert.strictEqual(H.intervals, 1, "a redraw started a second clock");
});

rule(4, "the pointer or the focus on the bar holds the count", () => {
  const H = page();
  H.walk("mods"); H.raise(1);
  H.tick(2);
  H.hover = true; H.tick(5);
  assert.strictEqual(H.label(), H.say(8), "the count ran under the pointer");
  H.hover = false; H.tick();
  assert.strictEqual(H.label(), H.say(7));
  H.ctx.document.activeElement = H.bar.btns["#cbMods"];
  H.tick(5);
  assert.strictEqual(H.label(), H.say(7), "the count ran with the focus on the bar");
  H.ctx.document.activeElement = H.ctx.document.body;
  H.tick();
  assert.strictEqual(H.label(), H.say(6));
});

rule(5, "a window behind another one, or hidden, holds the count", () => {
  const H = page();
  H.walk("mods"); H.raise(1);
  H.ctx.S.windowActive = false; H.tick(20);
  assert.ok(H.up() && H.label() === H.say(10), "the count ran in a window nobody was looking at");
  H.ctx.S.windowActive = true; H.ctx.document.hidden = true; H.tick(20);
  assert.strictEqual(H.label(), H.say(10), "the count ran in a hidden window");
  H.ctx.document.hidden = false; H.tick();
  assert.strictEqual(H.label(), H.say(9));
});

rule(6, "a row that outranks it holds the count, and the number is right when the bar comes back", () => {
  const H = page();
  H.walk("mods"); H.raise(5);
  H.tick(3);
  H.run(`setCondition("launchHold",{sev:"warn",title:"held",msg:"held"})`);
  assert.strictEqual(H.bar.dataset.kind, "launchHold");
  H.tick(20);
  H.run(`clearCondition("launchHold")`);
  assert.ok(H.up(), "the row did not come back to the bar");
  assert.strictEqual(H.label(), H.say(7), "the count ran behind the other row, or came back with the wrong number");
  H.tick();
  assert.strictEqual(H.label(), H.say(6));
});

rule(7, "leaving Mods stops the count and the row stays with a plain Dismiss; coming back starts ten again", () => {
  const H = page();
  H.walk("mods"); H.raise(6);
  H.tick(4);
  H.walk("hearth");
  assert.ok(H.up(), "the row went with the host out of Mods");
  assert.strictEqual(H.label(), H.plain());
  assert.deepStrictEqual(H.fades, [H.plain()], "the walk out did not fade the plain word in");
  assert.strictEqual(H.timer, null, "the clock kept running outside Mods");
  assert.strictEqual(H.dismiss().style.minWidth, "", "the plain Dismiss kept the count's width");
  H.raise(6);
  assert.strictEqual(H.label(), H.plain(), "a redraw outside Mods started the count");
  H.walk("mods");
  assert.strictEqual(H.label(), H.say(10), "walking back in did not start a fresh ten");
  H.tick(10);
  assert.ok(!H.up());
});

rule(8, "a new number of updates gets its own ten; the old deadline does not close it", () => {
  const H = page();
  H.walk("mods"); H.raise(2);
  H.tick(7);
  H.raise(3);
  assert.strictEqual(H.label(), H.say(10), "the new row kept the old count");
  H.tick(3);
  assert.ok(H.up(), "the old deadline closed the new row");
  H.tick(7);
  assert.ok(!H.up());
  assert.strictEqual(H.run("MOD_UPDATES_HIDDEN"), "3");
});

rule(9, "raised on the Dashboard: plain Dismiss, no clock; walking into Mods starts the count", () => {
  const H = page();
  H.raise(2);
  assert.strictEqual(H.label(), H.plain());
  assert.strictEqual(H.timer, null, "a clock runs outside Mods");
  H.walk("mods");
  assert.strictEqual(H.label(), H.say(10));
  assert.ok(H.fades.includes(H.say(10)), "the count's first words did not fade in on the walk");
  H.walk("mods");
  H.tick();
  assert.strictEqual(H.label(), H.say(9), "a second press on Mods started the count again");
});

rule(10, "the button keeps its widest count's width while it counts, in English and pseudo", () => {
  for (const lang of ["en", "xx"]) {
    const H = page(lang);
    H.walk("mods"); H.raise(2);
    const widest = 24 + 7 * H.say(10).length + "px";
    assert.strictEqual(H.dismiss().style.minWidth, widest, lang + ": the button is not held at its widest count");
    H.tick(2);
    H.raise(2);   // a redraw builds the button again
    assert.strictEqual(H.dismiss().style.minWidth, widest, lang + ": a redraw lost the width");
    assert.strictEqual(H.label(), H.say(8), lang + ": the count's words are wrong");
  }
});

rule(11, "each second is plain text, with no fade and no roll, and not read out", () => {
  const H = page();
  H.walk("mods"); H.raise(2);
  const fades = H.fades.length, rolls = H.rolls;
  H.tick(5);
  assert.strictEqual(H.fades.length, fades, "a second faded its number in");
  assert.strictEqual(H.rolls, rolls, "a second rolled the bar");
  assert.strictEqual(H.dismiss().attrs["aria-live"], "off", "the live bar reads the button out every second");
  assert.ok(!/\.animate\(|reveal\(/.test(BLOCK.slice(BLOCK.indexOf("function modUpdTick"), BLOCK.indexOf("function modUpdPaint"))),
    "the tick animates something");
});

rule(12, "whatever takes the row away stops the clock, and a row raised again is a new row", () => {
  /* The realm switch clears the row straight through clearCondition: the next second stops
     the clock, and the next realm's row with the same number, raised before that second, still
     starts at ten rather than inheriting the old count. */
  const H = page();
  H.walk("mods"); H.raise(2);
  H.tick(4);
  H.run(`MOD_UPDATES_HIDDEN=null; clearCondition("modUpdates");`);   // what the realm switch does
  H.raise(2);
  assert.strictEqual(H.label(), H.say(10), "the next realm's row inherited the old count");
  H.run(`MOD_UPDATES_HIDDEN=null; clearCondition("modUpdates");`);
  H.tick();
  assert.strictEqual(H.timer, null, "the clock outlived the row");
  /* The roads of the row's own (no updates left, Dismiss, Review) stop it at once. */
  for (const road of ["conditionModUpdates(0)", "dismiss", "review"]) {
    const G = page();
    G.walk("mods"); G.raise(2); G.tick();
    if (road === "dismiss") G.dismiss().click();
    else if (road === "review") G.bar.btns["#cbMods"].click();
    else G.run(road);
    assert.strictEqual(G.timer, null, road + " left the clock running");
    assert.ok(!G.up(), road + " left the row up");
  }
});

rule(13, "the catalog carries the countdown words, and goPage tells the block about every walk", () => {
  for (const [name, cat] of [["en.json", EN], ["xx.json", XX]]) {
    const e = cat["cond.btn.dismiss.countdown"];
    assert.ok(e, name + " has no cond.btn.dismiss.countdown");
    const text = e.lore || e.translation;
    assert.ok(/\{seconds\}/.test(text), name + ": the words do not carry {seconds}");
    assert.deepStrictEqual(e.params, { seconds: "number" }, name + ": seconds is not a number");
  }
  const at = APP.indexOf("function goPage(name){"), go = APP.slice(at, APP.indexOf("\n}\n", at));
  const set = go.indexOf("currentPage=name;"), hook = go.indexOf("modUpdOnPage(name)");
  assert.ok(set > 0 && hook > set, "goPage does not tell the countdown about the walk after currentPage is set");
});

console.log(failed ? `mod updates countdown selftest: ${failed} rule(s) FAILED` : `mod updates countdown selftest: ${ran} rules pass`);
process.exit(failed ? 1 : 0);
