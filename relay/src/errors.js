// The errors the programs send by themselves, after the user ticked it (ErrorReports.cs and MainWindow.ErrorReports.cs in the program).
//
//   POST /errors        {"reports":[{"kind","version","system","place","types":[],"stack":[],"before":[],"times"}]}
// Answers {"ok":true}; 400 when a single part does not look like a word of the program, 429 when too many came (20 an hour from one address,
// 3000 reports a day in all). The same error is one entry with a count, so a flood of one error is one line.
//   GET /errors         the page to read them (a plain page, it asks for the key)
//   GET /errors/list    {"errors":[…]}                with the header "authorization: Bearer <REPORTS_KEY>"
//   POST /errors/done   {"keys":[…]}                  deletes the entries that are settled, same header
// REPORTS_KEY is a Worker secret of at least 20 letters; without it nothing can be read (503).
//
// What is kept: the entry, how often and when it came, and with which versions and systems. No address, no code of a device, no name.
// An entry goes 90 days after it came last; at most 500 are kept.

const MAX_BATCH = 10, MAX_BYTES = 128 * 1024;
const PER_ADDRESS = 20, PER_ADDRESS_WINDOW = 3600 * 1000, A_DAY = 3000;
const WRONG_KEYS = 20;
const DAY = 24 * 3600 * 1000, KEEP = 90 * DAY, MAX_ENTRIES = 500;

// ---- what a report may hold (the same rules as in the program: names, never a text) -------------------------------------------

const CODE = /^(?:\(other\)|[A-Za-z][A-Za-z0-9_.+<>`$,|=-]{0,199})$/;
const TYPE = /^(?:\(other\)|[A-Za-z][A-Za-z0-9_.+<>`$,|=-]{0,199} (?:0x[0-9a-f]{8}|-?\d{1,10}))$/;
const PLACE = /^(?:|[A-Za-z0-9_.]{1,80}\.cs:\d{1,6} \.?[A-Za-z0-9_]{1,80})$/;
const STEP = /^(?:(?:click|menu) [A-Za-z][A-Za-z0-9_]{0,50}(?: in [A-Za-z][A-Za-z0-9_]{0,50})?|tab \d{1,3} of [A-Za-z][A-Za-z0-9_]{0,50})$/;
const VERSION = /^\d{1,9}(?:\.\d{1,9}){1,3}(?:-[a-z]{1,8})?$/;
const SYSTEM = /^(?:Windows|Linux|macOS|Android|iOS) \d{1,9}(?:\.\d{1,9}){1,3} [a-z0-9]{2,12}$/;

/** The reports, only with the parts that are known, or null when anything in them is not as it should be. Exported for the tests. */
export function checkErrors(r) {
  if (!r || typeof r !== "object" || !Array.isArray(r.reports) || r.reports.length < 1 || r.reports.length > MAX_BATCH) return null;
  const is = (v, form) => typeof v === "string" && form.test(v);
  const list = (v, max, form) => Array.isArray(v) && v.length <= max && v.every(x => is(x, form));
  const good = e => e && typeof e === "object" && ["error", "crash", "freeze"].includes(e.kind) && is(e.version, VERSION) && is(e.system, SYSTEM) && is(e.place, PLACE)
    && list(e.types, 4, TYPE) && list(e.stack, 24, CODE) && list(e.before, 8, STEP) && Number.isInteger(e.times) && e.times >= 1 && e.times <= 1_000_000;
  if (!r.reports.every(good)) return null;
  return r.reports.map(({ kind, version, system, place, types, stack, before, times }) => ({ kind, version, system, place, types, stack, before, times }));
}

/** What makes two reports the same error, whatever the version: no line numbers, no numbers of the compiler. Exported for the tests. */
export function sameness(e) {
  const own = e.stack.filter(f => f.startsWith("BibleStudy.")).slice(0, 3).map(f => f.replace(/(__|\||DisplayClass)\d+(?:_\d+)?/g, "$1"));
  const parts = [e.kind, e.types.at(-1) ?? "", e.place.replace(/:\d+/, ""), ...own];
  if (e.kind === "freeze") parts.push(e.before.at(-1) ?? "");
  return parts.join("\n");
}

// ---- the requests ----------------------------------------------------------------------------------------------------------------

