#!/usr/bin/env node
/*
  Issues 35 and 36 (1.3.4), measured in a real browser at the 1024x680 minimum.

  WHY THIS EXISTS. Issue 35: installing from Hexium, from the Gale review's row or from Add from
  link, threw the toasts up to a dialog, down, and up again, because every dialog that opened
  carried the toasts on screen to its buttons. Issue 36: the Gale line opened from a Mods hall
  scrolled down the table stood far above the rows on screen, behind the head that sticks, and
  the mod updates row gained a countdown in its Dismiss button. All of it is about where the
  browser puts a box and when, which the node selftests cannot see.

  A stand-in host answers each call after 300 ms, the way a real one takes its time, and a
  sampler reads the toast stack on every painted frame.

  Asked:
    * Add from link with a hexium.gg link, the consent, a double click on its OK: the stack never
      moves up while a toast stands in it, the toast fired by each OK is born at the foot, one
      install request goes out and one fetching toast shows.
    * The Gale review, Install from Hexium on a row, the consent, OK, and the review coming back:
      nothing moves up, the toast fired by OK is born at the foot, no toast covers the review's
      buttons once the ones in their way have gone, a toast fired mid review clears its buttons,
      and after the review closes a toast stands at the foot (app bottom minus 42 px).
    * The same with the install failing: the failure toast stays where it was born.
    * Held still (the Windows setting emulated): a toast's coming and going is a plain fade and
      the stack has no slide; the Gale line opens with no roll.
    * The Gale line opened from a hall scrolled to the foot of a long table, English and pseudo:
      it stands inside the head, inside the window, above the first row on screen, nothing
      covers its middle, the page does not scroll sideways, and a row brought into view lands
      below the taller head.
    * The mod updates row raised in Mods, English and pseudo: Dismiss counts, its width does not
      change from one second to the next, and its words are not cut.
  Screenshots (BAKA_SHOTS, or the notes folder's shots/B2): the Gale line open while scrolled,
  and the countdown button, in English.

  Prints one line per check, then TOTAL n, and exits non zero when n is not 0.

  node scripts/ui/toast_travel_probe.js
*/
"use strict";

const http = require("http");
const fs = require("fs");
const path = require("path");

const ROOT = path.resolve(__dirname, "..", "..", "ValheimBakaLoader", "WebUI");
const SHOTS = process.env.BAKA_SHOTS || path.resolve(__dirname, "..", "..", "..", "ValheimBakaLoader-134-notes", "shots", "B2");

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

/* A host that answers what the page is told to expect (window.__answers, method to
   {delay, result}) and {} to everything else, and writes down what it was asked. */
const STUB = `(() => {
  const listeners = [];
  window.__calls = []; window.__answers = {};
  window.chrome = window.chrome || {};
  window.chrome.webview = {
    addEventListener: (k, fn) => { if (k === "message") listeners.push(fn); },
    postMessage: m => { if (m.id == null) return;
      window.__calls.push(m.method);
      const a = window.__answers[m.method];
      const result = a ? (typeof a.result === "function" ? a.result(m.params) : a.result) : {};
      setTimeout(() => listeners.forEach(fn => fn({ data: { id: m.id, ok: true, result } })), a ? a.delay : 0); },
  };
})()`;

/* Reads the stack on every painted frame. Each toast is named once, on the first frame it is
   seen; the stack's bottom edge is what moves when the lift is written. */
function startSampler() {
  window.__frames = []; window.__pid = 0;
  const box = document.getElementById("toasts");
  const app = document.getElementById("app");
  const tick = () => {
    if (!window.__sampling) return;
    const kids = [...box.children];
    kids.forEach(t => { if (!t.dataset.pid) t.dataset.pid = String(++window.__pid); });
    const btns = document.querySelector(".modal-bg.open:not(.reveal-ghost) .modal .mbtns");
    const b = btns ? btns.getBoundingClientRect() : null;
    window.__frames.push({
      t: performance.now(), bottom: box.getBoundingClientRect().bottom, floor: app.getBoundingClientRect().bottom - 42,
      kids: kids.map(t => ({ pid: t.dataset.pid, out: t.classList.contains("out"), text: t.textContent, r: t.getBoundingClientRect().toJSON() })),
      btns: b ? { top: b.top, bottom: b.bottom, left: b.left, right: b.right } : null,
    });
    requestAnimationFrame(tick);
  };
  window.__sampling = true;
  requestAnimationFrame(tick);
}

