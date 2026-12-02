/* Open surfaces follow the server state (1.3.4, issue 36-2), the cheap half.
 *
 * WHY THIS EXISTS. Every menu, bar and dialog that greys an action while a server is up read the
 * state once, when it opened. A host who stopped the server from the header found Install still
 * grey in the Gale review and reopened it to get it back. One hook now runs on every real change
 * of the realm's status and of any realm's run state, and each gated surface hands it a way to
 * set its gates again in place. The quiet ways that regresses: a new gated surface that never
 * names its gate, a hook that runs on every repeat of the same status (flicker, round trips), a
 * list from the host that bypasses the comparison, a surface that throws and stops the rest, and
 * a late answer to an earlier question overwriting a newer one. The browser probe beside this
 * (run_state_follow_probe.js) drives the surfaces themselves; this drives the RUNSTATE block out
 * of app.js with stand-ins and holds the wiring in place.
 *
 *   1. setServers: the hook runs when any realm's status or run state moved, never for the same
 *      list, never for a new stopped realm, and the chips are drawn either way.
 *   2. runStateChanged: each surface is asked on its own, a throw in one does not stop the rest,
 *      and a menu, palette or dialog that is not open (or names no gate) is not touched.
 *   3. runStateTip: still stopping says so; anything else keeps the caller's own words.
 *   4. applyState runs the hook on a real change only, and both of the host's realm lists go
 *      through setServers.
 *   5. Every gated surface names its gate: the chip and row menus, the needs dialog, the Gale
 *      review, and the remove confirm through confirmModal; disableOk is asked as a function.
 *   6. A late answer to an earlier question is dropped (the remove guard and the Gale hold), and
 *      the Gale hold lays the fresh answer over the dialog without touching its ticks.
 *   7. The catalog carries the still stopping sentence, with no long dash.
 *
 *     node scripts/ui/run_state_follow_selftest.js
 */

"use strict";

const fs = require("fs");
const path = require("path");
const assert = require("assert");
const vm = require("vm");

const ROOT = path.join(__dirname, "..", "..");
const WEB = path.join(ROOT, "ValheimBakaLoader", "WebUI");
const APP = fs.readFileSync(path.join(WEB, "app.js"), "utf8").replace(/\r\n/g, "\n");
const KEYS = JSON.parse(fs.readFileSync(path.join(WEB, "i18n", "en.json"), "utf8")).keys || {};

let passed = 0;
const failures = [];
function test(name, body) {
  try { body(); passed++; console.log("  ok   " + name); }
  catch (problem) {
    failures.push(name);
    console.log("  FAIL " + name);
    console.log("       " + (problem && problem.message ? problem.message : problem));
  }
}
function between(from, to) {
  const a = APP.indexOf(from);
  assert.ok(a >= 0, "app.js no longer carries " + from);
  const b = APP.indexOf(to, a + from.length);
  assert.ok(b > a, "app.js no longer carries " + to + " after " + from);
  return APP.slice(a, b);
}
function fnBody(head) {
  const a = APP.indexOf(head);
  assert.ok(a >= 0, "app.js no longer carries " + head);
  return APP.slice(a, APP.indexOf("\n}", a) + 2);
}
function T(id) {
  const e = KEYS[id];
  if (!e || typeof e.lore !== "string") throw new Error("the catalog has no sentence for " + id);
  return e.lore;
}

/* The RUNSTATE block with every surface it reaches stood in for, each one counting its calls. */
function page(opts) {
  opts = opts || {};
  const seen = [];
  const surface = name => () => { seen.push(name); if ((opts.throws || []).includes(name)) throw new Error(name + " threw"); };
  const context = {
    S: { servers: opts.servers || [] }, T, seen,
    renderServerChips: () => seen.push("chips"),
    renderModTickBar: surface("tickbar"),
    redrawContextMenu: surface("menu"),
    updatePalGating: surface("palette"),
    galeHeldRefresh: surface("gale"),
    modalIsOpen: () => !!opts.modal,
    CTX_STATE: !!opts.menu,
    palOpen: !!opts.palette,
    MODAL_GATE: opts.gate === undefined ? surface("dialog") : opts.gate,
  };
  vm.createContext(context);
  vm.runInContext(between("/* RUNSTATE-BEGIN", "/* RUNSTATE-END */"), context, { filename: "app.js#runstate" });
  for (const name of ["runStateChanged", "setServers", "runStateTip"])
    assert.strictEqual(typeof context[name], "function", name + " did not come out of app.js");
  return context;
}
const realm = (name, status) => ({ name, status, running: status !== "Stopped", active: name === "Alpha" });
const hooks = p => p.seen.filter(x => x === "tickbar").length;

