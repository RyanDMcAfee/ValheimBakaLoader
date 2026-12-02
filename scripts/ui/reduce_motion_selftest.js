/* Reduce motion (1.3.4, issue 37): one switch, one policy, and a window that really holds still.
 *
 * WHY THIS EXISTS. A host ran BakaLoader over a remote desktop and the link lagged worse the
 * longer it ran. Every automatic park (the window behind another, minimized, the Windows
 * animation setting read once at launch) missed them, because a window watched over a link is
 * in front and visible the whole time. So there is a switch, saved as reduceMotion, and it and
 * the Windows setting are ONE policy: applyMotion() puts html.still on, the stylesheet stops every
 * endless animation and the log line slide by it, and the fire holds one frame. The quiet ways
 * that goes wrong, each a rule here:
 *
 *   1. A new endless animation in app.css with no html.still twin keeps a patch of the window
 *      changing forever. The stylesheet is enumerated, the same way the idle list is.
 *   2. A window saved still that queues a fire frame anyway: before userprefs.get answers
 *      (the host's first frame hint, BAKA_STILL), or after initUpkeep has read the switch.
 *   3. On then off while the Dashboard shows: one still frame, then ONE loop, never two, even
 *      on a fast double click.
 *   4. A still fire wiped by a resize: setting the canvas size clears it, and a still fire has
 *      no next frame to paint it back (scripts/ui/reduce_motion_probe.js reads the pixels).
 *   5. The Windows setting flipping while the window is open does what the switch does, through
 *      either spelling of the media query listener.
 *   6. Clicking any other App switch writes reduceMotion back as it stands, because every switch
 *      on the tab posts one payload; and with the read failed nothing is written at all.
 *   7. (the probe) the row fits at 1024x680 in the pseudo locale.
 *   8. The window going behind another and coming back while still queues no frame.
 *
 * Every function is the real one, lifted out of app.js and run against a fake canvas. Prints
 * one line per rule and exits non zero on the first failure.
 *
 *     node scripts/ui/reduce_motion_selftest.js [app.js] [app.css] [index.html]
 */

"use strict";

const fs = require("fs");
const path = require("path");
const assert = require("assert");
const vm = require("vm");

const ROOT = path.join(__dirname, "..", "..");
const APP = process.argv[2] || path.join(ROOT, "ValheimBakaLoader", "WebUI", "app.js");
const CSS = process.argv[3] || path.join(ROOT, "ValheimBakaLoader", "WebUI", "app.css");
const PAGE = process.argv[4] || path.join(ROOT, "ValheimBakaLoader", "WebUI", "index.html");

const SOURCE = fs.readFileSync(APP, "utf8").replace(/\r\n/g, "\n");
const STYLE = fs.readFileSync(CSS, "utf8").replace(/\r\n/g, "\n");
const HTML = fs.readFileSync(PAGE, "utf8").replace(/\r\n/g, "\n");

let passed = 0;
const failures = [];

function test(name, body) {
  try {
    body();
    passed++;
    console.log("  ok   " + name);
  } catch (problem) {
    failures.push(name);
    console.log("  FAIL " + name);
    console.log("       " + (problem && problem.message ? problem.message : problem));
  }
}

/* A function that opens at the left margin and closes at the left margin. */
function fn(opening) {
  const from = SOURCE.indexOf(opening);
  assert.ok(from >= 0, "app.js no longer holds " + JSON.stringify(opening));
  const to = SOURCE.indexOf("\n}", from);
  assert.ok(to > from, JSON.stringify(opening) + " no longer closes at the left margin");
  return SOURCE.slice(from, to) + "\n}";
}

/* A statement that closes at the left margin with the given closer. */
function block(opening, closer) {
  const from = SOURCE.indexOf(opening);
  assert.ok(from >= 0, "app.js no longer holds " + JSON.stringify(opening));
  const to = SOURCE.indexOf("\n" + closer, from);
  assert.ok(to > from, JSON.stringify(opening) + " no longer closes with " + closer);
  return SOURCE.slice(from, to) + "\n" + closer;
}

function line(opening) {
  const from = SOURCE.indexOf(opening);
  assert.ok(from >= 0, "app.js no longer holds " + JSON.stringify(opening));
  return SOURCE.slice(from, SOURCE.indexOf("\n", from));
}

function between(open, close) {
  const from = SOURCE.indexOf(open);
  const to = SOURCE.indexOf(close, from);
  assert.ok(from >= 0 && to > from, "app.js no longer holds the block " + open + " .. " + close);
  return SOURCE.slice(from, to + close.length);
}

