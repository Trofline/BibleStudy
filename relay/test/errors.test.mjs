// Checks the errors the programs send by themselves.
//   node test/errors.test.mjs                          what a report may hold, what is due and who may fetch it (no relay needed)
//   node test/errors.test.mjs http://127.0.0.1:8787    also against a running copy
import assert from "node:assert/strict";
import { DatabaseSync } from "node:sqlite";
import { checkErrors, fromWorkflow, issue, newer, Reports, sameness } from "../src/errors.js";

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

// ---- what is due, with a clock that is set by hand ----
{
  const realNow = Date.now, HOUR = 3600_000, DAY = 24 * HOUR;
  let now = Date.UTC(2026, 0, 1);
  Date.now = () => now;
  const start = () => {
    const db = new DatabaseSync(":memory:");
    let alarm = null;
    const sql = { exec(q, ...v) { const rows = db.prepare(q).all(...v).map(r => ({ ...r })); return { toArray: () => rows, one: () => rows[0] }; } };
    const it = new Reports({ storage: { sql, getAlarm: async () => alarm, setAlarm: async t => { alarm = t; } } });
    const post = (path, o) => it.fetch(new Request("https://reports" + path, { method: "POST", body: JSON.stringify(o) }));
    return {
      add: async (...reports) => (await post("/add", reports.map(e => ({ key: sameness(e), e })))).status,
      due: async () => (await (await it.fetch(new Request("https://reports/due"))).json()).due,
      shown: ({ key, version, last }, number) => post("/shown", { key, number, version, last }),
      ring: async () => { now = alarm; alarm = null; await it.alarm(); return alarm; },
    };
  };

  let r = start();
  assert.equal(await r.add(report(), report({ version: "2.0.5", system: "Android 15.0 arm64" })), 200);
  let [d, ...more] = await r.due();
  assert.deepEqual([more.length, d.number, d.newer, d.version], [0, null, false, "2.0.5"], "the same error is one issue");
  assert.equal(d.title, "Error: System.InvalidOperationException 0x80131509 · MainWindow.Study.cs:346 ShowStudy");
  assert.match(d.body, /2 reports, 6 times, 2026-01-01 to 2026-01-01\nversions: 2\.0\.4 \(1\), 2\.0\.5 \(1\)\n/);
  await r.shown(d, 7);
  assert.deepEqual(await r.due(), [], "nothing new");

  const later = async e => { now += HOUR; await r.add(e); return (await r.due())[0]; };
  assert.deepEqual([(d = await later(report())).number, d.newer], [7, false], "an old version does not open it again");
  const missed = d;
  assert.equal((d = await later(report({ version: "2.0.6" }))).newer, true, "a newer one does");
  await r.shown(missed, 7);
  assert.equal((await r.due()).length, 1, "a report that came in between is not lost");
  await r.shown(d, 7);
  assert.equal((await later(report({ version: "2.0.6" }))).newer, false);
  await r.shown(d, null);
  assert.equal((await r.due())[0].number, null, "deleted on GitHub: a new one");

  // a flood of different errors: 20 a day
  r = start();
  for (let i = 0; i < 3; i++) await r.add(...Array.from({ length: 10 }, (_, k) => report({ place: `Flood.cs:1 M${i}_${k}` })));
  const flood = await r.due();
  assert.equal(flood.length, 20);
  for (const [i, x] of flood.entries()) await r.shown(x, i + 1);
  assert.equal((await r.due()).length, 0);
  now += DAY;
  assert.equal((await r.due()).length, 10, "the rest on the next day");
  for (let i = 0; i < 91; i++) if (await r.ring() === null) break;
  assert.equal((await r.due()).length, 0, "gone after 90 days");

  const longest = issue({ first: now, last: now, reports: 1, times: 1, versions: "{}", systems: "{}", sample: JSON.stringify(report({ types: ["A".repeat(200) + " 1"], place: "a".repeat(80) + ".cs:1 " + "b".repeat(80) })) });
  assert.ok(longest.title.length <= 256, "GitHub takes no longer title");
  Date.now = realNow;
}

