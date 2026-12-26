// Checks the errors the programs send by themselves.
//   node test/errors.test.mjs                                    what a report may hold (no relay needed)
//   node test/errors.test.mjs http://127.0.0.1:8787 <key>        also against a running copy with REPORTS_KEY=<key> in relay/.dev.vars
import assert from "node:assert/strict";
import { checkErrors, newer, sameness } from "../src/errors.js";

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

const [base, key] = process.argv.slice(2);
if (base) {
  const send = (body, headers = { "x-biblestudy": "1" }) => fetch(base + "/errors", { method: "POST", headers, body: JSON.stringify(body) });
  const list = async (k = key) => fetch(base + "/errors/list", { headers: { authorization: "Bearer " + k } });
  const mine = async () => (await (await list()).json()).errors.filter(e => e.sample.place.endsWith(name));
  const name = "Test" + Date.now(), place = "RelayTest.cs:1 " + name;
  assert.equal((await send({ reports: [report()] }, {})).status, 400, "only the program");
  assert.equal((await send({ reports: [report({ place: "C:\\Users" })] })).status, 400);
  assert.equal((await send({ reports: [report({ place }), report({ place, version: "2.0.5", system: "Android 15.0 arm64" })] })).status, 200);
  assert.equal((await list("wrong")).status, 401, "not without the key");
  assert.equal((await list("")).status, 401);
  const got = await mine();
  assert.equal(got.length, 1, "the same error is one entry");
  assert.deepEqual([got[0].reports, got[0].times, got[0].versions, got[0].sample.version], [2, 6, { "2.0.4": 1, "2.0.5": 1 }, "2.0.5"]);
  assert.ok(!/ip|address|device/i.test(Object.keys(got[0]).join()), "nothing about who sent it");
  const done = k => fetch(base + "/errors/done", { method: "POST", headers: { authorization: "Bearer " + k }, body: JSON.stringify({ keys: [got[0].key] }) });
  assert.equal((await done("wrong")).status, 401);
  assert.equal((await done(key)).status, 200);
  assert.equal((await mine()).length, 0, "settled: gone");
  const page = await fetch(base + "/errors");
  assert.ok(page.status === 200 && page.headers.get("content-security-policy").includes("default-src 'none'"));
  let last; for (let i = 0; i < 20; i++) last = (await send({ reports: [report({ place })] })).status;
  assert.equal(last, 429, "the brake");
}
console.log("errors: ok");