/* What the frames say: moves up with a toast standing in the stack, where each toast of
   interest was born, and whether a toast that was not leaving sat on the dialog's buttons. */
function readFrames(frames, born) {
  const up = [], births = {}, covers = [];
  for (let i = 1; i < frames.length; i++) {
    const a = frames[i - 1], b = frames[i];
    const shared = a.kids.some(x => b.kids.some(y => y.pid === x.pid));
    if (shared && b.bottom < a.bottom - 0.5) up.push(Math.round(a.bottom) + " to " + Math.round(b.bottom));
  }
  const seen = new Set();
  for (const f of frames) {
    for (const k of f.kids) {
      if (seen.has(k.pid)) continue;
      seen.add(k.pid);
      for (const w of born) if (k.text.includes(w) && !(w in births)) births[w] = Math.round(f.bottom - f.floor);
    }
    if (f.btns) for (const k of f.kids) {
      if (k.out) continue;
      const r = k.r, b = f.btns;
      if (r.top < b.bottom && r.bottom > b.top && r.left < b.right && r.right > b.left) covers.push(f.t);
    }
  }
  return { up, births, covers };
}

const MODS = n => Array.from({ length: n }, (_, i) => ({
  FullName: "Owner-Package" + i, ModName: "Package" + i, Author: "Owner", InstalledVersion: "1.0." + i, LatestVersion: "1.0." + i,
  UpdateAvailable: false, installedUtc: "2026-10-20T10:00:00Z", modUpdatedUtc: "2026-10-01T10:00:00Z",
}));

function plant(n) {
  try { modalClose(); } catch (_) { /* none */ }
  /* Scanned already, so walking in does not start a scan whose answer would replace these rows. */
  S.modsScanned = true; S.modsScanning = false; S.modsUpdating = false;
  document.querySelector('[data-page="mods"]').click();
  S.mods = window.__mods(n); S.modRowStatus = {};
  renderMods();
}

function galeState(withHexRow) {
  const rows = [{ name: "Owner-Plain", kind: "add", untickedFrom: null, profileVersion: "1.0.0", serverVersion: null, downgrade: false, ticked: true }];
  if (withHexRow) rows.push({ name: "Owner-OnHexium", kind: "add", untickedFrom: null, profileVersion: "1.2.3", serverVersion: null,
    downgrade: false, ticked: false, notAvailable: true, hexium: "exact", goneKind: "noPackage" });
  return { profile: S.profileName, following: true, id: "ab12CD", feed: "gale", lastApproved: null, unticked: [], heldBy: null,
    check: { seq: 1, at: "2026-10-27T10:00:00Z", ok: true, statusId: null, updatedAt: "2026-10-26T09:00:00Z", due: true,
      addCount: rows.length, updateCount: 0, skipped: 0, onlyHereCount: 0, configChanges: 0, rows } };
}

