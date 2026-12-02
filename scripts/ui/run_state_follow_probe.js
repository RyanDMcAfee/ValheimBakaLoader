#!/usr/bin/env node
/*
  Issue 36-2 (1.3.4), driven in a real browser: every open surface that greys an action while a
  server is up follows the server state, with no reopen.

  WHY THIS EXISTS. The tester stopped the server from the header and the dialogs and menus that
  had opened while it ran kept their grey buttons: Install in the Gale review, Remove in the
  remove confirm, Switch off in a row menu. Each surface read the state once, when it opened, and
  the host reopened it to get the answer back. Whether a dialog keeps its ticks, its typed boxes
  and the keyboard through that change is about the DOM a browser holds, which the node selftest
  cannot see, so this drives the real page against a stand-in host and fires the host's own
  events (server.status, servers.changed) at it.

  Asked, for each surface open while the server runs:
    * the realm chip menu: Rename, Archive and Delete stay grey through Stopping (with the still
      stopping tip) and come back on Stopped without a reopen; Starting greys them again, and a
      crash (Running straight to Stopped) and a fast restart land right.
    * a Mods row menu: Switch off greys in place on Starting and comes back on Stopped.
    * the tick bar: Switch off ticked and Switch on ticked follow with no redraw of the hall.
    * the remove confirm: the guard is asked again on every change, Remove stays off on Stopping
      and while a realm on a shared install holds the folder, comes on at Stopped, and a stale
      answer landing after a newer one changes nothing. The two boxes keep the host's choice,
      the keyboard stays where it was, the dialog is never drawn again, and a double click on
      Remove sends one request.
    * the needs dialog: Install and its warning follow; ticks, focus and the dialog stay; a realm
      on its own install starting changes nothing; a double click on Install sends one request.
    * the Gale review: Install is on at the FIRST open after a stop (the reopen bug), then the
      warning and Install follow while it is open, ticks and focus kept; a realm on a shared
      install greys it through servers.changed.
    * the palette: a rite that needs a running server follows.
    * the same status said twice does nothing: no hook, no host call, no change in a dialog.
    * nothing open: a run of changes throws nothing and opens nothing.

  Prints one line per check, then TOTAL n, and exits non zero when n is not 0.

  node scripts/ui/run_state_follow_probe.js
*/
"use strict";

const http = require("http");
const fs = require("fs");
const path = require("path");

const ROOT = path.resolve(__dirname, "..", "..", "ValheimBakaLoader", "WebUI");

const TYPES = {
  ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8", ".json": "application/json; charset=utf-8",
  ".svg": "image/svg+xml", ".png": "image/png", ".woff2": "font/woff2",
};

function playwright() {
  const tries = ["playwright", path.join(process.env.APPDATA || "", "npm", "node_modules", "playwright")];
  for (const where of tries) {
    try { return require(where); } catch (_) { /* next */ }
  }
  throw new Error("playwright was not found");
}

function serve() {
  return new Promise(resolve => {
    const server = http.createServer((req, res) => {
      const asked = decodeURIComponent((req.url || "/").split("?")[0]);
      const file = path.resolve(ROOT, "." + (asked === "/" ? "/index.html" : asked));
      if (!file.startsWith(ROOT)) { res.writeHead(403).end(); return; }
      fs.readFile(file, (err, body) => {
        if (err) { res.writeHead(404).end(); return; }
        res.writeHead(200, { "content-type": TYPES[path.extname(file).toLowerCase()] || "application/octet-stream" });
        res.end(body);
      });
    });
    server.listen(0, "127.0.0.1", () => resolve({ server, port: server.address().port }));
  });
}

/* A host that answers what the page is told to expect and {} to everything else, writes down
   what it was asked, and can fire its own events. window.__answers[method] is {delay, result};
   window.__queue[method], when it holds anything, answers the next call first, so two questions
   in flight can be answered in the opposite order to the one they were asked in. */
