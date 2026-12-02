// Checks feedback without a GitHub account.
//   node test/feedback.test.mjs                          the checks of a report (no relay needed)
//   node test/feedback.test.mjs http://127.0.0.1:8787    also against a running copy ("npx wrangler dev", without a token: it must answer 503)
import assert from "node:assert/strict";
import { checkReport } from "../src/index.js";

const ok = checkReport({ kind: "bug", title: "  Absturz   beim\nTeilen ", body: "Ich tippe auf Teilen.\r\nDann stürzt es ab. @Trofline", version: "1.9.40", os: "Android 15", log: "System.Exception: ```boom```" });
assert.equal(ok.title, "Fehler: Absturz beim Teilen");
assert.deepEqual(ok.labels, ["bug"]);
assert.ok(ok.body.startsWith("Ich tippe auf Teilen.\nDann stürzt es ab."), "line ends are plain");
assert.ok(!/@Trofline/.test(ok.body) && ok.body.includes("@​Trofline"), "a name is not pinged");
assert.ok(ok.body.includes("BibleStudy 1.9.40 · Android 15"));
assert.ok(ok.body.includes("<details>") && !ok.body.includes("```boom```"), "the log cannot end its code block");

assert.deepEqual(checkReport({ kind: "idea", title: "Lesezeichen", body: "Farben bitte" }).labels, ["enhancement"]);
assert.equal(checkReport({ kind: "feedback", title: "Lob", body: "Schön!!" }).title, "Feedback: Lob");
assert.ok(!checkReport({ kind: "idea", title: "Lesezeichen", body: "Farben bitte" }).body.includes("<details>"), "no log, no log block");

assert.equal(checkReport(null), "bad");
assert.equal(checkReport({ kind: "spam", title: "abc", body: "abcdef" }), "kind");
assert.equal(checkReport({ kind: "bug", title: "a", body: "abcdef" }), "title");
assert.equal(checkReport({ kind: "bug", title: "abc", body: " " }), "body");
assert.equal(checkReport({ kind: "bug", title: "x".repeat(500), body: "y".repeat(20000) }).body.length < 8200, true, "long text is cut");

const base = process.argv[2];
if (base) {
  const post = (body, headers = { "x-biblestudy": "1" }) => fetch(`${base}/feedback`, { method: "POST", body: JSON.stringify(body), headers: { "content-type": "application/json", ...headers } });
  assert.equal((await fetch(`${base}/feedback`)).status, 405);
  assert.equal((await post({ kind: "bug", title: "Test", body: "Nur ein Test" }, {})).status, 400, "only the program sends");
  assert.equal((await post({ kind: "bug", title: "T", body: "Nur ein Test" })).status, 400);
  assert.equal((await post({ kind: "bug", title: "Test", body: "Nur ein Test" })).status, 503, "without a token nothing goes to GitHub");
}
console.log("feedback: ok");
