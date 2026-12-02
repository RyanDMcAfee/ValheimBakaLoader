#!/usr/bin/env node
/*
  Issue 36-5 (1.3.4), the test copy's character step, asked of the real page in a real browser
  at the 1024x680 minimum.

  WHY THIS EXISTS. A character whose earlier test copy is BakaLoader's own can now be replaced
  with a fresh one, and the owner's condition was that a backup is made first and that the dialog
  says so in plain words before anything is done. The node selftest holds the words and the
  order; what it cannot see is whether the switch and the note really stand in the dialog, whole,
  in English and in the pseudo locale, and whether a running game really stops the press before
  a realm is made.

  A stand-in host answers characters.list with three characters: Ragnar, whose earlier copy is
  ours; Ylva, whose file under the copy's name is not; and Eir, with no copy yet.

  Asked, in English and in the pseudo locale:
    * Ragnar picked: the option names the replace, the switch rolls in switched on, the note names
      the backup and its folder, and the switch, its words and the note sit inside the dialog with
      nothing cut and no sideways scroll.
    * The switch off: the note says the replace is off; the switch stays.
    * Ylva picked: the switch rolls away, and the note says the file is not BakaLoader's copy.
  Then, in English:
    * OK with the game running: the dialog says Valheim is running, and servers.create is never
      asked for.
    * OK with the game closed: servers.create, then characters.copy with replace:true, and the
      toast and the Saga line name the backup's path.
  Screenshot (BAKA_SHOTS, or the notes folder's shots/B4): the character step with the replace
  wording, in English.

  Prints one line per check, then TOTAL n, and exits non zero when n is not 0.

  node scripts/ui/char_replace_probe.js
*/
"use strict";

const http = require("http");
const fs = require("fs");
const path = require("path");

const ROOT = path.resolve(__dirname, "..", "..", "ValheimBakaLoader", "WebUI");
const SHOTS = process.env.BAKA_SHOTS || path.resolve(__dirname, "..", "..", "..", "ValheimBakaLoader-134-notes", "shots", "B4");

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
   {delay, result}) and {} to everything else, and writes down what it was asked and with what. */
const STUB = `(() => {
  const listeners = [];
  window.__calls = []; window.__answers = {};
  window.chrome = window.chrome || {};
  window.chrome.webview = {
    addEventListener: (k, fn) => { if (k === "message") listeners.push(fn); },
    postMessage: m => { if (m.id == null) return;
      window.__calls.push({ method: m.method, params: m.params });
      const a = window.__answers[m.method];
      const result = a ? (typeof a.result === "function" ? a.result(m.params) : a.result) : {};
      setTimeout(() => listeners.forEach(fn => fn({ data: { id: m.id, ok: true, result } })), a ? a.delay : 0); },
  };
})()`;

const BACKUPS = "C:\\\\Users\\\\Host\\\\AppData\\\\LocalLow\\\\BakaLoader\\\\ValheimBakaLoader\\\\backups\\\\characters";
const CHARS = `[
  { folder: "characters_local", source: "local", file: "ragnar.fch", name: "Ragnar", copyName: "Ragnar_bakaT", copyFile: "ragnar_bakat.fch",
    copyExists: true, copyOurs: true, backupDir: "${BACKUPS}", problem: null },
  { folder: "characters_local", source: "local", file: "ylva.fch", name: "Ylva", copyName: "Ylva_bakaT", copyFile: "ylva_bakat.fch",
    copyExists: true, copyOurs: false, backupDir: null, problem: null },
  { folder: "characters_local", source: "local", file: "eir.fch", name: "Eir", copyName: "Eir_bakaT", copyFile: "eir_bakat.fch",
    copyExists: false, copyOurs: false, backupDir: null, problem: null },
]`;