const STUB = `(() => {
  const listeners = [];
  window.__calls = []; window.__answers = {}; window.__queue = {};
  window.chrome = window.chrome || {};
  window.chrome.webview = {
    addEventListener: (k, fn) => { if (k === "message") listeners.push(fn); },
    postMessage: m => { if (m.id == null) return;
      window.__calls.push(m.method);
      const q = window.__queue[m.method];
      const a = (q && q.length) ? q.shift() : window.__answers[m.method];
      const result = a ? (typeof a.result === "function" ? a.result(m.params) : a.result) : {};
      setTimeout(() => listeners.forEach(fn => fn({ data: { id: m.id, ok: true, result } })), a ? a.delay || 0 : 0); },
  };
  window.__emit = (event, data) => listeners.forEach(fn => fn({ data: { event, data } }));
})()`;

const MODS = n => Array.from({ length: n }, (_, i) => ({
  FullName: "Owner-Package" + i, ModName: "Package" + i, Author: "Owner", InstalledVersion: "1.0." + i, LatestVersion: "1.0." + i,
  UpdateAvailable: false, installedUtc: "2026-10-20T10:00:00Z", modUpdatedUtc: "2026-10-01T10:00:00Z",
}));

/* The follow as the host side stores it: two mods to add, both ticked, held by who is named. */
function galeState(heldBy) {
  const row = name => ({ name, kind: "add", untickedFrom: null, profileVersion: "1.0.0", serverVersion: null, downgrade: false, ticked: true });
  const rows = [row("Owner-First"), row("Owner-Second")];
  return { profile: "Alpha", following: true, id: "ab12CD", feed: "gale", lastApproved: null, unticked: [], heldBy: heldBy || null,
    check: { seq: 1, at: "2026-10-27T10:00:00Z", ok: true, statusId: null, updatedAt: "2026-10-26T09:00:00Z", due: true,
      addCount: rows.length, updateCount: 0, skipped: 0, onlyHereCount: 0, configChanges: 0, rows } };
}

