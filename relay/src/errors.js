// The errors the programs send by themselves, after the user ticked it (ErrorReports.cs and MainWindow.ErrorReports.cs in the program).
//
//   POST /errors        {"reports":[{"kind","version","system","place","types":[],"stack":[],"before":[],"times"}]}
// Answers {"ok":true}; 400 when a single part does not look like a word of the program, 429 when too many came (20 an hour from one address,
// 3000 reports a day in all). The same error is one entry with a count, so a flood of one error is one line.
//   GET /errors/due     {"due":[{"key","number","title","body","version","last","newer"}]}     the issues to open (number null) or bring up to date
//   POST /errors/shown  {"key","number","version","last"}   that is done; number null: the issue was deleted, a new one comes next time
//
// They are read as issues of a PRIVATE GitHub repository. The relay holds no token for it: a workflow there (errors-repo/ next to this folder)
// fetches what is due and opens the issues itself. It shows who it is with the pass GitHub signs for a running workflow (OIDC), and the relay
// answers only the repository ERRORS_REPO_ID, on its main branch, and only while it is private: the program promises that the reports are not public.
// The same error is one issue with a count; at most 20 new issues a day. A closed issue opens again only when a version newer than all before has
// the error too, and never when it was closed as "not planned". What nobody fetches waits here.
//
// What is kept: the entry, how often and when it came, and with which versions and systems. No address, no code of a device, no name.
// Here an entry goes 90 days after it came last, and at most 500 are kept; the issues stay until the developer deletes them.

const MAX_BATCH = 10, MAX_BYTES = 128 * 1024;
const PER_ADDRESS = 20, PER_ADDRESS_WINDOW = 3600 * 1000, A_DAY = 3000;
const HOUR = 3600 * 1000, DAY = 24 * HOUR, KEEP = 90 * DAY, MAX_ENTRIES = 500;
const NEW_ISSUES_A_DAY = 20, ISSUES_AT_ONCE = 20, PASSES = 100;
const GITHUB = "https://token.actions.githubusercontent.com", AUDIENCE = "biblestudy-relay";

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

  const due = path === "/errors/due" && request.method === "GET", shown = path === "/errors/shown" && request.method === "POST";
  if (due || shown) {
    if (!await take(env, "errors pass " + who, PASSES, HOUR)) return no("slow down", 429);
    const pass = (request.headers.get("authorization") ?? "").replace(/^Bearer /, "");
    if (!await fromWorkflow(pass, env.ERRORS_REPO_ID)) return no("not allowed", 403);
    if (due) return store().fetch("https://reports/due");
    let d;
    try { d = await request.json(); } catch { d = null; }
    const good = d && /^[0-9a-f]{24}$/.test(d.key) && (d.number === null || (Number.isInteger(d.number) && d.number > 0)) && Number.isInteger(d.last) && VERSION.test(d.version);
    if (!good) return no("bad", 400);
    return store().fetch("https://reports/shown", { method: "POST", body: JSON.stringify(d) });
  }

  return no("not found", 404);
}