test("1. setServers: a moved realm runs the hook, the same list does not, and the chips are drawn either way", () => {
  const p = page({ servers: [realm("Alpha", "Running"), realm("Beta", "Stopped")] });
  p.setServers([realm("Alpha", "Running"), realm("Beta", "Stopped")]);
  assert.strictEqual(hooks(p), 0, "the same list ran the hook");
  assert.strictEqual(p.seen.filter(x => x === "chips").length, 1, "the chips were not drawn");
  p.setServers([realm("Alpha", "Stopping"), realm("Beta", "Stopped")]);
  assert.strictEqual(hooks(p), 1, "Running to Stopping on the realm on screen did not run the hook");
  p.setServers([realm("Alpha", "Stopping"), realm("Beta", "Running")]);
  assert.strictEqual(hooks(p), 2, "another realm starting (a shared install holds its plugins) did not run the hook");
  p.setServers([realm("Alpha", "Stopping"), realm("Beta", "Running"), realm("Gamma", "Stopped")]);
  assert.strictEqual(hooks(p), 2, "a new stopped realm ran the hook");
  p.setServers([realm("alpha", "Stopping"), realm("BETA", "Running"), realm("Gamma", "Stopped"), realm("Delta", "Running")]);
  assert.strictEqual(hooks(p), 3, "a new running realm did not run the hook, or a name's case read as a move");
  p.setServers(null);
  assert.strictEqual(p.S.servers.length, 4, "a list that is not one replaced the realms");
});

test("2. runStateChanged: each surface on its own, a throw stops nothing, a closed surface is not touched", () => {
  const all = page({ menu: true, palette: true, modal: true });
  all.runStateChanged();
  assert.deepStrictEqual(all.seen, ["tickbar", "menu", "palette", "dialog", "gale"], "not every surface was asked, or not in order");
  const shut = page({});
  shut.runStateChanged();
  assert.deepStrictEqual(shut.seen, ["tickbar", "gale"], "a closed menu, palette or dialog was touched");
  const noGate = page({ modal: true, gate: null });
  assert.doesNotThrow(() => noGate.runStateChanged(), "an open dialog that names no gate threw");
  for (const bad of ["tickbar", "menu", "palette", "dialog", "gale"]) {
    const p = page({ menu: true, palette: true, modal: true, throws: [bad] });
    assert.doesNotThrow(() => p.runStateChanged(), bad + " throwing escaped the hook");
    assert.strictEqual(p.seen.length, 5, bad + " throwing stopped the surfaces after it");
  }
});

test("3. runStateTip: still stopping says so, anything else keeps the caller's words", () => {
  const p = page({});
  assert.strictEqual(p.runStateTip("Stopping", "x"), T("mods.menu.toggle.tip.stopping"));
  for (const s of ["Running", "Starting", "Stopped", undefined, null]) assert.strictEqual(p.runStateTip(s, "x"), "x", String(s));
});

test("4. applyState runs the hook on a real change only, and both realm lists go through setServers", () => {
  const apply = fnBody("function applyState(st){");
  assert.ok(apply.includes("if(prev!==st.status){try{runStateChanged();}catch(_){}}"), "applyState does not run the hook on a change, or runs it unguarded");
  assert.strictEqual(apply.split("runStateChanged(").length - 1, 1, "applyState runs the hook more than once");
  assert.ok(/Native\.on\("servers\.changed",d=>\{if\(Array\.isArray\(d\)\) setServers\(d\);\}\);/.test(APP), "servers.changed does not go through setServers");
  assert.ok(fnBody("async function refreshServers(){").includes("setServers(r)"), "servers.list does not go through setServers");
  assert.ok(!/S\.servers=(r|d);/.test(APP), "a realm list from the host is written without the comparison");
});

