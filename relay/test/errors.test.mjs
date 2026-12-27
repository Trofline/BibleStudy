// Checks the errors the programs send by themselves.
//   node test/errors.test.mjs                          what a report may hold, and the issues with a pretended GitHub (no relay needed)
//   node test/errors.test.mjs http://127.0.0.1:8787    also against a running copy
import assert from "node:assert/strict";
import { DatabaseSync } from "node:sqlite";
import { checkErrors, issue, newer, Reports, sameness } from "../src/errors.js";

const report = (more = {}) => ({
  kind: "error", version: "2.0.4", system: "Windows 10.0.22631 x64", place: "MainWindow.Study.cs:346 ShowStudy", types: ["System.InvalidOperationException 0x80131509"],
  stack: ["System.Linq.ThrowHelper.ThrowNoElementsException", "BibleStudy.App.MainWindow.ShowStudy", "BibleStudy.App.MainWindow+<>c__DisplayClass5_0.<Show>b__1", "(other)"],
  before: ["tab 2 of SideTabs", "click SearchGoBtn", "click Button in SettingsPanel"], times: 3, ...more,
});
const one = r => checkErrors({ reports: [r] });
assert.deepEqual(one(report()), [report()]);
assert.deepEqual(one(report({ note: "Mein Tagebuch" })), [report()], "what is not known is left out");
assert.ok(one(report({ kind: "freeze", place: "", types: [], stack: [] })));

// nothing that could be the user's gets in
for (const bad of [
  { kind: "hello" }, { version: "2.0.4 von Elias" }, { system: "Windows 10.0 x64 PC-ELIAS" }, { place: "C:\\Users\\Elias\\a.cs:1 X" }, { place: "MainWindow.cs:1 X\nmehr" },
  { types: ["System.IO.IOException: Datei C:\\Users\\Elias\\Predigt.docx"] }, { types: ["System.IO.IOException"] }, { stack: ["Ein Satz aus einer Notiz"] }, { stack: ["BibleStudy.App.X /home/elias"] },
  { before: ["click Mein Knopf mit Text"] }, { before: ["key Control B"] }, { stack: Array(25).fill("BibleStudy.X") }, { times: 0 }, { times: 1.5 }, { stack: "BibleStudy.X" }, { before: [{}] },
]) assert.equal(one(report(bad)), null, JSON.stringify(bad));
assert.equal(checkErrors(null), null);
assert.equal(checkErrors({ reports: [] }), null);
assert.equal(checkErrors({ reports: Array(11).fill(report()) }), null);

assert.equal(sameness(report()), sameness(report({ version: "2.0.9", place: "MainWindow.Study.cs:399 ShowStudy", before: [], stack: report().stack.map(s => s.replace("5_0", "7_2").replace("b__1", "b__4")) })), "another version, the same error");
assert.notEqual(sameness(report()), sameness(report({ place: "MainWindow.Study.cs:346 Other" })));
assert.ok(newer("2.0.10", "2.0.9") && !newer("2.0.9", "2.0.9") && newer("2.1", "2.0.9.4") && !newer("2.0.3.7-beta", "2.0.4"));