/** Whether this is a pass GitHub signed just now for a workflow on the main branch of this repository, and the repository is private. Exported for the tests. */
export async function fromWorkflow(pass, repositoryId) {
  try {
    const parts = pass.split(".");
    if (!repositoryId || pass.length > 8000 || parts.length !== 3) return false;
    const bytes = s => Uint8Array.from(atob(s.replace(/-/g, "+").replace(/_/g, "/")), c => c.charCodeAt(0));
    const [head, claims] = parts.slice(0, 2).map(p => JSON.parse(new TextDecoder().decode(bytes(p))));
    const now = Date.now() / 1000;
    if (head.alg !== "RS256" || claims.iss !== GITHUB || claims.aud !== AUDIENCE || !(claims.exp > now) || !(claims.nbf <= now + 60)) return false;
    if (claims.repository_id !== repositoryId || claims.repository_visibility !== "private" || claims.ref !== "refs/heads/main") return false;
    // only now the key is fetched: a pass that is wrong anyway costs nothing
    const keys = (await (await fetch(GITHUB + "/.well-known/jwks")).json()).keys, jwk = keys.find(k => k.kid === head.kid && k.kty === "RSA");
    if (!jwk) return false;
    const rsa = { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" };
    const key = await crypto.subtle.importKey("jwk", { kty: "RSA", n: jwk.n, e: jwk.e }, rsa, false, ["verify"]);
    return await crypto.subtle.verify(rsa, key, bytes(parts[2]), new TextEncoder().encode(parts[0] + "." + parts[1]));
  } catch { return false; }
}

/** All errors of all programs, each once. Only the worker above talks to it. */
export class Reports {
  constructor(state) {
    this.state = state;
    this.sql = state.storage.sql;
    this.sql.exec("CREATE TABLE IF NOT EXISTS errors(key TEXT PRIMARY KEY, first INTEGER, last INTEGER, reports INTEGER, times INTEGER, versions TEXT, systems TEXT, sample TEXT)");
    this.sql.exec("CREATE TABLE IF NOT EXISTS days(day INTEGER PRIMARY KEY, n INTEGER)");
    // the issue of an error: "shown" is the last report it tells of, "version" the newest version it knew
    this.sql.exec("CREATE TABLE IF NOT EXISTS issues(key TEXT PRIMARY KEY, number INTEGER, created INTEGER, updated INTEGER, shown INTEGER, version TEXT)");
  }

  async fetch(request) {
    const answer = (o, status = 200) => Response.json(o, { status, headers: { "cache-control": "no-store" } });
    const what = new URL(request.url).pathname;
    if (what === "/due") return answer({ due: this.due(Date.now()) });
    if (what === "/shown") {
      this.shown(await request.json(), Date.now());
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
    const now = Date.now();
    this.sql.exec("DELETE FROM errors WHERE last < ?", now - KEEP);
    this.sql.exec("DELETE FROM issues WHERE shown < ?", now - KEEP);
    if (this.sql.exec("SELECT COUNT(*) AS n FROM errors").one().n > 0) await this.state.storage.setAlarm(now + DAY);
  }

  /** The errors whose issue is missing or does not tell of the last report; the ones without an issue first, then the most frequent. */
  due(now) {
    let free = NEW_ISSUES_A_DAY - this.sql.exec("SELECT COUNT(*) AS n FROM issues WHERE created > ?", now - DAY).one().n;
    const rows = this.sql.exec("SELECT e.*, i.number, i.version FROM errors e LEFT JOIN issues i ON i.key = e.key WHERE i.number IS NULL OR e.last > i.shown ORDER BY i.number IS NOT NULL, e.reports DESC, e.last").toArray();
    return rows.filter(r => r.number !== null || free-- > 0).slice(0, ISSUES_AT_ONCE)
      .map(r => { const i = issue(r); return { key: r.key, number: r.number, ...i, last: r.last, newer: r.number !== null && newer(i.version, r.version) }; });
  }

  shown({ key, number, version, last }, now) {
    if (number === null) { this.sql.exec("DELETE FROM issues WHERE key = ?", key); return; }
    const created = this.sql.exec("SELECT created FROM issues WHERE key = ?", key).toArray()[0]?.created ?? now;
    this.sql.exec("INSERT OR REPLACE INTO issues(key, number, created, updated, shown, version) VALUES(?, ?, ?, ?, ?, ?)", key, number, created, now, last, version);
  }
}

/** The issue of one entry. Every part went through checkErrors, so nothing in it can ping, link or leave the code block. Exported for the tests. */
export function issue(r) {
  const e = JSON.parse(r.sample), day = t => new Date(t).toISOString().slice(0, 10);
  const counts = json => Object.entries(JSON.parse(json)).sort((a, b) => b[1] - a[1]).map(([k, n]) => `${k} (${n})`).join(", ");
  const what = [e.types.at(-1), e.place].filter(Boolean).join(" · ");
  const title = ({ error: "Error", crash: "Crash", freeze: "Freeze" })[e.kind] + (what ? ": " + what : "");
  const body = [
    "```", `${r.reports} reports, ${r.times} times, ${day(r.first)} to ${day(r.last)}`, "versions: " + counts(r.versions), "systems: " + counts(r.systems),
    "types: " + e.types.join(" <- "), "before: " + e.before.join(" > "), `stack (${e.version}):`, ...e.stack.map(f => "  " + f), "```", "",
    "_Sent by the program itself. This text is rewritten when the error comes again: write notes as comments._",
  ].join("\n");
  return { title: title.slice(0, 250), body, version: e.version };
}

/** Whether version a is newer than b ("2.0.10" after "2.0.9"). Exported for the tests. */
export function newer(a, b) {
  const x = a.split("-")[0].split(".").map(Number), y = b.split("-")[0].split(".").map(Number);
  for (let i = 0; i < 4; i++) if ((x[i] ?? 0) !== (y[i] ?? 0)) return (x[i] ?? 0) > (y[i] ?? 0);
  return false;
}
