#!/usr/bin/env node
/*
  Reduce motion (1.3.4, issue 37), in a real browser.

  WHY THIS EXISTS. reduce_motion_selftest.js holds the fire's logic against a fake canvas. Four
  things only a real page can answer:

    * a still fire is DRAWN after a resize, a maximize and a Text size change. Setting a canvas's
      size wipes it, and a still fire has no next frame to paint it back, so the probe reads the
      pixels. A control wipes the canvas on purpose first, to prove a blank one reads as blank.
    * a window saved still (the host's BAKA_STILL hint plus a userprefs.get that says so) has
      html.still on, no fire frame queued, and the same pixels half a second apart
    * Windows' animation setting flipping while the page is open (emulated here) does what the
      switch does, and back
    * clicking another App switch posts reduceMotion as it stands, and the row fits its switch at
      1024x680 in English and in the pseudo catalog

  Screenshots of Settings > App with the row, English and pseudo, go to the folder named by
  BAKA_SHOTS, when it is set.

  Prints one line per case, then TOTAL n, and exits non zero when n is not 0.

  node scripts/ui/reduce_motion_probe.js
*/
"use strict";

const http = require("http");
const fs = require("fs");
const path = require("path");

const ROOT = path.resolve(__dirname, "..", "..", "ValheimBakaLoader", "WebUI");
const SHOTS = process.env.BAKA_SHOTS || "";

const TYPES = {
  ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8", ".json": "application/json; charset=utf-8",
  ".svg": "image/svg+xml", ".png": "image/png", ".woff2": "font/woff2",
};

