// The errors the programs send by themselves, after the user ticked it (ErrorReports.cs and MainWindow.ErrorReports.cs in the program).
//
//   POST /errors        {"reports":[{"kind","version","system","place","types":[],"stack":[],"before":[],"times"}]}
// Answers {"ok":true}; 400 when a single part does not look like a word of the program, 429 when too many came (20 an hour from one address,
// 3000 reports a day in all). The same error is one entry with a count, so a flood of one error is one line.
//
// They are read as issues of a PRIVATE GitHub repository (ERRORS_REPO), opened with the Worker secret ERRORS_TOKEN,
// or GITHUB_TOKEN (the one of the feedback) when there is none of its own. The program promises that the
// reports are not public, so the relay asks GitHub first and sends nothing to a repository that is not private. The same error is one issue
// with a count, brought up to date at most once an hour; at most 20 new issues a day. A closed issue opens again only when a version newer
// than all before has the error too, and never when it was closed as "not planned". Without the token the reports wait here.
//
// What is kept: the entry, how often and when it came, and with which versions and systems. No address, no code of a device, no name.
// Here an entry goes 90 days after it came last, and at most 500 are kept; the issues stay until the developer deletes them.

const MAX_BATCH = 10, MAX_BYTES = 128 * 1024;
const PER_ADDRESS = 20, PER_ADDRESS_WINDOW = 3600 * 1000, A_DAY = 3000;
const MINUTE = 60 * 1000, HOUR = 60 * MINUTE, DAY = 24 * HOUR, KEEP = 90 * DAY, MAX_ENTRIES = 500;
const NEW_ISSUES_A_DAY = 20, ISSUES_AT_ONCE = 20;   // at once: two requests each, a free Worker may make 50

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
    return env.REPORTS.get(env.REPORTS.idFromName("all")).fetch("https://reports/add", { method: "POST", body: JSON.stringify(entries) });
  }

  return no("not found", 404);
}

/** All errors of all programs, each once. Only the worker above talks to it. */
export class Reports {
  constructor(state, env) {
    this.state = state;
    this.env = env;
    this.token = env.ERRORS_TOKEN || env.GITHUB_TOKEN;
    this.sql = state.storage.sql;
    this.sql.exec("CREATE TABLE IF NOT EXISTS errors(key TEXT PRIMARY KEY, first INTEGER, last INTEGER, reports INTEGER, times INTEGER, versions TEXT, systems TEXT, sample TEXT)");
    this.sql.exec("CREATE TABLE IF NOT EXISTS days(day INTEGER PRIMARY KEY, n INTEGER)");
    // the issue of an error: "shown" is the last report it tells of, "version" the newest version it knew
    this.sql.exec("CREATE TABLE IF NOT EXISTS issues(key TEXT PRIMARY KEY, number INTEGER, created INTEGER, updated INTEGER, shown INTEGER, version TEXT)");
  }