(async () => {
  const { server, port } = await serve();
  const { chromium } = playwright();
  const browser = await chromium.launch({ headless: true });
  let failures = 0;
  const shots = [];
  const say = (bad, line) => { console.log((bad ? "FAIL " : "ok   ") + line); if (bad) failures++; };

  try {
    const page = await browser.newPage({ viewport: { width: 1024, height: 680 } });
    await page.addInitScript(STUB);
    await page.addInitScript(`window.__mods = ${MODS.toString()};`);
    await page.goto("http://127.0.0.1:" + port + "/index.html", { waitUntil: "load" });
    await page.waitForTimeout(700);
    const pseudo = JSON.parse(fs.readFileSync(path.join(ROOT, "i18n", "xx.json"), "utf8"));
    fs.mkdirSync(SHOTS, { recursive: true });

    const PAY = { NeedsConsent: true, Owner: "Owner", Name: "OnHexium", Version: "1.2.3", FileSize: 120000, Token: "t", Dependencies: [] };
    const answers = (installed) => page.evaluate(([pay, ok, mods]) => {
      window.__answers = {
        "mods.addFromUrl": { delay: 300, result: pay },
        "mods.hexiumPrepare": { delay: 300, result: pay },
        "mods.installFromHexium": { delay: 300, result: ok ? { Installed: true, Owner: "Owner", Name: "OnHexium", Version: "1.2.3" }
          : { Installed: false, Error: "The download was refused." } },
        "mods.scan": { delay: 300, result: mods },
        "gale.rescan": { delay: 300, result: null },
      };
      window.__calls = [];
    }, [PAY, installed, MODS(3)]);
    const words = await page.evaluate(() => ({ add: T("mods.add.fetching.toast"), hex: T("mods.hexium.fetching.toast"),
      fail: T("mods.hexium.failed.toast", { detail: "The download was refused." }).slice(0, 20) }));

    /* ---------- Add from link: hexium.gg, the consent, a double click on OK ---------- */
    await page.evaluate(plant, 3);
    await answers(true);
    await page.evaluate(startSampler);
    await page.evaluate(() => addModFlow());
    await page.waitForTimeout(250);
    await page.fill("#mModUrl", "https://hexium.gg/valheim/owner/onhexium");
    await page.click("#mOk");
    await page.waitForSelector("#modalBg.open #mOk", { timeout: 3000 });
    await page.waitForTimeout(400);
    await page.dblclick("#mOk");
    await page.waitForTimeout(1500);
    let fr = await page.evaluate(() => { window.__sampling = false; return window.__frames; });
    let calls = await page.evaluate(() => window.__calls);
    let r = readFrames(fr, [words.add, words.hex]);
    say(r.up.length, "add from link  no toast moves up while it stands" + (r.up.length ? "  << " + r.up.slice(0, 3).join(", ") : ""));
    say(r.births[words.add] !== 0, "add from link  the Add dialog's fetching toast is born at the foot  (" + r.births[words.add] + " px off)");
    say(r.births[words.hex] !== 0, "add from link  the consent's fetching toast is born at the foot  (" + r.births[words.hex] + " px off)");
    const installs = calls.filter(c => c === "mods.installFromHexium").length;
    const hexToasts = new Set(fr.flatMap(f => f.kids.filter(k => k.text.includes(words.hex)).map(k => k.pid))).size;
    say(installs !== 1 || hexToasts !== 1, "add from link  a double click on OK: " + installs + " install request(s), " + hexToasts + " fetching toast(s)");

    /* ---------- The Gale review: Install from Hexium on a row, then the review back ---------- */
    for (const installed of [true, false]) {
      await page.evaluate(plant, 3);
      await page.waitForTimeout(5400);   // the toasts of the walk before have gone
      await answers(installed);
      await page.evaluate(`window.__galeLeft = () => (${galeState.toString()})(false);`);
      await page.evaluate(() => { window.__answers["gale.rescan"].result = () => ({ state: window.__galeLeft() }); });
      await page.evaluate(`GALE = (${galeState.toString()})(true); galeDialog();`);
      await page.waitForTimeout(400);
      await page.evaluate(startSampler);
      await page.click("#modalBg [data-gale-hexium]");
      await page.waitForSelector("#modalBg.open #mOk", { timeout: 3000 });
      await page.waitForTimeout(300);
      await page.click("#mOk");
      await page.waitForFunction(() => window.__calls.includes("gale.rescan"), null, { timeout: 5000 });
      await page.waitForTimeout(1200);
      const back = await page.evaluate(() => !!document.querySelector("#modalBg.open .galedlg, #modalBg.open .modal.galedlg"));
      fr = await page.evaluate(() => window.__frames);
      r = readFrames(fr, [words.hex, words.fail]);
      const tag = installed ? "gale review   " : "gale failed   ";
      say(!back, tag + " the review came back");
      say(r.up.length, tag + " no toast moves up while it stands" + (r.up.length ? "  << " + r.up.slice(0, 3).join(", ") : ""));
      say(r.births[words.hex] !== 0, tag + " the consent's fetching toast is born at the foot  (" + r.births[words.hex] + " px off)");
      if (!installed) say(r.births[words.fail] !== 0, tag + " the failure toast is born at the foot  (" + r.births[words.fail] + " px off)");
      const late = r.covers.filter(t => t > fr[fr.length - 1].t - 500);
      say(late.length, tag + " no toast covers the review's buttons once the ones in the way have gone");
      if (installed) {
        await page.waitForFunction(() => !document.getElementById("toasts").children.length, null, { timeout: 7000 });
        await page.evaluate(() => toast("ᚺ mid review"));
        await page.waitForTimeout(450);
        const mid = await page.evaluate(() => {
          const t = [...document.getElementById("toasts").children].pop().getBoundingClientRect();
          const b = document.querySelector("#modalBg.open .mbtns").getBoundingClientRect();
          return { gap: Math.round(b.top - t.bottom) };
        });
        say(mid.gap < 11, tag + " a toast fired mid review clears its buttons  (" + mid.gap + " px above)");
        await page.evaluate(() => modalClose());
        await page.waitForTimeout(100);
        await page.evaluate(() => toast("ᚺ after close"));
        await page.waitForTimeout(450);
        const after = await page.evaluate(() => {
          const t = [...document.getElementById("toasts").children].pop().getBoundingClientRect();
          return Math.round(document.getElementById("app").getBoundingClientRect().bottom - 42 - t.bottom);
        });
        say(Math.abs(after) > 1, tag + " after the review closed a toast stands at the foot  (" + after + " px off)");
      }
      fr = await page.evaluate(() => { window.__sampling = false; return window.__frames; });
      r = readFrames(fr, []);
      say(r.up.length, tag + " nothing moved up through to the end" + (r.up.length ? "  << " + r.up.slice(0, 3).join(", ") : ""));
      await page.evaluate(() => { try { modalClose(); } catch (_) { /* none */ } });
    }

    /* ---------- Held still: plain fades, no slide ---------- */
    await page.emulateMedia({ reducedMotion: "reduce" });
    await page.waitForTimeout(100);
    await page.evaluate(() => toast("ᚺ still"));
    await page.waitForTimeout(50);
    const still = await page.evaluate(() => {
      const box = document.getElementById("toasts"), t = [...box.children].pop();
      const cs = getComputedStyle(t), bs = getComputedStyle(box);
      return { still: document.documentElement.classList.contains("still"), anim: cs.animationName, slide: bs.transitionDuration };
    });
    say(!still.still || still.anim !== "fadeIn" || parseFloat(still.slide) !== 0,
      "held still     a toast fades in (" + still.anim + ") and the stack has no slide (" + still.slide + ")");
    await page.evaluate(plant, 3);
    await page.evaluate(`GALE = (${galeState.toString()})(false); GALE_BOX_OPEN = false; renderGaleBox();`);
    await page.click("#galeFollowBtn");
    const roll = await page.evaluate(() => {
      const a = document.getElementById("galeBox").getAnimations()[0];
      return a ? Object.keys(a.effect.getKeyframes()[0]).filter(k => k === "height" || k === "paddingTop") : ["no animation"];
    });
    say(roll.length, "held still     the Gale line opens as a fade, not a roll" + (roll.length ? "  << " + roll.join(", ") : ""));
    await page.evaluate(() => { GALE_BOX_OPEN = false; renderGaleBox(); });
    await page.emulateMedia({ reducedMotion: "no-preference" });
    await page.waitForTimeout(300);

    /* ---------- The Gale line in the head, and the countdown, English and pseudo ---------- */
    for (const language of ["en", "xx"]) {
      if (language === "xx") await page.evaluate(cat => window.BakaPreview.setLanguage("xx", cat), pseudo);
      await page.evaluate(plant, 60);
      await page.evaluate(`GALE = (${galeState.toString()})(false); GALE_BOX_OPEN = false; renderGaleBox();`);
      await page.waitForTimeout(300);
      const before = await page.evaluate(() => {
        const p = document.getElementById("page-mods");
        p.scrollTop = p.scrollHeight;
        return parseFloat(p.style.getPropertyValue("--stack-top")) || 0;
      });
      await page.waitForTimeout(200);
      await page.click("#galeFollowBtn");
      await page.waitForTimeout(500);
      const g = await page.evaluate(() => {
        const p = document.getElementById("page-mods"), head = p.querySelector(":scope>.pagehead");
        const box = document.getElementById("galeBox"), h = head.getBoundingClientRect(), b = box.getBoundingClientRect();
        const rows = [...document.querySelectorAll("#modsTable tbody tr")].map(tr => tr.getBoundingClientRect());
        const first = rows.find(rr => rr.top >= h.bottom - 1);
        const at = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
        const search = document.getElementById("modSearch").getBoundingClientRect();
        return {
          inHead: b.top >= h.top - 0.5 && b.bottom <= h.bottom + 0.5, inWindow: b.top >= 0 && b.bottom <= innerHeight,
          aboveRows: !first || b.bottom <= first.top + 0.5, seen: !!at && box.contains(at),
          sideways: document.documentElement.scrollWidth > document.documentElement.clientWidth || p.scrollWidth > p.clientWidth + 1,
          overSearch: b.top < search.bottom - 0.5 && b.bottom > search.top && b.left < search.right && b.right > search.left,
          stack: parseFloat(p.style.getPropertyValue("--stack-top")) || 0, height: Math.round(b.height),
          expanded: document.getElementById("galeFollowBtn").getAttribute("aria-expanded"),
        };
      });
      const lang = language.padEnd(3);
      say(!g.inHead || !g.inWindow || !g.aboveRows || !g.seen, lang + "gale line     open while scrolled: inside the head " + g.inHead + ", in the window " + g.inWindow
        + ", above the first row " + g.aboveRows + ", nothing over it " + g.seen);
      say(g.sideways || g.overSearch, lang + "gale line     no sideways scroll " + !g.sideways + ", clear of the search box " + !g.overSearch);
      say(g.stack < before + g.height - 1 || g.expanded !== "true", lang + "gale line     the head stack grew by the line (" + before + " to " + g.stack + " px, line " + g.height + " px), aria-expanded " + g.expanded);
      if (language === "en") {
        const file = path.join(SHOTS, "b2_gale_line_scrolled_1024.png");
        await page.screenshot({ path: file, clip: { x: 0, y: 0, width: 1024, height: 340 } });
        shots.push(file);
      }
      const land = await page.evaluate(() => {
        const p = document.getElementById("page-mods"), head = p.querySelector(":scope>.pagehead");
        const tr = document.querySelectorAll("#modsTable tbody tr")[10];
        tr.scrollIntoView({ block: "nearest" });
        return Math.round(tr.getBoundingClientRect().top - head.getBoundingClientRect().bottom);
      });
      say(land < -0.5, lang + "gale line     a row brought into view lands below the taller head  (" + land + " px clear)");

      /* The mod updates row, raised in Mods by the hall's own redraw: two rows with updates. */
      await page.evaluate(() => {
        GALE_BOX_OPEN = false; renderGaleBox(); MOD_UPDATES_HIDDEN = null;
        S.mods[0].UpdateAvailable = true; S.mods[0].LatestVersion = "9.0.0";
        S.mods[1].UpdateAvailable = true; S.mods[1].LatestVersion = "9.0.0";
        renderMods();
      });
      await page.waitForTimeout(400);
      const w = [];
      for (let i = 0; i < 3; i++) {
        w.push(await page.evaluate(() => {
          const b = document.querySelector("#launchHold [data-cond-dismiss]");
          return b ? { text: b.textContent, width: b.getBoundingClientRect().width, cut: b.scrollWidth > b.clientWidth + 1 } : null;
        }));
        if (i === 0 && language === "en") {
          const file = path.join(SHOTS, "b2_countdown_button.png");
          const box = await page.evaluate(() => { const r = document.getElementById("launchHold").getBoundingClientRect(); return { x: r.left, y: r.top, width: r.width, height: r.height }; });
          await page.screenshot({ path: file, clip: box });
          shots.push(file);
        }
        await page.waitForTimeout(1050);
      }
      const ok = w.every(Boolean) && new Set(w.map(x => x.text)).size === 3 && w.every(x => Math.abs(x.width - w[0].width) < 0.5) && !w.some(x => x.cut);
      say(!ok, lang + "countdown     " + (w[0] ? w.map(x => JSON.stringify(x.text) + " " + x.width.toFixed(1) + "px").join(", ") : "no row"));
      await page.evaluate(() => { MOD_UPDATES_HIDDEN = "2"; clearCondition("modUpdates"); });
      await page.waitForTimeout(300);
    }

    console.log("");
    for (const s of shots) console.log("shot " + s);
    console.log("TOTAL " + failures + "  toasts keep their place through the Hexium roads, the Gale line sticks in the Mods head, and Dismiss counts down, at 1024x680");
    process.exitCode = failures ? 1 : 0;
  } finally {
    await browser.close();
    server.close();
  }
})().catch(err => { console.error(err); process.exit(2); });