// ---- the pass of the workflow, with a key of our own in place of GitHub's ----
{
  const realFetch = globalThis.fetch, rsa = { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]) };
  const ours = await crypto.subtle.generateKey(rsa, true, ["sign", "verify"]), other = await crypto.subtle.generateKey(rsa, true, ["sign", "verify"]);
  let asked = 0;
  globalThis.fetch = async url => {
    assert.equal(url, "https://token.actions.githubusercontent.com/.well-known/jwks"); asked++;
    return Response.json({ keys: [{ ...await crypto.subtle.exportKey("jwk", ours.publicKey), kid: "k1" }] });
  };
  const b64 = x => Buffer.from(x).toString("base64url"), t = Math.floor(Date.now() / 1000);
  const claims = { iss: "https://token.actions.githubusercontent.com", aud: "biblestudy-relay", exp: t + 300, nbf: t - 10, repository_id: "42", repository_visibility: "private", ref: "refs/heads/main" };
  const pass = async (more = {}, key = ours, head = {}) => {
    const text = b64(JSON.stringify({ alg: "RS256", kid: "k1", ...head })) + "." + b64(JSON.stringify({ ...claims, ...more }));
    return text + "." + b64(new Uint8Array(await crypto.subtle.sign(rsa.name, key.privateKey, new TextEncoder().encode(text))));
  };
  assert.equal(await fromWorkflow(await pass(), "42"), true);
  assert.equal(await fromWorkflow(await pass({}, other), "42"), false, "signed by someone else");
  const [h, , sig] = (await pass({ repository_id: "43" })).split(".");
  assert.equal(await fromWorkflow([h, b64(JSON.stringify(claims)), sig].join("."), "42"), false, "changed after signing");
  assert.equal(await fromWorkflow(await pass({}, ours, { kid: "k2" }), "42"), false);
  asked = 0;
  for (const bad of [{ repository_id: "43" }, { repository_visibility: "public" }, { ref: "refs/heads/x" }, { aud: "https://github.com/x" }, { iss: "https://example.com" }, { exp: t - 1 }, { exp: undefined }, { nbf: t + 600 }])
    assert.equal(await fromWorkflow(await pass(bad), "42"), false, JSON.stringify(bad));
  assert.equal(await fromWorkflow(await pass({}, ours, { alg: "none" }), "42"), false);
  assert.equal(await fromWorkflow(await pass({ repository_id: undefined }), undefined), false, "no repository is set");
  for (const junk of ["", "a.b.c", "x".repeat(9000)]) assert.equal(await fromWorkflow(junk, "42"), false);
  assert.equal(asked, 0, "a wrong pass does not make the relay ask GitHub");
  globalThis.fetch = realFetch;
}

const [base] = process.argv.slice(2);
if (base) {
  const send = (body, headers = { "x-biblestudy": "1" }) => fetch(base + "/errors", { method: "POST", headers, body: JSON.stringify(body) });
  assert.equal((await send({ reports: [report()] }, {})).status, 400, "only the program");
  assert.equal((await send({ reports: [report({ place: "C:\\Users" })] })).status, 400);
  const ok = await send({ reports: [report(), report({ version: "2.0.5", system: "Android 15.0 arm64" })] });
  assert.deepEqual([ok.status, await ok.json()], [200, { ok: true }]);
  for (const path of ["/errors", "/errors/list"]) assert.equal((await fetch(base + path)).status, 404, "nothing to read here");
  for (const h of [{}, { authorization: "Bearer a.b.c" }]) assert.equal((await fetch(base + "/errors/due", { headers: h })).status, 403, "only the workflow");
  assert.equal((await fetch(base + "/errors/shown", { method: "POST", body: "{}" })).status, 403);
  let last; for (let i = 0; i < 20; i++) last = (await send({ reports: [report()] })).status;
  assert.equal(last, 429, "the brake");
}
console.log("errors: ok");