/* Where the character step's parts stand, and whether any of them is cut or out of the dialog. */
function measure() {
  const m = document.querySelector(".modal-bg.open:not(.reveal-ghost) .modal");
  if (!m) return null;
  const box = m.getBoundingClientRect();
  const row = m.querySelector("#wsCharReplaceRow"), sw = m.querySelector("#wsCharReplace"), note = m.querySelector("#wsCharNote");
  const sel = m.querySelector("#wsChar");
  const r = el => el.getBoundingClientRect();
  const shown = !!row && getComputedStyle(row).display !== "none" && r(row).height > 4;
  const inside = el => { const b = r(el); return b.left >= box.left - 0.5 && b.right <= box.right + 0.5; };
  const label = row ? row.querySelector(".tl") : null;
  const cut = [];
  if (shown && label && label.scrollWidth > label.clientWidth + 1) cut.push("switch words");
  if (note && note.scrollWidth > note.clientWidth + 1) cut.push("note");
  if (shown && !inside(row)) cut.push("switch row out of the dialog");
  if (shown && sw && !inside(sw)) cut.push("switch out of the dialog");
  if (note && !inside(note)) cut.push("note out of the dialog");
  if (document.documentElement.scrollWidth > window.innerWidth + 0.5) cut.push("the page scrolls sideways");
  return {
    shown, on: !!sw && sw.classList.contains("on"), aria: sw ? sw.getAttribute("aria-checked") : null,
    option: sel && sel.selectedIndex >= 0 ? sel.options[sel.selectedIndex].text : null,
    note: note ? note.textContent : null, status: (m.querySelector("#wsStatus") || {}).textContent || "", cut,
  };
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
    await page.goto("http://127.0.0.1:" + port + "/index.html", { waitUntil: "load" });
    await page.waitForTimeout(700);
    const pseudo = JSON.parse(fs.readFileSync(path.join(ROOT, "i18n", "xx.json"), "utf8"));
    fs.mkdirSync(SHOTS, { recursive: true });

    const open = () => page.evaluate(chars => {
      window.__answers = {
        "characters.list": { delay: 150, result: chars },
        "characters.gameRunning": { delay: 100, result: { running: true } },
      };
      window.__calls = [];
      try { modalClose(); } catch (_) { /* none open */ }
      S.servers = [{ name: "Final Sunset", status: "Stopped", running: false, playersOnline: 0, active: true }];
      addServerProfile({ profile: "Final Sunset", world: "Midgard", password: "hunter22", listed: false, gameName: "Final Sunset", test: true });
    }, eval(CHARS));
    const pick = value => page.evaluate(v => { const s = document.querySelector("#wsChar"); s.value = v; s.dispatchEvent(new Event("change")); }, value);

    for (const language of ["en", "xx"]) {
      const lang = language + "  ";
      if (language === "xx") await page.evaluate(cat => window.BakaPreview.setLanguage("xx", cat), pseudo);
      await open();
      await page.waitForTimeout(700);
      await pick("characters_local/ragnar.fch");
      await page.waitForTimeout(450);
      const words = await page.evaluate(dir => ({
        option: T("realm.test.character.option.replace", { name: "Ragnar", copy: "Ragnar_bakaT" }),
        note: T("realm.test.character.replace.note", { name: "Ragnar", copy: "Ragnar_bakaT", folder: dir }),
        off: T("realm.test.character.exists.replace_off", { copy: "Ragnar_bakaT" }),
        notOurs: T("realm.test.character.exists.not_ours", { file: "ylva_bakat.fch", name: "Ylva" }),
      }), BACKUPS.replace(/\\\\/g, "\\"));
      let a = await page.evaluate(measure);
      say(!a || a.option !== words.option, lang + "the option names the replace          " + JSON.stringify(a && a.option));
      say(!a || !a.shown || !a.on || a.aria !== "true", lang + "the switch rolled in, switched on       shown " + (a && a.shown) + ", aria " + (a && a.aria));
      say(!a || a.note !== words.note || !a.note.includes("backups"), lang + "the note names the backup and where   " + JSON.stringify(a && a.note));
      say(!a || a.cut.length > 0, lang + "nothing cut or outside the dialog      " + (a ? a.cut.join(", ") || "none" : "no dialog"));
      if (language === "en") {
        const file = path.join(SHOTS, "b4_character_replace.png");
        await page.evaluate(() => document.querySelector("#wsCharField").scrollIntoView({ block: "center" }));
        await page.waitForTimeout(300);
        const clip = await page.evaluate(() => {
          const f = document.querySelector("#wsCharField").getBoundingClientRect();
          const m = document.querySelector(".modal-bg.open .modal").getBoundingClientRect();
          const top = Math.max(0, f.top - 12), bottom = Math.min(window.innerHeight, f.bottom + 12);
          return { x: Math.max(0, m.left), y: top, width: Math.min(m.width, window.innerWidth - Math.max(0, m.left)), height: Math.max(1, bottom - top) };
        });
        await page.screenshot({ path: file, clip });
        shots.push(file);
      }

      await page.click("#wsCharReplace");
      await page.waitForTimeout(350);
      a = await page.evaluate(measure);
      say(!a || a.on || !a.shown || a.note !== words.off || a.cut.length > 0, lang + "the switch off says so, the switch stays " + JSON.stringify(a && a.note));

      await pick("characters_local/ylva.fch");
      await page.waitForTimeout(450);
      a = await page.evaluate(measure);
      say(!a || a.shown || a.note !== words.notOurs || !/ylva/i.test(a.option || ""), lang + "not ours: the switch rolls away          shown " + (a && a.shown) + ", " + JSON.stringify(a && a.note));
      await page.evaluate(() => { try { modalClose(); } catch (_) { /* gone */ } });
      await page.waitForTimeout(300);
    }

    /* The press, in English. The game first, then the realm, then the copy with replace. */
    await page.evaluate(cat => window.BakaPreview.setLanguage("en", cat), JSON.parse(fs.readFileSync(path.join(ROOT, "i18n", "en.json"), "utf8")));
    await open();
    await page.waitForTimeout(700);
    await pick("characters_local/ragnar.fch");
    await page.waitForTimeout(400);
    await page.click("#wsOk");
    await page.waitForTimeout(600);
    let calls = await page.evaluate(() => window.__calls.map(c => c.method));
    let a = await page.evaluate(measure);
    const running = await page.evaluate(() => T("realm.test.character.game_running", { copy: "Ragnar_bakaT" }));
    say(!a || a.status !== running || calls.includes("servers.create") || !calls.includes("characters.gameRunning"),
      "en  a running game stops the press first     " + JSON.stringify(a && a.status) + ", asked " + calls.filter(c => c.startsWith("characters") || c === "servers.create").join(" "));

    const backup = "C:\\Users\\Host\\AppData\\LocalLow\\BakaLoader\\ValheimBakaLoader\\backups\\characters\\20261201-123456\\characters_local\\ragnar_bakat.fch";
    await page.evaluate(b => {
      window.__calls = [];
      window.__answers["characters.gameRunning"] = { delay: 100, result: { running: false } };
      window.__answers["servers.create"] = { delay: 100, result: { ProfileName: "Final Sunset_bakaT" } };
      window.__answers["characters.copy"] = { delay: 100, result: { folder: "characters_local", source: "local", file: "ragnar_bakat.fch",
        name: "Ragnar_bakaT", sourceName: "Ragnar", replaced: true, backup: b } };
    }, backup);
    await page.click("#wsOk");
    await page.waitForTimeout(1500);
    const sent = await page.evaluate(() => window.__calls.filter(c => /^characters\.|^servers\.create$/.test(c.method)));
    const order = sent.map(c => c.method).join(" ");
    const copy = sent.find(c => c.method === "characters.copy");
    say(order !== "characters.gameRunning servers.create characters.copy" || !copy || copy.params.replace !== true,
      "en  the game, the realm, then the copy with replace  " + order + (copy ? " replace:" + copy.params.replace : ""));
    const told = await page.evaluate(b => ({
      toast: [...document.querySelectorAll("#toasts .toast")].map(t => t.textContent).find(t => t.includes(b)) || null,
      saga: !!document.querySelector('#term .ln[data-s*="backed up at"][data-s*="ragnar_bakat.fch"]'),
    }), backup);
    say(!told.toast || !told.saga, "en  the toast and the Saga name the backup      toast " + !!told.toast + ", saga " + told.saga);

    console.log("");
    for (const s of shots) console.log("shot " + s);
    console.log("TOTAL " + failures + "  a test character replaces its earlier copy only after the dialog names the backup, at 1024x680");
    process.exitCode = failures ? 1 : 0;
  } finally {
    await browser.close();
    server.close();
  }
})().catch(err => { console.error(err); process.exit(2); });