  async fetch(request) {
    const answer = (o, status = 200) => Response.json(o, { status, headers: { "cache-control": "no-store" } });
    const entries = await request.json(), now = Date.now(), day = Math.floor(now / DAY);
    const today = this.sql.exec("SELECT n FROM days WHERE day = ?", day).toArray()[0]?.n ?? 0;
    if (today + entries.length > A_DAY) return answer({ error: "slow down" }, 429);
    this.sql.exec("DELETE FROM days WHERE day <> ?", day);
    this.sql.exec("INSERT OR REPLACE INTO days(day, n) VALUES(?, ?)", day, today + entries.length);
    for (const { key, e } of entries) this.add(key, e, now);
    await this.wake(this.token ? Math.max(now + MINUTE, (await this.state.storage.get("pause")) ?? 0) : now + DAY);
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

  /** The alarm at this time, or the one that is set when it comes sooner. */
  async wake(at) {
    const set = await this.state.storage.getAlarm();
    if (set === null || set > at) await this.state.storage.setAlarm(at);
  }

  /** What did not come for 90 days goes; the rest gets its issue. */
  async alarm() {
    const now = Date.now();
    this.sql.exec("DELETE FROM errors WHERE last < ?", now - KEEP);
    this.sql.exec("DELETE FROM issues WHERE shown < ?", now - KEEP);
    let next = now + DAY;
    if (this.token) {
      try {
        await this.issues(now);
        if (this.waiting().length > 0) next = now + HOUR;
      } catch (x) {
        console.error("issues: " + x.message);   // only the status and the kind of request, see github()
        next = now + HOUR;
        await this.state.storage.put("pause", next);
      }
    }
    if (this.sql.exec("SELECT COUNT(*) AS n FROM errors").one().n > 0) await this.wake(next);
  }

  /** The errors whose issue is missing or does not tell of the last report; the ones without an issue first, then the most frequent. */
  waiting() {
    return this.sql.exec("SELECT e.*, i.number, i.updated, i.version FROM errors e LEFT JOIN issues i ON i.key = e.key WHERE i.key IS NULL OR e.last > i.shown ORDER BY i.key IS NOT NULL, e.reports DESC, e.last").toArray();
  }

  async issues(now) {
    let free = NEW_ISSUES_A_DAY - this.sql.exec("SELECT COUNT(*) AS n FROM issues WHERE created > ?", now - DAY).one().n;
    const due = this.waiting().filter(r => r.number === null ? free-- > 0 : r.updated <= now - HOUR).slice(0, ISSUES_AT_ONCE);
    if (due.length === 0) return;
    if ((await (await this.github("GET", "")).json()).private !== true) throw new Error("the repository is not private");
    for (const r of due) {
      const { title, body, version } = issue(r);
      if (r.number === null) {
        const made = await (await this.github("POST", "/issues", { title, body })).json();
        this.sql.exec("INSERT OR REPLACE INTO issues(key, number, created, updated, shown, version) VALUES(?, ?, ?, ?, ?, ?)", r.key, made.number, now, now, r.last, version);
        continue;
      }
      const got = await this.github("GET", "/issues/" + r.number, undefined, 410);
      if (got.status === 410) {   // deleted on GitHub: the next round opens a new one
        this.sql.exec("DELETE FROM issues WHERE key = ?", r.key);
        continue;
      }
      const old = await got.json();
      const again = old.state === "closed" && old.state_reason !== "not_planned" && newer(version, r.version);
      await this.github("PATCH", "/issues/" + r.number, again ? { title, body, state: "open" } : { title, body });
      this.sql.exec("UPDATE issues SET updated = ?, shown = ?, version = ? WHERE key = ?", now, r.last, version, r.key);
    }
  }

  async github(method, path, body, fine) {
    const r = await fetch(`https://api.github.com/repos/${this.env.ERRORS_REPO}${path}`, {
      method, body: body && JSON.stringify(body), redirect: "manual",   // a moved repository or issue is not followed
      headers: {
        authorization: `Bearer ${this.token}`, accept: "application/vnd.github+json", "x-github-api-version": "2022-11-28",
        "user-agent": "biblestudy-relay", "content-type": "application/json",
      },
    });
    if (!r.ok && r.status !== fine) throw new Error(`github ${r.status} for ${method} ${path.replace(/\d+/, "N") || "/"}`);
    return r;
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
    "_Sent by the program itself. The relay rewrites this text when the error comes again: write notes as comments._",
  ].join("\n");
  return { title: title.slice(0, 250), body, version: e.version };
}

/** Whether version a is newer than b ("2.0.10" after "2.0.9"). Exported for the tests. */
export function newer(a, b) {
  const x = a.split("-")[0].split(".").map(Number), y = b.split("-")[0].split(".").map(Number);
  for (let i = 0; i < 4; i++) if ((x[i] ?? 0) !== (y[i] ?? 0)) return (x[i] ?? 0) > (y[i] ?? 0);
  return false;
}