(async () => {
  const { server, port } = await serve();
  const { chromium } = playwright();
  const browser = await chromium.launch({ headless: true });
  let failures = 0;
  const say = (bad, line) => { console.log((bad ? "FAIL " : "ok   ") + line); if (bad) failures++; };

  try {
    const page = await browser.newPage({ viewport: { width: 1024, height: 680 } });
    const errors = [];
    page.on("pageerror", e => errors.push(String(e && e.message || e)));
    await page.addInitScript(STUB);
    await page.addInitScript(`window.__mods = ${MODS.toString()};`);
    await page.goto("http://127.0.0.1:" + port + "/index.html", { waitUntil: "load" });
    await page.waitForTimeout(700);

    const wait = ms => page.waitForTimeout(ms);
    const answer = (method, result, delay) => page.evaluate(([m, r, d]) => { window.__answers[m] = { delay: d || 0, result: r }; }, [method, result, delay || 0]);
    const servers = (alpha, beta) => ({ event: "servers.changed", data: [
      { name: "Alpha", status: alpha, running: alpha !== "Stopped", playersOnline: 0, active: true, archived: false },
      { name: "Beta", status: beta || "Stopped", running: (beta || "Stopped") !== "Stopped", playersOnline: 0, active: false, archived: false }] });
    const status = s => ({ event: "server.status", data: { profile: "Alpha", status: s, canStart: s === "Stopped", canStop: s === "Running" } });
    /* The host posts server.status and servers.changed together, in that order. */
    const both = (s, beta) => [status(s), servers(s, beta)];
    const fire = (events, then) => page.evaluate(([evs, fn]) => {
      for (const e of evs) window.__emit(e.event, e.data);
      return fn ? (0, eval)("(" + fn + ")")() : null;
    }, [events, then ? then.toString() : null]);
    const calls = () => page.evaluate(() => window.__calls.slice());

    await page.evaluate(m => {
      S.profileName = "Alpha";
      S.modsScanned = true; S.modsScanning = false; S.modsUpdating = false;
      document.querySelector('[data-page="mods"]').click();
      S.mods = window.__mods(4); S.modRowStatus = {};
      renderMods();
    });
    await answer("mods.scan", MODS(4));
    await fire(both("Running"));
    await wait(150);

    /* ---------- 1. the realm chip menu ---------- */
    const chip = () => page.evaluate(() => {
      const open = document.getElementById("ctxMenu").classList.contains("open");
      const item = label => [...document.querySelectorAll("#ctxMenu .ci")].find(c => c.textContent.includes(label));
      const r = item(T("realm.menu.rename")), d = item(T("realm.menu.delete"));
      return { open, rename: r && r.classList.contains("disabled"), del: d && d.classList.contains("disabled"), tip: r && r.title,
        same: document.getElementById("ctxMenu").__mark === 1 };
    });
    const words = await page.evaluate(() => ({ stopping: T("mods.menu.toggle.tip.stopping"), stopFirst: T("realm.menu.stop_first.tip"),
      running: T("mods.menu.toggle.tip.running"), saveWorld: "save_world" }));
    await page.evaluate(() => { serverChipMenu("Alpha", 300, 200); });
    let c = await chip();
    say(!c.open || !c.rename || !c.del, "chip menu     open while Running: Rename and Delete grey");
    await fire(both("Stopping"));
    c = await chip();
    say(!c.open || !c.rename || c.tip !== words.stopping, "chip menu     Stopping: still grey, and the tip says it is still stopping  (" + c.tip + ")");
    await fire(both("Stopped"));
    c = await chip();
    say(!c.open || c.rename || c.del, "chip menu     Stopped: Rename and Delete come on with no reopen");
    await fire(both("Starting"));
    c = await chip();
    say(!c.open || !c.rename || c.tip !== words.stopFirst, "chip menu     Starting: grey again, with the stop first tip");
    await fire(both("Running"));
    await fire([status("Stopped"), servers("Stopped")]);
    c = await chip();
    say(!c.open || c.rename, "chip menu     a crash (Running straight to Stopped) lands on");
    await fire([...both("Stopping"), ...both("Stopped"), ...both("Starting")]);
    c = await chip();
    say(!c.open || !c.rename, "chip menu     a fast restart (Stopping, Stopped, Starting) ends grey");
    /* A Beta that starts on its own install moves nothing in Alpha's menu, and an entry waiting
       for its second click keeps waiting through a change that moved none of its gates. */
    await page.evaluate(() => { document.getElementById("ctxMenu").__mark = 1; });
    await fire(both("Stopped"));
    await page.evaluate(() => { document.getElementById("ctxMenu").firstElementChild.__mark = 1; });
    await fire([servers("Stopped", "Running")]);
    const kept = await page.evaluate(() => document.getElementById("ctxMenu").firstElementChild.__mark === 1);
    c = await chip();
    say(!c.open || c.rename || !kept, "chip menu     another realm starting leaves this menu as it was, not drawn again");
    await fire([servers("Stopped", "Stopped")]);
    await page.evaluate(() => ctxClose());

    /* ---------- 2. a Mods row menu ---------- */
    await answer("mods.configs", { files: [] });
    const disableWord = await page.evaluate(() => T("mods.menu.disable"));
    const rowMenu = () => page.evaluate(label => {
      const it = [...document.querySelectorAll("#ctxMenu .ci")].find(x => x.textContent.includes(label));
      return { open: document.getElementById("ctxMenu").classList.contains("open"), grey: !!it && it.classList.contains("disabled"), tip: it && it.title, found: !!it };
    }, disableWord);
    await page.evaluate(() => {
      const tr = document.querySelector("#modTable tr[data-key]");
      tr.dispatchEvent(new MouseEvent("contextmenu", { bubbles: true, cancelable: true, clientX: 420, clientY: 300 }));
    });
    await wait(100);
    let rm = await rowMenu();
    say(!rm.open || !rm.found || rm.grey, "row menu      open while Stopped: Switch off is on");
    await fire(both("Starting"));
    rm = await rowMenu();
    say(!rm.open || !rm.grey || rm.tip !== words.running, "row menu      Starting: Switch off greys in place, with the running tip");
    await fire(both("Running")); await fire(both("Stopping"));
    rm = await rowMenu();
    say(!rm.open || !rm.grey || rm.tip !== words.stopping, "row menu      Stopping: still grey, and says it is still stopping");
    await fire(both("Stopped"));
    rm = await rowMenu();
    say(!rm.open || rm.grey, "row menu      Stopped: Switch off is on again, menu still open");
    await page.evaluate(() => ctxClose());

    /* ---------- 3. the tick bar ---------- */
    await page.evaluate(() => {
      S.modTicks = new Set([S.mods[0].FullName, S.mods[1].FullName]); S.mods[1].disabled = true;
      renderModTickBar();
      window.__renders = 0;
      const was = window.renderMods;
      window.renderMods = function () { window.__renders++; return was.apply(this, arguments); };
    });
    const bar = () => page.evaluate(() => {
      const off = document.querySelector('#modTickBar [data-mod-bulk="off"]'), on = document.querySelector('#modTickBar [data-mod-bulk="on"]');
      return { off: off.disabled, on: on.disabled, tip: off.title, renders: window.__renders };
    });
    await fire(both("Running"));
    let b = await bar();
    say(!b.off || !b.on || b.tip !== words.running, "tick bar      Running: both switches grey with the running tip");
    await fire(both("Stopping"));
    b = await bar();
    say(!b.off || b.tip !== words.stopping, "tick bar      Stopping: still grey, the tip says it is still stopping");
    await fire(both("Stopped"));
    b = await bar();
    say(b.off || b.on || b.renders !== 0, "tick bar      Stopped: both switches come on with no redraw of the hall  (" + b.renders + " redraws)");
    await page.evaluate(() => { S.modTicks = new Set(); S.mods[1].disabled = false; renderModTickBar(); });

    /* ---------- 4. the remove confirm ---------- */
    await answer("mods.findConfigs", ["BepInEx/config/Owner.Package0.cfg"]);
    await answer("mods.dependents", [{ fullName: "Owner-Package3", displayName: "Owner-Package3" }]);
    await answer("mods.removeGuard", { blockedBy: "Alpha" });
    await fire(both("Running"));
    await page.evaluate(() => { removeModFlow(S.mods[0]); });
    await page.waitForSelector("#modalBg.open #mOk", { timeout: 3000 });
    const remove = () => page.evaluate(() => {
      const m = document.querySelector("#modalBg .modal");
      const warn = [...m.querySelector(".mbody").children].find(x => x.classList.contains("mwarn"));
      return { ok: m.querySelector("#mOk").disabled, warn: warn ? warn.textContent : "", inc: m.querySelector("#mIncCfg").checked,
        dep: m.querySelector("#mDepAll").checked, focus: document.activeElement && document.activeElement.id, same: m.__mark === 1 };
    });
    let rv = await remove();
    say(!rv.ok || !rv.warn.includes("Alpha"), "remove        open while Running: Remove off, the line names Alpha");
    await page.evaluate(() => {
      const m = document.querySelector("#modalBg .modal");
      m.__mark = 1;
      m.querySelector("#mIncCfg").checked = false;
      m.querySelector("#mDepAll").checked = true;
      m.querySelector("#mDepAll").focus();
    });
    let asked = (await calls()).filter(x => x === "mods.removeGuard").length;
    await fire(both("Stopping"));
    await wait(150);
    rv = await remove();
    const askedStopping = (await calls()).filter(x => x === "mods.removeGuard").length;
    say(!rv.ok || askedStopping <= asked, "remove        Stopping: the guard is asked again and Remove stays off");
    await answer("mods.removeGuard", { blockedBy: null });
    await fire(both("Stopped"));
    await wait(350);
    rv = await remove();
    say(rv.ok || rv.warn, "remove        Stopped: Remove comes on and the line goes, with no reopen");
    say(rv.inc || !rv.dep || rv.focus !== "mDepAll" || !rv.same,
      "remove        the boxes keep the host's choice, the keyboard stays, the dialog is not drawn again  (inc " + rv.inc + ", dep " + rv.dep + ", focus " + rv.focus + ")");
    await answer("mods.removeGuard", { blockedBy: "Alpha" });
    const greyAtOnce = await fire(both("Starting"), () => document.querySelector("#modalBg #mOk").disabled);
    say(!greyAtOnce, "remove        Starting: Remove greys at once, before the host side answers");
    await wait(150);
    await fire(both("Running"));
    await wait(150);
    /* A realm on a shared install still holds the folder after this one stops. */
    await answer("mods.removeGuard", { blockedBy: "Beta" });
    await fire(both("Stopped", "Running"));
    await wait(350);
    rv = await remove();
    say(!rv.ok || !rv.warn.includes("Beta"), "remove        shared install: Alpha stops while Beta runs, Remove stays off and the line names Beta");
    await answer("mods.removeGuard", { blockedBy: null });
    await fire([servers("Stopped", "Stopped")]);
    await wait(350);
    rv = await remove();
    say(rv.ok || rv.warn, "remove        shared install: Beta stops (servers.changed), Remove comes on");
    /* The answer to the Stopped question lands after the answer to the newer Starting one. */
    await fire(both("Running"));
    await wait(150);
    /* Each change is two events (server.status, then servers.changed), so the two questions the
       Stopped change asks are the late ones; the Starting change asks the truth and hears it first. */
    await answer("mods.removeGuard", { blockedBy: "Alpha" }, 50);
    await page.evaluate(() => { window.__queue["mods.removeGuard"] = [{ delay: 600, result: { blockedBy: null } }, { delay: 600, result: { blockedBy: null } }]; });
    await fire([...both("Stopped"), ...both("Starting")]);
    await wait(900);
    rv = await remove();
    say(!rv.ok || !rv.warn.includes("Alpha"), "remove        a stale answer landing late does not turn Remove back on");
    await answer("mods.removeGuard", { blockedBy: null });
    await fire(both("Stopped"));
    await wait(350);
    await answer("mods.remove", { Removed: true, mod: "Owner-Package0" }, 100);
    await page.evaluate(() => { document.querySelector("#modalBg #mDepAll").checked = false; });
    const before = (await calls()).filter(x => x === "mods.remove").length;
    await page.dblclick("#modalBg #mOk");
    await wait(600);
    const removes = (await calls()).filter(x => x === "mods.remove").length - before;
    say(removes !== 1, "remove        a double click on Remove sends one request  (" + removes + ")");
    await wait(400);

    /* ---------- 5. the needs dialog ---------- */
    await fire(both("Running"));
    await page.evaluate(() => { modDepsDialog("Owner-Package0", [{ fullName: "Core-Lib", name: "Lib", state: "missing" }, { fullName: "Other-Lib", name: "Other", state: "missing" }]); });
    await page.waitForSelector("#modalBg.open #mOk", { timeout: 3000 });
    const deps = () => page.evaluate(() => {
      const m = document.querySelector("#modalBg .modal");
      const warn = [...m.querySelector(".mbody").children].find(x => x.classList.contains("mwarn"));
      const boxes = [...m.querySelectorAll("input[data-dep]")].map(x => x.checked);
      return { ok: m.querySelector("#mOk").disabled, warn: !!warn, boxes, focus: document.activeElement && document.activeElement.getAttribute("data-dep"), same: m.__mark === 1 };
    });
    let dv = await deps();
    say(!dv.ok || !dv.warn, "needs         open while Running: Install off, the warning there");
    await page.evaluate(() => {
      const m = document.querySelector("#modalBg .modal");
      m.__mark = 1;
      const boxes = m.querySelectorAll("input[data-dep]");
      boxes[0].click();
      boxes[1].focus();
    });
    await fire(both("Stopping"));
    dv = await deps();
    say(!dv.ok, "needs         Stopping: Install stays off");
    await fire(both("Stopped"));
    await wait(350);
    dv = await deps();
    say(dv.ok || dv.warn, "needs         Stopped: Install comes on and the warning rolls away");
    say(dv.boxes[0] || !dv.boxes[1] || dv.focus !== "1" || !dv.same, "needs         the ticks and the keyboard stay, the dialog is not drawn again  (" + dv.boxes.join(",") + ", focus " + dv.focus + ")");
    await fire([servers("Stopped", "Running")]);
    await wait(100);
    dv = await deps();
    say(dv.ok || dv.warn, "needs         another realm on its own install starting changes nothing here");
    await fire(both("Starting"));
    await wait(350);
    dv = await deps();
    say(!dv.ok || !dv.warn, "needs         Starting: Install off and the warning back");
    await fire(both("Stopped", "Stopped"));
    await wait(350);
    await answer("mods.addFromUrl", { Installed: true, Version: "1.0.0" }, 100);
    const addsBefore = (await calls()).filter(x => x === "mods.addFromUrl").length;
    await page.dblclick("#modalBg #mOk");
    await wait(800);
    const adds = (await calls()).filter(x => x === "mods.addFromUrl").length - addsBefore;
    say(adds !== 1, "needs         a double click on Install sends one request for the one ticked row  (" + adds + ")");
    await wait(300);

    /* ---------- 6. the Gale review ---------- */
    await answer("gale.configs", { profile: "Alpha", heldBy: null, configs: { ok: true, files: [], added: 0, changed: 0, same: 0, skipped: 0 } });
    await fire(both("Running"));
    await page.evaluate(s => { GALE = s; GALE_BOX_OPEN = false; }, galeState("Alpha"));
    await answer("gale.get", galeState(null));
    await fire(both("Stopped"));
    await wait(250);
    await page.evaluate(() => { galeDialog(); });
    await page.waitForSelector("#modalBg.open #galeInstall", { timeout: 3000 });
    await wait(250);
    const gale = () => page.evaluate(() => {
      const m = document.querySelector("#modalBg .modal");
      const warn = [...m.querySelector(".mbody").children].find(x => x.classList.contains("mwarn"));
      const boxes = [...m.querySelectorAll("input[data-gale-row]")].map(x => x.checked);
      return { off: m.querySelector("#galeInstall").disabled, warn: warn ? warn.textContent : "", boxes,
        focus: document.activeElement && document.activeElement.getAttribute("data-gale-row"), same: m.__mark === 1 };
    });
    let gv = await gale();
    say(gv.off || gv.warn, "gale review   stopped after walking into Mods while it ran: Install is on at the FIRST open");
    await page.evaluate(() => {
      const m = document.querySelector("#modalBg .modal");
      m.__mark = 1;
      const boxes = m.querySelectorAll("input[data-gale-row]");
      boxes[1].click();
      boxes[0].focus();
    });
    await answer("gale.get", galeState("Alpha"));
    const galeAtOnce = await fire(both("Starting"), () => document.querySelector("#modalBg #galeInstall").disabled);
    say(!galeAtOnce, "gale review   Starting: Install greys at once, before the host side answers");
    await wait(350);
    gv = await gale();
    say(!gv.off || !gv.warn.includes("Alpha"), "gale review   Running: Install off, the line names Alpha");
    await fire(both("Running"));
    await answer("gale.get", galeState(null));
    await fire(both("Stopped"));
    await wait(350);
    gv = await gale();
    say(gv.off || gv.warn, "gale review   Stopped: Install comes on and the line goes, with no reopen");
    say(!gv.boxes[0] || gv.boxes[1] || gv.focus !== "Owner-First" || !gv.same,
      "gale review   the ticks and the keyboard stay, the dialog is not drawn again  (" + gv.boxes.join(",") + ", focus " + gv.focus + ")");
    await answer("gale.get", galeState("Beta"));
    await fire([servers("Stopped", "Running")]);
    await wait(350);
    gv = await gale();
    say(!gv.off || !gv.warn.includes("Beta"), "gale review   shared install: Beta starting greys Install here (servers.changed)");
    await answer("gale.get", galeState(null));
    await fire([servers("Stopped", "Stopped")]);
    await wait(350);
    gv = await gale();
    say(gv.off || gv.warn, "gale review   shared install: Beta stopping brings Install back");

    /* ---------- 7. the same status twice ---------- */
    const quiet = await page.evaluate(() => {
      const m = document.querySelector("#modalBg .modal");
      let moved = 0;
      const ob = new MutationObserver(list => { moved += list.length; });
      ob.observe(m, { childList: true, subtree: true, attributes: true, characterData: true });
      window.__hooks = 0;
      const was = window.runStateChanged;
      window.runStateChanged = function () { window.__hooks++; return was.apply(this, arguments); };
      const n = window.__calls.length;
      window.__emit("server.status", { profile: "Alpha", status: "Stopped", canStart: true, canStop: false });
      window.__emit("servers.changed", [
        { name: "Alpha", status: "Stopped", running: false, playersOnline: 0, active: true, archived: false },
        { name: "Beta", status: "Stopped", running: false, playersOnline: 0, active: false, archived: false }]);
      return new Promise(res => setTimeout(() => { ob.disconnect(); window.runStateChanged = was;
        res({ moved, hooks: window.__hooks, calls: window.__calls.slice(n).filter(x => x === "gale.get" || x === "mods.removeGuard").length }); }, 300));
    });
    say(quiet.hooks || quiet.calls || quiet.moved, "same status   said twice: no hook, no host call, nothing in the dialog changes  (" + quiet.hooks + ", " + quiet.calls + ", " + quiet.moved + ")");
    await page.evaluate(() => modalClose());

    /* ---------- 8. the palette ---------- */
    await fire(both("Running"));
    await page.evaluate(() => openPal());
    const pal = () => page.evaluate(() => document.querySelector('.pitem[data-cmd="save_world"]').classList.contains("disabled"));
    let pv = await pal();
    say(pv, "palette       Running: Save world is on");
    await fire(both("Stopped"));
    pv = await pal();
    say(!pv, "palette       Stopped: Save world greys while the palette is open");
    await fire(both("Running"));
    pv = await pal();
    say(pv, "palette       Running again: Save world comes back");
    await page.evaluate(() => closePal());

    /* ---------- 9. nothing open ---------- */
    errors.length = 0;
    await page.evaluate(() => { try { ctxClose(); } catch (_) {} try { modalClose(); } catch (_) {} });
    for (const s of ["Stopping", "Stopped", "Starting", "Running", "Stopped"]) await fire(both(s, s === "Running" ? "Running" : "Stopped"));
    await wait(300);
    const calm = await page.evaluate(() => ({ modal: document.getElementById("modalBg").classList.contains("open"),
      menu: document.getElementById("ctxMenu").classList.contains("open") }));
    say(errors.length || calm.modal || calm.menu, "nothing open  a run of changes throws nothing and opens nothing" + (errors.length ? "  << " + errors.slice(0, 2).join(" | ") : ""));
  } catch (e) {
    say(true, "the probe itself threw: " + (e && e.stack || e));
  } finally {
    await browser.close();
    server.close();
  }
  console.log("TOTAL " + failures);
  process.exit(failures ? 1 : 0);
})();