/* ------------------------------------------------------------------ the fake page */

function classes(set) {
  return {
    toggle(c, on) { if (on === undefined) on = !set.has(c); if (on) set.add(c); else set.delete(c); return !!on; },
    add(c) { set.add(c); },
    remove(c) { set.delete(c); },
    contains: c => set.has(c),
  };
}

/* opts.hint: the host's BAKA_STILL. opts.os: Windows' animation effects off at launch.
   opts.oldMq: a media query list with only addListener. */
function dashboard(opts) {
  opts = opts || {};
  const queued = [];
  let nextRaf = 0;
  let maxQueued = 0;
  const painted = { frames: 0 };
  const html = new Set(), body = new Set();
  const handlers = {};
  const mqListeners = [];
  const mq = { matches: !!opts.os };
  if (opts.oldMq) mq.addListener = cb => mqListeners.push(cb);
  else mq.addEventListener = (type, cb) => { if (type === "change") mqListeners.push(cb); };
  const ctx = {
    clearRect() { painted.frames++; },
    createRadialGradient() { return { addColorStop() {} }; },
    fillRect() {}, beginPath() {}, arc() {}, fill() {}, setTransform() {},
    set fillStyle(v) {}, set globalAlpha(v) {}, set globalCompositeOperation(v) {},
    set shadowColor(v) {}, set shadowBlur(v) {},
  };
  const rect = { width: 130, height: 160 };
  let w = 300, h = 150;            // a fresh canvas's own size, before the first fit
  const cv = {
    isConnected: true,
    getContext: () => ctx,
    getBoundingClientRect: () => ({ width: rect.width, height: rect.height }),
    get width() { return w; }, set width(v) { w = v; },
    get height() { return h; }, set height(v) { h = v; },
  };
  let observer = null;
  const sandbox = {
    S: { windowActive: true },
    currentPage: "hearth",
    window: {
      BAKA_STILL: opts.hint === true ? true : undefined,
      devicePixelRatio: 1,
      matchMedia: () => mq,
      addEventListener() {},
    },
    document: {
      hidden: false,
      documentElement: { classList: classes(html) },
      body: { classList: classes(body) },
      getElementById: id => (id === "hearthFlame" ? cv : null),
      addEventListener() {},
    },
    ResizeObserver: class { constructor(cb) { observer = cb; } observe() {} },
    performance: { now: () => sandbox.clock },
    clock: 1000,
    requestAnimationFrame(cb) {
      const id = ++nextRaf;
      queued.push({ id, cb });
      maxQueued = Math.max(maxQueued, queued.length);
      return id;
    },
    cancelAnimationFrame(id) { const i = queued.findIndex(q => q.id === id); if (i >= 0) queued.splice(i, 1); },
    Native: { on(event, cb) { handlers[event] = cb; } },
    Math,
  };
  vm.createContext(sandbox);
  const code = [
    line("var MOTION_STILL="),
    fn("function revealReduced(){"),
    "var FLAME_READY=false;",
    "var " + line("const FLAME_VW=").slice("const ".length),
    block("const FLAME_PAL={", "};"),
    line("const FLAME={"),
    line("const FLAME_FRAME_MS="),
    line("const flameNow="),
    fn("function flamePal(){"),
    fn("function flameSpawn(){"),
    fn("function flameResize(){"),
    fn("function flameStep(s){"),
    fn("function flameFrame(ts){"),
    fn("function flameShouldRun(){"),
    fn("function flameTick(){"),
    fn("function flameSetState(state){"),
    fn("function flameStill(){"),
    fn("function flameInit(){"),
    block('Native.on("window.active",d=>{', "});"),
    "flameInit();",
    between("/* MOTION-BEGIN", "/* MOTION-END */"),
    "this.FLAME=FLAME; this.flameShouldRun=flameShouldRun; this.flameTick=flameTick;",
    "this.flameSetState=flameSetState; this.applyMotion=applyMotion; this.setReduceMotion=setReduceMotion;",
  ].join("\n");
  vm.runInContext(code, sandbox, { filename: "app.js#motion" });
  sandbox.frame = ts => {
    const q = queued.shift();
    assert.ok(q, "no animation frame was asked for");
    sandbox.clock = ts;
    q.cb(ts);
  };
  sandbox.queued = queued;
  sandbox.maxQueued = () => maxQueued;
  sandbox.painted = painted;
  sandbox.html = html;
  sandbox.body = body;
  sandbox.handlers = handlers;
  sandbox.mq = mq;
  sandbox.flipOs = on => { mq.matches = on; mqListeners.forEach(cb => cb({ matches: on })); };
  sandbox.mqListeners = mqListeners;
  sandbox.rect = rect;
  sandbox.resize = () => { assert.ok(observer, "the canvas has no ResizeObserver"); observer([]); };
  sandbox.cv = cv;
  return sandbox;
}