// ---- the issues, with a pretended GitHub and a clock that is set by hand ----
{
  const realFetch = globalThis.fetch, realNow = Date.now, realError = console.error;
  const MINUTE = 60_000, HOUR = 60 * MINUTE, DAY = 24 * HOUR;
  let now = Date.UTC(2026, 0, 1), isPrivate = true, broken = 0;
  const calls = [], hub = new Map(), logged = [];
  Date.now = () => now;
  console.error = m => logged.push(m);
  globalThis.fetch = async (url, { method, body, headers }) => {
    assert.ok(url.startsWith("https://api.github.com/repos/me/errors") && headers.authorization === "Bearer secret");
    const path = url.slice("https://api.github.com/repos/me/errors".length), b = body && JSON.parse(body);
    calls.push(method + " " + path);
    if (broken) return new Response("{}", { status: broken });
    if (path === "") return Response.json({ private: isPrivate });
    if (path === "/issues") { const n = hub.size + 1; hub.set(n, { number: n, state: "open", ...b }); return Response.json(hub.get(n), { status: 201 }); }
    const i = hub.get(Number(path.split("/")[2]));
    if (i.gone) return new Response("{}", { status: 410 });
    if (method === "PATCH") Object.assign(i, b);
    return Response.json(i);
  };
  const start = env => {
    const db = new DatabaseSync(":memory:"), kept = new Map();
    let alarm = null;
    const sql = { exec(q, ...v) { const rows = db.prepare(q).all(...v).map(r => ({ ...r })); return { toArray: () => rows, one: () => rows[0] }; } };
    const storage = { sql, getAlarm: async () => alarm, setAlarm: async t => { alarm = t; }, get: async k => kept.get(k), put: async (k, v) => { kept.set(k, v); } };
    const it = new Reports({ storage }, env);
    return {
      at: () => alarm,
      add: async (...reports) => (await it.fetch(new Request("https://reports/add", { method: "POST", body: JSON.stringify(reports.map(e => ({ key: sameness(e), e }))) }))).status,
      ring: async () => { now = alarm; alarm = null; calls.length = 0; await it.alarm(); },
    };
  };
  const env = { ERRORS_REPO: "me/errors", ERRORS_TOKEN: "secret" };

  let r = start(env);
  assert.equal(await r.add(report(), report({ version: "2.0.5", system: "Android 15.0 arm64" })), 200);
  assert.equal(calls.length, 0, "the program does not wait for GitHub");
  assert.equal(r.at(), now + MINUTE);
  await r.ring();
  assert.deepEqual(calls, ["GET ", "POST /issues"], "the same error is one issue");
  assert.equal(hub.get(1).title, "Error: System.InvalidOperationException 0x80131509 · MainWindow.Study.cs:346 ShowStudy");
  assert.match(hub.get(1).body, /2 reports, 6 times, 2026-01-01 to 2026-01-01\nversions: 2\.0\.4 \(1\), 2\.0\.5 \(1\)\n/);
  assert.equal(r.at(), now + DAY);

  await r.add(report());
  await r.ring();
  assert.deepEqual(calls, [], "not brought up to date within the hour");
  await r.ring();
  assert.deepEqual(calls, ["GET ", "GET /issues/1", "PATCH /issues/1"]);
  assert.match(hub.get(1).body, /3 reports, 9 times/);

  const later = async e => { now += 2 * HOUR; await r.add(e); await r.ring(); return hub.get(1).state; };
  Object.assign(hub.get(1), { state: "closed", state_reason: "completed" });
  assert.equal(await later(report({ version: "2.0.4" })), "closed", "an old version does not open it again");
  assert.equal(await later(report({ version: "2.0.5" })), "closed");
  assert.equal(await later(report({ version: "2.0.6" })), "open", "a newer one does");
  Object.assign(hub.get(1), { state: "closed", state_reason: "not_planned" });
  assert.equal(await later(report({ version: "2.0.7" })), "closed", "not planned stays closed");

  hub.get(1).gone = true;
  await later(report());
  await r.ring();
  assert.equal(hub.size, 2, "deleted on GitHub: a new one");

  // never into a public repository; what waits comes later
  hub.clear(); r = start(env); isPrivate = false;
  await r.add(report());
  await r.ring();
  assert.deepEqual([calls, hub.size, r.at()], [["GET "], 0, now + HOUR]);
  await r.add(report());
  assert.equal(r.at(), now + HOUR, "a new report does not make it try sooner");
  isPrivate = true; broken = 401;
  await r.ring();
  assert.equal(hub.size, 0);
  broken = 0;
  await r.ring();
  assert.equal(hub.size, 1);
  assert.deepEqual(logged, ["issues: the repository is not private", "issues: github 401 for GET /"]);

  // a flood of different errors: 20 a day
  hub.clear(); r = start(env);
  for (let i = 0; i < 3; i++) await r.add(...Array.from({ length: 10 }, (_, k) => report({ place: `Flood.cs:1 M${i}_${k}` })));
  await r.ring();
  assert.equal(hub.size, 20);
  await r.ring();
  assert.deepEqual([hub.size, calls.length], [20, 0]);
  for (let i = 0; i < 24; i++) await r.ring();
  assert.equal(hub.size, 30, "the rest on the next day");

  // without the token they wait
  hub.clear(); r = start({ ERRORS_REPO: "me/errors" });
  await r.add(report());
  assert.equal(r.at(), now + DAY);
  await r.ring();
  assert.equal(calls.length, 0);

  // the token of the feedback does when there is none of its own
  r = start({ ERRORS_REPO: "me/errors", GITHUB_TOKEN: "secret" });
  await r.add(report());
  await r.ring();
  assert.deepEqual(calls, ["GET ", "POST /issues"]);

  const longest = issue({ first: now, last: now, reports: 1, times: 1, versions: "{}", systems: "{}", sample: JSON.stringify(report({ types: ["A".repeat(200) + " 1"], place: "a".repeat(80) + ".cs:1 " + "b".repeat(80) })) });
  assert.ok(longest.title.length <= 256, "GitHub takes no longer title");
  globalThis.fetch = realFetch; Date.now = realNow; console.error = realError;
}

const [base] = process.argv.slice(2);
if (base) {
  const send = (body, headers = { "x-biblestudy": "1" }) => fetch(base + "/errors", { method: "POST", headers, body: JSON.stringify(body) });
  assert.equal((await send({ reports: [report()] }, {})).status, 400, "only the program");
  assert.equal((await send({ reports: [report({ place: "C:\\Users" })] })).status, 400);
  const ok = await send({ reports: [report(), report({ version: "2.0.5", system: "Android 15.0 arm64" })] });
  assert.deepEqual([ok.status, await ok.json()], [200, { ok: true }]);
  for (const path of ["/errors", "/errors/list"]) assert.equal((await fetch(base + path)).status, 404, "nothing to read here");
  let last; for (let i = 0; i < 20; i++) last = (await send({ reports: [report()] })).status;
  assert.equal(last, 429, "the brake");
}
console.log("errors: ok");