function playwright() {
  const tries = [
    "playwright",
    path.join(process.env.APPDATA || "", "npm", "node_modules", "playwright"),
  ];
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

/* A host that answers userprefs.get with what the case saved and keeps every save it is sent. */
const stub = (prefs, hint) => `(() => {
  ${hint ? "window.BAKA_STILL = true;" : ""}
  const listeners = [];
  window.__saves = [];
  window.chrome = window.chrome || {};
  window.chrome.webview = {
    addEventListener: (k, fn) => { if (k === "message") listeners.push(fn); },
    postMessage: m => {
      if (m.id == null) return;
      if (m.method === "userprefs.save") window.__saves.push(m.params && m.params.prefs);
      const result = m.method === "userprefs.get" ? ${JSON.stringify(prefs)} : {};
      setTimeout(() => listeners.forEach(fn => fn({ data: { id: m.id, ok: true, result } })), 0);
    },
  };
})()`;

/* What the fire's canvas holds: its backing size and how many pixels are not transparent. */
function fire() {
  const cv = document.getElementById("hearthFlame");
  const d = cv.getContext("2d").getImageData(0, 0, cv.width, cv.height).data;
  let lit = 0, sum = 0;
  for (let i = 3; i < d.length; i += 4) if (d[i]) { lit++; sum += d[i - 3] + d[i - 2] * 3 + d[i - 1] * 7 + d[i] * 11; }
  return { w: cv.width, h: cv.height, lit, sum, raf: FLAME.raf, reduced: FLAME.reduced,
    still: document.documentElement.classList.contains("still"), page: currentPage };
}

(async () => {
  const { server, port } = await serve();
  const { chromium } = playwright();
  const browser = await chromium.launch({ headless: true });
  const url = "http://127.0.0.1:" + port + "/index.html";
  let failures = 0;
  const report = (ok, label, detail) => {
    console.log((ok ? "ok   " : "FAIL ") + label + (detail ? "  " + detail : ""));
    if (!ok) failures++;
  };

  try {
    /* ---------------------------------------------------- saved still: launch, resize, zoom */
    {
      const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
      const page = await ctx.newPage();
      await page.addInitScript(stub({ ReduceMotion: true }, true));
      await page.goto(url, { waitUntil: "load" });
      await page.waitForTimeout(900);
      await page.evaluate(() => { try { modalClose(); } catch (_) { /* no dialog */ } goPage("hearth"); });
      await page.waitForTimeout(300);

      const a = await page.evaluate(fire);
      await page.waitForTimeout(500);
      const b = await page.evaluate(fire);
      report(a.still && a.reduced && a.raf === 0 && a.page === "hearth", "launch saved still: html.still on, fire still, no frame queued",
        JSON.stringify({ still: a.still, reduced: a.reduced, raf: a.raf, page: a.page }));
      report(a.lit > 50, "launch saved still: the fire is drawn", "lit " + a.lit + " of " + (a.w * a.h));
      report(a.sum === b.sum && b.raf === 0, "launch saved still: the same pixels half a second apart", a.sum + " vs " + b.sum);
      const sw = await page.evaluate(() => document.getElementById("tReduceMotion").classList.contains("on"));
      report(sw, "launch saved still: the switch is drawn on");

      /* The control: a wiped canvas must read as blank, or every pixel case below proves nothing. */
      const control = await page.evaluate(() => {
        const cv = document.getElementById("hearthFlame");
        const keep = cv.getContext("2d").getImageData(0, 0, cv.width, cv.height);
        cv.width = cv.width;                                  // wipes it, the way a resize does
        const d = cv.getContext("2d").getImageData(0, 0, cv.width, cv.height).data;
        let lit = 0; for (let i = 3; i < d.length; i += 4) if (d[i]) lit++;
        cv.getContext("2d").putImageData(keep, 0, 0);
        flameResize();                                        // the transform the wipe reset
        return lit;
      });
      report(control === 0, "control: a wiped canvas reads as blank", "lit " + control);

      const steps = [
        ["resize to 1024x680", async () => page.setViewportSize({ width: 1024, height: 680 })],
        ["maximize to 1920x1080", async () => page.setViewportSize({ width: 1920, height: 1080 })],
        ["Text size Large (pixel ratio 1.25)", async () => {
          const cdp = await ctx.newCDPSession(page);
          await cdp.send("Emulation.setDeviceMetricsOverride", { width: 1536, height: 864, deviceScaleFactor: 1.25, mobile: false });
        }],
        ["restore to 1280x800 at 1.0", async () => {
          const cdp = await ctx.newCDPSession(page);
          await cdp.send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 800, deviceScaleFactor: 1, mobile: false });
        }],
      ];
      let changedOnce = false;
      let before = await page.evaluate(fire);
      for (const [label, act] of steps) {
        await act();
        await page.waitForTimeout(400);
        const now = await page.evaluate(fire);
        const changed = now.w !== before.w || now.h !== before.h;
        if (changed) changedOnce = true;
        report(now.lit > 50 && now.raf === 0 && now.still, "still fire after " + label + ": drawn, nothing queued",
          "backing " + before.w + "x" + before.h + " -> " + now.w + "x" + now.h + (changed ? " (wiped and repainted)" : " (unchanged)") + ", lit " + now.lit);
        before = now;
      }
      report(changedOnce, "at least one step really changed the backing size, so the repaint was exercised");

      /* One payload: another App switch posts reduceMotion as it stands. */
      await page.setViewportSize({ width: 1280, height: 800 });
      await page.evaluate(() => { openAppTab("tStartMin"); });
      await page.waitForTimeout(300);
      await page.evaluate(() => { window.__saves.length = 0; document.getElementById("tStartMin").click(); });
      await page.waitForTimeout(100);
      const saves = await page.evaluate(() => window.__saves.slice());
      report(saves.length === 1 && saves[0].ReduceMotion === true, "a click on Start minimized posts ReduceMotion true",
        JSON.stringify(saves.map(s => s && s.ReduceMotion)));
      await page.evaluate(() => { window.__saves.length = 0; document.getElementById("tReduceMotion").click(); });
      await page.waitForTimeout(200);
      const off = await page.evaluate(() => ({ saves: window.__saves.slice(), still: document.documentElement.classList.contains("still") }));
      report(off.saves.length === 1 && off.saves[0].ReduceMotion === false && !off.still,
        "the switch off posts ReduceMotion false and lets the window move", JSON.stringify({ saves: off.saves.map(s => s && s.ReduceMotion), still: off.still }));
      await ctx.close();
    }

    /* ------------------------------------------- Windows' setting flips while the page is open */
    {
      const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
      const page = await ctx.newPage();
      await page.addInitScript(stub({}, false));
      await page.goto(url, { waitUntil: "load" });
      await page.waitForTimeout(900);
      await page.evaluate(() => { try { modalClose(); } catch (_) { /* no dialog */ } goPage("hearth"); });
      await page.waitForTimeout(300);
      const live = await page.evaluate(fire);
      report(!live.still && live.raf !== 0, "no switch, no Windows setting: the fire burns", JSON.stringify({ still: live.still, raf: live.raf }));
      await page.emulateMedia({ reducedMotion: "reduce" });
      await page.waitForTimeout(300);
      const off = await page.evaluate(fire);
      report(off.still && off.reduced && off.raf === 0 && off.lit > 50, "Windows animation effects off: still, drawn, nothing queued",
        JSON.stringify({ still: off.still, raf: off.raf, lit: off.lit }));
      const caret = await page.evaluate(() => getComputedStyle(document.getElementById("termCaret")).animationName);
      report(caret === "none", "and the console caret stops blinking", "animation-name " + caret);
      await page.emulateMedia({ reducedMotion: "no-preference" });
      await page.waitForTimeout(300);
      const back = await page.evaluate(fire);
      report(!back.still && !back.reduced && back.raf !== 0, "Windows animation effects back on: the fire burns again",
        JSON.stringify({ still: back.still, raf: back.raf }));
      await ctx.close();
    }

    /* ------------------------------------------ the row at 1024x680, English and pseudo */
    {
      const ctx = await browser.newContext({ viewport: { width: 1024, height: 680 } });
      const page = await ctx.newPage();
      await page.addInitScript(stub({}, false));
      await page.goto(url, { waitUntil: "load" });
      await page.waitForTimeout(900);
      const pseudo = JSON.parse(fs.readFileSync(path.join(ROOT, "i18n", "xx.json"), "utf8"));
      for (const language of ["en", "xx"]) {
        if (language === "xx") await page.evaluate(cat => window.BakaPreview.setLanguage("xx", cat), pseudo);
        await page.evaluate(() => { try { modalClose(); } catch (_) { /* no dialog */ } openAppTab("tReduceMotion"); });
        await page.waitForTimeout(600);
        const m = await page.evaluate(() => {
          const sw = document.getElementById("tReduceMotion");
          const row = sw.closest(".togglerow"), tl = row.querySelector(".tl");
          const note = row.nextElementSibling;
          const r = row.getBoundingClientRect(), t = tl.getBoundingClientRect(), s = sw.getBoundingClientRect();
          const n = note.getBoundingClientRect(), card = row.closest(".card").getBoundingClientRect();
          return {
            text: tl.textContent.trim(), note: note.textContent.trim().slice(0, 40),
            clipped: tl.scrollWidth > tl.clientWidth + 1,
            intoSwitch: t.right > s.left + 0.5,
            outOfRow: t.top < r.top - 0.5 || t.bottom > r.bottom + 0.5,
            noteOut: n.right > card.right + 0.5 || note.scrollWidth > note.clientWidth + 1,
            shown: r.height > 0 && r.bottom > 0 && r.top < innerHeight,
            rowWidth: Math.round(r.width),
          };
        });
        const problems = [];
        if (!m.shown) problems.push("the row is not on screen");
        if (m.clipped) problems.push("the label is cut off");
        if (m.intoSwitch) problems.push("the label runs under the switch");
        if (m.outOfRow) problems.push("the label leaves its row");
        if (m.noteOut) problems.push("the note leaves the card");
        report(!problems.length, language + " the Reduce motion row fits at 1024x680",
          "row " + m.rowWidth + "px " + JSON.stringify(m.text) + (problems.length ? "  << " + problems.join("; ") : ""));
        if (SHOTS) {
          fs.mkdirSync(SHOTS, { recursive: true });
          const file = path.join(SHOTS, "settings_app_reduce_motion_" + language + ".png");
          await page.screenshot({ path: file });
          console.log("     shot " + file);
        }
      }
      await ctx.close();
    }

    console.log("");
    console.log("TOTAL " + failures + "  a still window stays drawn and still through resize, zoom and the Windows setting, and its row fits");
    process.exitCode = failures ? 1 : 0;
  } finally {
    await browser.close();
    server.close();
  }
})().catch(err => { console.error(err); process.exit(2); });