export async function errors(request, env, path, take, sha256) {
  const who = await sha256("errors " + (request.headers.get("cf-connecting-ip") ?? "local"));   // the address is only kept as a hash, and only for an hour
  const store = () => env.REPORTS.get(env.REPORTS.idFromName("all"));
  const no = (error, status) => Response.json({ error }, { status, headers: { "cache-control": "no-store" } });

  if (path === "/errors" && request.method === "GET") return page();
  if (path === "/errors" && request.method === "POST") {
    if (request.headers.get("x-biblestudy") !== "1") return no("bad", 400);
    if (Number(request.headers.get("content-length") ?? "0") > MAX_BYTES) return no("too big", 413);
    if (!await take(env, "errors ip " + who, PER_ADDRESS, PER_ADDRESS_WINDOW)) return no("slow down", 429);
    let r;
    try {
      const text = await request.text();
      if (text.length > MAX_BYTES) return no("too big", 413);
      r = checkErrors(JSON.parse(text));
    } catch { r = null; }
    if (!r) return no("bad", 400);
    const entries = await Promise.all(r.map(async e => ({ key: (await sha256(sameness(e))).slice(0, 24), e })));
    return store().fetch("https://reports/add", { method: "POST", body: JSON.stringify(entries) });
  }

  const list = path === "/errors/list" && request.method === "GET", done = path === "/errors/done" && request.method === "POST";
  if (!list && !done) return no("not found", 404);
  if (!env.REPORTS_KEY || env.REPORTS_KEY.length < 20) return no("not set up", 503);
  const given = (request.headers.get("authorization") ?? "").replace(/^Bearer /, "");
  // compared as hashes: how long it takes tells nothing about the key
  if (await sha256("key " + given) !== await sha256("key " + env.REPORTS_KEY)) {
    if (!await take(env, "errors key " + who, WRONG_KEYS, PER_ADDRESS_WINDOW)) return no("slow down", 429);
    return no("key", 401);
  }
  if (list) return store().fetch("https://reports/list");
  let keys;
  try { keys = (await request.json()).keys; } catch { keys = null; }
  if (!Array.isArray(keys) || keys.length > MAX_ENTRIES || !keys.every(k => typeof k === "string" && /^[0-9a-f]{24}$/.test(k))) return no("bad", 400);
  return store().fetch("https://reports/done", { method: "POST", body: JSON.stringify(keys) });
}

/** All errors of all programs, each once. Only the worker above talks to it. */
export class Reports {
  constructor(state) {
    this.state = state;
    this.sql = state.storage.sql;
    this.sql.exec("CREATE TABLE IF NOT EXISTS errors(key TEXT PRIMARY KEY, first INTEGER, last INTEGER, reports INTEGER, times INTEGER, versions TEXT, systems TEXT, sample TEXT)");
    this.sql.exec("CREATE TABLE IF NOT EXISTS days(day INTEGER PRIMARY KEY, n INTEGER)");
  }

  async fetch(request) {
    const what = new URL(request.url).pathname;
    const answer = (o, status = 200) => Response.json(o, { status, headers: { "cache-control": "no-store" } });
    if (what === "/list") {
      const rows = this.sql.exec("SELECT * FROM errors ORDER BY last DESC").toArray();
      return answer({ errors: rows.map(r => ({ ...r, versions: JSON.parse(r.versions), systems: JSON.parse(r.systems), sample: JSON.parse(r.sample) })) });
    }
    if (what === "/done") {
      for (const key of await request.json()) this.sql.exec("DELETE FROM errors WHERE key = ?", key);
      return answer({ ok: true });
    }
    const entries = await request.json(), now = Date.now(), day = Math.floor(now / DAY);
    const today = this.sql.exec("SELECT n FROM days WHERE day = ?", day).toArray()[0]?.n ?? 0;
    if (today + entries.length > A_DAY) return answer({ error: "slow down" }, 429);
    this.sql.exec("DELETE FROM days WHERE day <> ?", day);
    this.sql.exec("INSERT OR REPLACE INTO days(day, n) VALUES(?, ?)", day, today + entries.length);
    for (const { key, e } of entries) this.add(key, e, now);
    if (await this.state.storage.getAlarm() === null) await this.state.storage.setAlarm(now + DAY);
    return answer({ ok: true });
  }

  add(key, e, now) {
    const old = this.sql.exec("SELECT * FROM errors WHERE key = ?", key).toArray()[0];
    if (!old && this.sql.exec("SELECT COUNT(*) AS n FROM errors").one().n >= MAX_ENTRIES)
      this.sql.exec("DELETE FROM errors WHERE key = (SELECT key FROM errors ORDER BY reports, last LIMIT 1)");   // the rarest makes room
    const plus = (json, name) => {
      const counts = JSON.parse(json ?? "{}");
      if (name in counts || Object.keys(counts).length < 40) counts[name] = (counts[name] ?? 0) + 1;
      return JSON.stringify(counts);
    };
    // the newest version tells best where it is in the code
    const sample = old && newer(JSON.parse(old.sample).version, e.version) ? old.sample : JSON.stringify(e);
    this.sql.exec("INSERT OR REPLACE INTO errors(key, first, last, reports, times, versions, systems, sample) VALUES(?, ?, ?, ?, ?, ?, ?, ?)",
      key, old?.first ?? now, now, (old?.reports ?? 0) + 1, (old?.times ?? 0) + e.times, plus(old?.versions, e.version), plus(old?.systems, e.system), sample);
  }