test("5. every gated surface names its gate", () => {
  assert.ok(fnBody("function serverChipMenu(name,x,y){").includes("ctxOpen(x,y,name,items,()=>serverChipMenu(name,x,y),true);"), "the chip menu does not follow the state");
  assert.ok(fnBody("function serverChipMenu(name,x,y){").includes('runStateTip(s.status,T("realm.menu.stop_first.tip"))'), "the chip menu does not say still stopping");
  assert.ok(fnBody("function modRowMenu(e){").includes("ctxOpen(x,y,mod.FullName,modRowItems(mod),again,true);"), "the row menu does not follow the state");
  const ctx = fnBody("function ctxOpen(x,y,head,items,again,followsState){");
  assert.ok(ctx.includes("CTX_STATE=!!followsState&&!!CTX_REDRAW;"), "ctxOpen does not keep whether the menu follows the state");
  assert.ok(ctx.includes('if(ctxEl.classList.contains("open")&&ctxEl._drawn===drawn) return;'), "a menu with nothing changed is drawn again");
  assert.ok(fnBody("function ctxClose(){").includes("CTX_STATE=false;"), "a closed menu still follows the state");
  const open = fnBody("function modalOpen(html,again,gate){");
  assert.ok(open.includes('MODAL_GATE=typeof gate==="function"?gate:null;'), "modalOpen does not keep the dialog's gate");
  assert.ok(fnBody("function modalClose(){").includes("MODAL_GATE=null;"), "a closed dialog keeps its gate");
  assert.ok(fnBody("function modDepsDialog(who,needs){").includes("again,gate);"), "the needs dialog names no gate or no rebuilder");
  assert.ok(between("function galeDialog(){", "\n/* A row's").includes("modalOpen(galeDialogHtml(GALE_DLG_ST||st),again,galeDialogGate);"), "the Gale review names no gate");
  const confirm = fnBody("function confirmModal(title,bodyHtml,okLabel,onOk,opts){");
  assert.ok(confirm.includes('typeof o.disableOk==="function"?o.disableOk():o.disableOk'), "disableOk is not asked as a function");
  assert.ok(confirm.includes("again,gate);"), "confirmModal does not hand its gate to modalOpen");
  const remove = between("async function removeModFlow(mod){", "\nasync function doRemoveMod(");
  assert.ok(remove.includes("},{disableOk:running,onRunState});"), "the remove confirm does not follow the state");
  assert.ok(remove.includes("if(running()) return;"), "a press reads the hold the dialog opened with");
  /* Nothing in the hook draws a dialog again: that is what would lose ticks, typing and focus. */
  assert.ok(!between("/* RUNSTATE-BEGIN", "/* RUNSTATE-END */").includes("redrawOpenModal"), "the hook draws the open dialog again");
});

test("6. a late answer to an earlier question is dropped, and the Gale hold leaves the ticks alone", () => {
  const remove = between("async function removeModFlow(mod){", "\nasync function doRemoveMod(");
  assert.ok(remove.includes("const seq=++guardSeq;") && remove.includes("if(seq!==guardSeq||!live()) return;"), "the remove guard keeps a stale answer");
  assert.ok(remove.includes('Native.call("mods.removeGuard",{fullName:mod.FullName}).catch(()=>null)'), "the guard asked again can toast a failure");
  const held = between("let GALE_HELD_SEQ=0;", "\n/* The review's run state gates");
  assert.ok(held.includes("const seq=++GALE_HELD_SEQ;") && held.includes("if(seq!==GALE_HELD_SEQ||!st||!isActiveProfile(st.profile)) return;"), "the Gale hold keeps a stale answer");
  assert.ok(held.includes("GALE_DLG_ST=Object.assign({},GALE_DLG_ST,{heldBy:held});") && held.includes("GALE_CFG=Object.assign({},GALE_CFG,{heldBy:held});"), "the fresh hold is not laid over the dialog's and the Configs part's state");
  assert.ok(!/GALE_(MOD|CFG)_TICKS=/.test(held), "the Gale hold touches the ticks");
  assert.ok(!/gale\.check/.test(held), "the Gale hold makes a trip to Gale");
});

test("7. the catalog carries the still stopping sentence", () => {
  const s = T("mods.menu.toggle.tip.stopping");
  assert.ok(s.length > 10 && ![...s].some(ch => ch.charCodeAt(0) === 0x2013 || ch.charCodeAt(0) === 0x2014), "the sentence is missing or carries a long dash");
});

console.log(failures.length
  ? "run state follow selftest: " + failures.length + " FAILED, " + passed + " passed"
  : "run state follow selftest: all " + passed + " rules pass");
process.exit(failures.length ? 1 : 0);