/* ------------------------------------------------------------------ 1. the css */

function cssRules() {
  const noComments = STYLE.replace(/\/\*[\s\S]*?\*\//g, "");
  return [...noComments.matchAll(/([^{}]+)\{([^{}]*)\}/g)];
}
const selectors = text => text.split(",").map(s => s.trim().replace(/\s+/g, " "));

function stillRules() {
  const out = new Map();
  for (const r of cssRules())
    for (const sel of selectors(r[1]))
      if (sel.startsWith("html.still ")) out.set(sel.slice("html.still ".length), (out.get(sel.slice("html.still ".length)) || "") + ";" + r[2]);
  return out;
}

test("1. every infinite animation in app.css has an html.still rule that stops it", () => {
  const still = stillRules();
  assert.ok(still.size > 0, "app.css holds no html.still rule");
  const missing = [];
  const names = new Set();
  for (const r of cssRules()) {
    const anim = /(?:^|;)\s*animation\s*:([^;]*)/.exec(r[2]);
    if (!anim || !/\binfinite\b/.test(anim[1])) continue;
    const name = /^\s*([A-Za-z][\w-]*)/.exec(anim[1]);
    if (name) names.add(name[1]);
    for (const sel of selectors(r[1])) {
      if (sel.startsWith("@")) continue;
      const body = still.get(sel);
      if (!body || !/(?:^|;)\s*animation\s*:\s*none\s*(?:;|$)/.test(body)) missing.push(sel);
    }
  }
  console.log("         stopped: " + [...names].sort().join(", "));
  assert.deepStrictEqual(missing, [], "endless animations html.still does not stop");
  for (const want of ["emberW", "lmSweep", "hbsweep", "blink", "saveCfgPulse", "chevEmber", "ringEmber"])
    assert.ok(names.has(want), want + " is no longer an infinite animation this rule saw");
});

test("1. the log line slide stops too", () => {
  const still = stillRules();
  assert.ok(/(?:^|;)\s*animation\s*:\s*none/.test(still.get(".term .ln") || ""), ".term .ln still slides in under html.still");
  /* Same selector plus html.still always outweighs the rule it stops, whatever the order; this
     pins that each one IS the same selector with the prefix, not a looser spelling of it. */
  assert.ok(/\.term \.ln\{[^}]*animation:lnIn/.test(STYLE), "the line slide this stops is gone or renamed");
});

test("1. where the motion says something, a still stand in says it", () => {
  const still = stillRules();
  assert.ok(/outline:2px solid/.test(still.get("#saveCfgBtn.pulse") || ""), "Save Config loses its unsaved mark under html.still");
  for (const bar of [".lm-bar.indeterminate .lm-fill", ".holdbar .hbprog.indet i", ".modprog .hbprog.indet i"]) {
    const body = still.get(bar) || "";
    assert.ok(/width:100%/.test(body) && /opacity:\.45/.test(body), bar + " is a stuck sliver under html.still, not a full faint bar");
  }
});

test("1. the first frame hint puts html.still on before app.js runs", () => {
  const head = HTML.slice(0, HTML.indexOf("</head>"));
  assert.ok(/if \(window\.BAKA_STILL === true\) document\.documentElement\.classList\.add\("still"\);/.test(head),
    "index.html's head no longer reads BAKA_STILL");
});

/* ------------------------------------------------------------------ 2. at launch */

test("2. saved still: no fire frame is queued at launch, one still frame is painted", () => {
  const h = dashboard({ hint: true });
  assert.strictEqual(h.maxQueued(), 0, "a frame was queued before userprefs.get answered");
  assert.strictEqual(h.queued.length, 0);
  assert.ok(h.painted.frames >= 1, "the still fire was never painted");
  assert.ok(h.html.has("still"), "html.still is off at launch with the hint set");
  assert.strictEqual(h.FLAME.reduced, true);
});

test("2. and still none after initUpkeep reads the switch on", () => {
  const h = dashboard({ hint: true });
  const before = h.painted.frames;
  h.setReduceMotion(true);
  assert.strictEqual(h.maxQueued(), 0, "initUpkeep's read queued a frame");
  assert.strictEqual(h.painted.frames, before, "the same answer painted the fire again");
  assert.ok(h.html.has("still"));
});

test("2. a stale hint gives way to the saved answer: the loop runs and html.still is off", () => {
  const h = dashboard({ hint: true });
  h.setReduceMotion(false);
  assert.strictEqual(h.queued.length, 1, "the fire did not start once the saved answer said off");
  assert.ok(!h.html.has("still"), "html.still stayed on after the saved answer said off");
});

test("2. no hint and no Windows setting: the fire burns from launch", () => {
  const h = dashboard();
  assert.strictEqual(h.queued.length, 1);
  assert.ok(!h.html.has("still"));
});

test("2. initUpkeep draws the switch from the read and hands it to the one setter", () => {
  const up = fn("async function initUpkeep(){");
  assert.ok(up.includes('setT("tReduceMotion",!!up.ReduceMotion);'), "the switch is not drawn from the saved answer");
  assert.ok(up.includes("setReduceMotion(!!up.ReduceMotion);"), "the saved answer does not reach the window");
  assert.ok(up.includes('if(!loaded) setT("tReduceMotion",MOTION_STILL);'), "with the read failed the switch disagrees with the window");
  assert.ok(up.includes('$("#tReduceMotion").addEventListener("click",()=>{setReduceMotion(swOn("tReduceMotion"));save();});'),
    "the switch does not move the window and save");
});

/* ------------------------------------------------------------------ 3. on, off, on, off */

test("3. on then off on the Dashboard: one still frame, then the loop, and it is one loop", () => {
  const h = dashboard();
  h.frame(1000 + 34);
  assert.strictEqual(h.queued.length, 1);
  let before = h.painted.frames;
  h.setReduceMotion(true);
  assert.strictEqual(h.queued.length, 0, "the pending frame was not cancelled");
  assert.strictEqual(h.painted.frames, before + 1, "going still did not paint exactly one frame");
  assert.ok(h.html.has("still"));
  const t0 = h.FLAME.t;
  h.clock = 90000;                    // a long still spell
  before = h.painted.frames;
  h.setReduceMotion(false);
  assert.strictEqual(h.painted.frames, before + 1, "coming back did not draw at once");
  assert.strictEqual(h.FLAME.t - t0, 1, "the still spell was stepped through on the way back");
  assert.strictEqual(h.queued.length, 1, "coming back did not start exactly one loop");
  assert.ok(!h.html.has("still"));
});

test("3. a fast double click never leaves two loops", () => {
  const h = dashboard();
  for (let i = 0; i < 6; i++) {
    h.setReduceMotion(i % 2 === 0);
    assert.ok(h.queued.length <= 1, "two frames queued after click " + (i + 1));
  }
  assert.strictEqual(h.queued.length, 1);
  h.setReduceMotion(false);           // the same answer twice
  assert.strictEqual(h.queued.length, 1, "a repeated off started a second loop");
  assert.strictEqual(h.maxQueued(), 1, "at some point two frames were queued");
});

test("3. server states while still: one still frame each, nothing queued", () => {
  const h = dashboard({ hint: true });
  for (const state of ["kindling", "burning", "smoldering", "crashed", "cold"]) {
    const before = h.painted.frames;
    h.flameSetState(state);
    assert.strictEqual(h.painted.frames, before + 1, state + " did not paint one still frame");
    assert.strictEqual(h.queued.length, 0, state + " queued a frame while still");
  }
});

/* ------------------------------------------------------------------ 4. resize */

test("4. still: a resize that changes the backing size paints one frame and queues none", () => {
  const h = dashboard({ hint: true });
  let before = h.painted.frames;
  h.resize();                         // same size: nothing to repaint
  assert.strictEqual(h.painted.frames, before, "a resize to the same size painted");
  h.rect.width = 180; h.rect.height = 220;   // maximize
  h.resize();
  assert.strictEqual(h.painted.frames, before + 1, "the still fire was left wiped after a resize");
  assert.strictEqual(h.queued.length, 0);
  assert.strictEqual(h.cv.width, 180);
  before = h.painted.frames;
  h.window.devicePixelRatio = 1.25;   // Text size Large: the zoom raises the pixel ratio
  h.resize();
  assert.strictEqual(h.painted.frames, before + 1, "a Text size change left the still fire wiped");
  assert.strictEqual(h.queued.length, 0);
});

test("4. burning: a resize paints nothing outside the frame cap", () => {
  const h = dashboard();
  const before = h.painted.frames;
  h.rect.width = 200; h.rect.height = 240;
  h.resize();
  assert.strictEqual(h.painted.frames, before, "the live loop got an extra frame from a resize");
  assert.strictEqual(h.queued.length, 1);
});

/* ------------------------------------------------------------------ 5. Windows setting */

test("5. Windows animation effects off while open: same as the switch, no restart", () => {
  const h = dashboard();
  assert.strictEqual(h.mqListeners.length, 1, "nothing listens for the Windows setting");
  const before = h.painted.frames;
  h.flipOs(true);
  assert.ok(h.html.has("still"), "html.still did not follow the Windows setting");
  assert.strictEqual(h.queued.length, 0, "the fire kept its frame");
  assert.strictEqual(h.painted.frames, before + 1, "no still frame was painted");
  h.flipOs(false);
  assert.ok(!h.html.has("still"));
  assert.strictEqual(h.queued.length, 1, "the fire did not come back with the setting");
});

test("5. with the switch on, Windows turning effects back on leaves the window still", () => {
  const h = dashboard({ os: true });
  assert.ok(h.html.has("still"));
  h.setReduceMotion(true);
  h.flipOs(false);
  assert.ok(h.html.has("still"), "the switch lost to the Windows setting");
  assert.strictEqual(h.queued.length, 0);
});

test("5. an older media query list with only addListener does not throw and still listens", () => {
  const h = dashboard({ oldMq: true });
  assert.strictEqual(h.mqListeners.length, 1, "addListener was not used");
  h.flipOs(true);
  assert.ok(h.html.has("still"));
  assert.strictEqual(h.queued.length, 0);
});

/* ------------------------------------------------------------------ 6. the one payload */

function saver(loaded, on) {
  const posted = [];
  const sandbox = {
    loaded,
    rpc: (method, params) => { posted.push({ method, params }); return { then() {} }; },
    swOn: id => on.has(id),
    detailedLogSaved: () => false,
    bepSaved: () => ({}),
    renderStartWinNote: () => {},
    Object,
  };
  vm.createContext(sandbox);
  vm.runInContext(line("  const save=()=>loaded&&rpc(").trim().replace(/^const save=/, "this.save="), sandbox);
  sandbox.posted = posted;
  return sandbox;
}

test("6. every switch on the App tab posts one payload, and it carries ReduceMotion as it stands", () => {
  const s = saver(true, new Set(["tReduceMotion", "tStartMin"]));
  s.save();
  assert.strictEqual(s.posted.length, 1);
  assert.strictEqual(s.posted[0].method, "userprefs.save");
  assert.strictEqual(s.posted[0].params.prefs.ReduceMotion, true, "a click on another switch writes reduceMotion off");
  const off = saver(true, new Set(["tStartMin"]));
  off.save();
  assert.strictEqual(off.posted[0].params.prefs.ReduceMotion, false);
  /* And the App tab's other switches all save through that one function. */
  const up = fn("async function initUpkeep(){");
  for (const id of ["tStartWin", "tStartMin", "tShareStats", "tPlainTerms", "tAutoUpdMods", "tNoProxy", "tIPv4"]) {
    const wire = new RegExp('\\$\\("#' + id + '"\\)\\??\\.addEventListener\\("click",(save\\)|\\(\\)=>\\{[^\\n]*save\\(\\))');
    assert.ok(wire.test(up), id + " no longer saves through the one payload");
  }
});

test("6. with the read failed, clicking the switch writes nothing", () => {
  const s = saver(false, new Set(["tReduceMotion"]));
  s.save();
  assert.strictEqual(s.posted.length, 0, "a save went out from a card painted from no answer");
});

/* ------------------------------------------------------------------ 8. behind another window */

test("8. behind another window and back, while still: no frame is queued", () => {
  const h = dashboard({ hint: true });
  h.handlers["window.active"]({ active: false });
  assert.ok(h.body.has("idle"));
  assert.strictEqual(h.queued.length, 0);
  h.handlers["window.active"]({ active: true });
  assert.ok(!h.body.has("idle"));
  assert.strictEqual(h.queued.length, 0, "coming back to the front started the fire on a still window");
  assert.strictEqual(h.maxQueued(), 0);
});

console.log("");
console.log(passed + " passed, " + failures.length + " failed");
process.exit(failures.length ? 1 : 0);