  /** Once a day: what did not come for 90 days goes. */
  async alarm() {
    this.sql.exec("DELETE FROM errors WHERE last < ?", Date.now() - KEEP);
    if (this.sql.exec("SELECT COUNT(*) AS n FROM errors").one().n > 0) await this.state.storage.setAlarm(Date.now() + DAY);
  }
}

/** Whether version a is newer than b ("2.0.10" after "2.0.9"). Exported for the tests. */
export function newer(a, b) {
  const x = a.split("-")[0].split(".").map(Number), y = b.split("-")[0].split(".").map(Number);
  for (let i = 0; i < 4; i++) if ((x[i] ?? 0) !== (y[i] ?? 0)) return (x[i] ?? 0) > (y[i] ?? 0);
  return false;
}

// ---- the page ----------------------------------------------------------------------------------------------------------------------

function page() {
  const nonce = crypto.randomUUID();
  return new Response(PAGE.replaceAll("NONCE", nonce), {
    headers: {
      "content-type": "text/html; charset=utf-8", "cache-control": "no-store", "referrer-policy": "no-referrer", "x-content-type-options": "nosniff", "x-robots-tag": "noindex",
      "content-security-policy": `default-src 'none'; connect-src 'self'; style-src 'nonce-${nonce}'; script-src 'nonce-${nonce}'; form-action 'none'; base-uri 'none'; frame-ancestors 'none'`,
    },
  });
}

// (no backslashes and no ${} in here: it is a template string itself. Everything from a report goes in as text, never as HTML.)
const PAGE = `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>BibleStudy – errors</title>
<style nonce="NONCE">
:root { color-scheme: light dark; --bg:#f5f5f7; --card:#fff; --fg:#1c1c1e; --muted:#6a6a72; --line:#d9d9de; --accent:#1a5fb4; }
@media (prefers-color-scheme: dark) { :root { --bg:#161618; --card:#222225; --fg:#ececee; --muted:#a0a0a8; --line:#3a3a3f; --accent:#78aeed; } }
* { box-sizing:border-box; } body { margin:0; background:var(--bg); color:var(--fg); font:16px/1.5 system-ui, sans-serif; } main { max-width:52rem; margin:0 auto; padding:1.5rem 1rem 4rem; }
h1 { font-size:1.5rem; margin:0 0 1rem; } h2 { font-size:1rem; margin:0; overflow-wrap:anywhere; } p { margin:.3rem 0; color:var(--muted); font-size:.9rem; overflow-wrap:anywhere; }
article, form { background:var(--card); border:1px solid var(--line); border-radius:14px; padding:1rem; margin:0 0 .8rem; } pre { white-space:pre-wrap; overflow-wrap:anywhere; font-size:.8rem; margin:.6rem 0; }
button, input { font:inherit; padding:.55rem .9rem; min-height:44px; border-radius:10px; border:1px solid var(--line); background:var(--card); color:var(--fg); } button.main { background:var(--accent); color:var(--bg); border-color:transparent; }
input { width:100%; margin:.4rem 0 .8rem; } .row { display:flex; gap:.5rem; flex-wrap:wrap; margin:.6rem 0; } [hidden] { display:none; }
</style></head><body><main>
<h1 id="title"></h1>
<form id="login" hidden><label for="key" id="keyLabel"></label><input id="key" type="password" autocomplete="current-password" required><button class="main" id="open"></button></form>
<p id="say" role="status"></p><div class="row" id="tools" hidden><button id="copyAll" class="main"></button><button id="reload"></button></div><div id="list"></div>
<script nonce="NONCE">
const de = navigator.language.startsWith("de");
const T = de ? { title:"Fehlerberichte", key:"Schlüssel (REPORTS_KEY)", open:"Öffnen", wrong:"Der Schlüssel stimmt nicht.", slow:"Zu viele Versuche. Bitte warte eine Stunde.", setup:"Es ist noch kein Schlüssel gesetzt: npx wrangler secret put REPORTS_KEY (mindestens 20 Zeichen).",
  fail:"Das hat gerade nicht geklappt.", none:"Keine offenen Fehler.", count:"Fehler", all:"Alle kopieren", reload:"Neu laden", copy:"Kopieren", copied:"Kopiert", done:"Erledigt", sure:"Wirklich entfernen?", reports:"Berichte", times:"Mal insgesamt", last:"zuletzt" }
 : { title:"Error reports", key:"Key (REPORTS_KEY)", open:"Open", wrong:"The key is wrong.", slow:"Too many attempts. Please wait an hour.", setup:"No key is set yet: npx wrangler secret put REPORTS_KEY (at least 20 letters).",
  fail:"That did not work just now.", none:"No open errors.", count:"errors", all:"Copy all", reload:"Reload", copy:"Copy", copied:"Copied", done:"Done", sure:"Really remove?", reports:"reports", times:"times in all", last:"last" };
const $ = id => document.getElementById(id), NL = String.fromCharCode(10);
document.documentElement.lang = de ? "de" : "en"; document.title = "BibleStudy – " + T.title;
$("title").textContent = T.title; $("keyLabel").textContent = T.key; $("open").textContent = T.open; $("copyAll").textContent = T.all; $("reload").textContent = T.reload;
let found = [];
async function ask(path, body) {
  const r = await fetch("/errors/" + path, { method: body ? "POST" : "GET", headers: { authorization: "Bearer " + sessionStorage.getItem("key") }, body: body && JSON.stringify(body) });
  if (r.ok) return r.json();
  if (r.status === 401) { sessionStorage.removeItem("key"); $("login").hidden = false; $("tools").hidden = true; $("list").replaceChildren(); }
  throw new Error(r.status === 401 ? T.wrong : r.status === 429 ? T.slow : r.status === 503 ? T.setup : T.fail);
}
const counts = o => Object.entries(o).sort((a, b) => b[1] - a[1]).map(([k, n]) => k + " (" + n + ")").join(", ");
const head = e => (e.sample.kind === "error" ? "" : e.sample.kind + ": ") + (e.sample.types.at(-1) || "") + (e.sample.place ? " · " + e.sample.place : "");
const text = e => [head(e), e.reports + " reports, " + e.times + " times, " + new Date(e.first).toISOString().slice(0, 10) + " to " + new Date(e.last).toISOString().slice(0, 10), "versions: " + counts(e.versions), "systems: " + counts(e.systems),
  "types: " + e.sample.types.join(" <- "), "stack (" + e.sample.version + "):", ...e.sample.stack.map(s => "  " + s), "before: " + e.sample.before.join(" > ")].join(NL);
const el = (tag, content, cls) => { const x = document.createElement(tag); if (content) x.textContent = content; if (cls) x.className = cls; return x; };
async function copy(button, words) { const was = button.textContent; try { await navigator.clipboard.writeText(words); button.textContent = T.copied; } catch { button.textContent = T.fail; } setTimeout(() => button.textContent = was, 1500); }
function show() {
  $("say").textContent = found.length ? found.length + " " + T.count : T.none; $("tools").hidden = false; $("copyAll").hidden = !found.length;
  $("list").replaceChildren(...found.map(e => {
    const card = el("article"), row = el("div", "", "row"), c = el("button", T.copy), d = el("button", T.done);
    c.onclick = () => copy(c, text(e));
    d.onclick = async () => {
      if (d.textContent !== T.sure) { d.textContent = T.sure; setTimeout(() => d.textContent = T.done, 4000); return; }
      try { await ask("done", { keys: [e.key] }); found = found.filter(x => x !== e); show(); } catch (x) { $("say").textContent = x.message; }
    };
    row.append(c, d);
    card.append(el("h2", head(e)), el("p", e.reports + " " + T.reports + " · " + e.times + " " + T.times + " · " + T.last + " " + new Date(e.last).toLocaleString()), el("p", counts(e.versions)), el("p", counts(e.systems)),
      el("pre", [...e.sample.stack, "", ...e.sample.before].join(NL)), row);
    return card;
  }));
}
async function load() {
  if (!sessionStorage.getItem("key")) { $("login").hidden = false; return; }
  try { found = (await ask("list")).errors; $("login").hidden = true; show(); } catch (x) { $("say").textContent = x.message; }
}
$("login").onsubmit = e => { e.preventDefault(); $("say").textContent = ""; sessionStorage.setItem("key", $("key").value.trim()); load(); };
$("reload").onclick = load; $("copyAll").onclick = () => copy($("copyAll"), found.map(text).join(NL + NL));
load();
</script></main></body></html>`;
