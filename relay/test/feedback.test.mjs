// Checks feedback without a GitHub account.
//   node test/feedback.test.mjs                          the checks of a report (no relay needed)
//   node test/feedback.test.mjs http://127.0.0.1:8787    also against a running copy ("npx wrangler dev", without a token: it must answer 503)
import assert from "node:assert/strict";
import { checkReply, checkReport, replyMark, checkStatusAsk, deviceMark, deviceTag, isDevice, statusItem } from "../src/index.js";

const ok = checkReport({ kind: "bug", title: "  Absturz   beim\nTeilen ", body: "Ich tippe auf Teilen.\r\nDann stürzt es ab. @Trofline", version: "1.9.40", os: "Android 15", log: "System.Exception: ```boom```" });
assert.equal(ok.title, "Bug: Absturz beim Teilen");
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

// asking for the own reports
const device = "ab".repeat(32), other = "cd".repeat(32);
assert.ok(isDevice(device) && !isDevice("AB".repeat(32)) && !isDevice("ab") && !isDevice(42));
const tag = await deviceTag(device);
assert.equal(tag.length, 40);
assert.ok(!tag.includes(device.slice(0, 16)), "the public mark is a hash, not the secret");
assert.notEqual(tag, await deviceTag(other));
assert.equal(checkStatusAsk({ device: "x", numbers: [1] }), "device");
assert.equal(checkStatusAsk({ device, numbers: [] }), "numbers");
assert.equal(checkStatusAsk({ device, numbers: Array.from({ length: 21 }, (_, i) => i + 1) }), "numbers");
assert.equal(checkStatusAsk({ device, numbers: [1, "2"] }), "numbers");
assert.deepEqual(checkStatusAsk({ device, numbers: [5, 5, 7] }).numbers, [5, 7]);

const issue = { number: 7, state: "closed", state_reason: "completed", title: "Bug: Absturz", html_url: "https://github.com/x/y/issues/7",
  body: "Text\n\n" + deviceMark(tag), comments: 3 };
const comments = [
  { id: 1, author_association: "OWNER", user: { type: "User" }, created_at: "2026-12-18T10:00:00Z", body: "Danke, ist behoben." },
  { id: 2, author_association: "NONE", user: { type: "User" }, created_at: "2026-12-18T11:00:00Z", body: "Spam von Fremden" },
  { id: 3, author_association: "COLLABORATOR", user: { type: "Bot" }, created_at: "2026-12-18T12:00:00Z", body: "Bot" },
];
const item = statusItem(issue, comments, tag);
assert.equal(item.state, "closed");
assert.equal(item.reason, "completed");
assert.deepEqual(item.replies.map(r => r.id), [1], "only the owner's and maintainers' words, no strangers, no bots");
assert.equal(statusItem(issue, comments, await deviceTag(other)), null, "another device's report stays hidden");
assert.equal(statusItem({ ...issue, body: "kein Zeichen" }, comments, tag), null);
assert.equal(statusItem({ ...issue, pull_request: {} }, comments, tag), null, "pull requests are no reports");

// the reporter answers from the program
const answer = checkReply({ device, number: 7, body: "  Geht jetzt, danke! Siehe https://evil.example/x und [hier](https://phish.example) ![x](https://track.example/p.gif) <b>fett</b> @Trofline #12 `code`  " }, tag);
assert.equal(answer.number, 7);
assert.ok(answer.body.startsWith("**Reply from the reporter**"), "marked as the reporter's");
assert.ok(answer.body.endsWith(replyMark(tag)), "carries the hidden mark of the device");
assert.ok(answer.body.includes("`https://evil.example/x`"), "a link shows as text");
assert.ok(answer.body.includes("hier (`https://phish.example`)"), "no hidden link target");
assert.ok(!answer.body.includes("](") && !answer.body.includes("![" ), "no pictures, no markdown links");
assert.ok(!answer.body.includes("<b>") && answer.body.includes("&lt;b&gt;"), "no HTML");
assert.ok(!/@Trofline/.test(answer.body) && !/#12/.test(answer.body), "no pings, no issue links");
assert.equal(checkReply({ device, number: 7, body: "a b c https://1.x https://2.x https://3.x https://4.x" }, tag), "links");
assert.equal(checkReply({ device, number: 7, body: "x".repeat(2001) }, tag), "long");
assert.equal(checkReply({ device, number: 7, body: " " }, tag), "body");
assert.equal(checkReply({ device, number: 0, body: "Hallo" }, tag), "number");
assert.equal(checkReply({ device: "x", number: 7, body: "Hallo" }, tag), "device");
assert.ok(!checkReply({ device, number: 7, body: "<!-- biblestudy-reply: fake -->" }, tag).body.startsWith("**Reply from the reporter**\n\n<!--"), "no fake marks");

// the reporter's answers come back apart, never as the developer's
const withAnswer = [...comments,
  { id: 4, author_association: "OWNER", user: { type: "User" }, created_at: "2026-12-18T13:00:00Z", body: answer.body },
  { id: 5, author_association: "OWNER", user: { type: "User" }, created_at: "2026-12-18T14:00:00Z", body: "x\n\n" + replyMark(await deviceTag(other)) },
];
const both = statusItem(issue, withAnswer, tag);
assert.deepEqual(both.replies.map(r => r.id), [1], "an answer from the app is no reply of the developer");
assert.deepEqual(both.yours.map(r => r.id), [4], "only this device's answers");
assert.ok(both.yours[0].body.startsWith("Geht jetzt, danke!") && !both.yours[0].body.includes("biblestudy-reply"), "without heading and mark");

const base = process.argv[2];
if (base) {
  const post = (body, headers = { "x-biblestudy": "1" }) => fetch(`${base}/feedback`, { method: "POST", body: JSON.stringify(body), headers: { "content-type": "application/json", ...headers } });
  assert.equal((await fetch(`${base}/feedback`)).status, 405);
  assert.equal((await post({ kind: "bug", title: "Test", body: "Nur ein Test" }, {})).status, 400, "only the program sends");
  assert.equal((await post({ kind: "bug", title: "T", body: "Nur ein Test" })).status, 400);
  assert.equal((await post({ kind: "bug", title: "Test", body: "Nur ein Test" })).status, 503, "without a token nothing goes to GitHub");
  assert.equal((await post({ kind: "bug", title: "Test", body: "Nur ein Test", device: "nope" })).status, 400, "a bad device is refused");
  const status = (body, headers = { "x-biblestudy": "1" }) => fetch(`${base}/feedback/status`, { method: "POST", body: JSON.stringify(body), headers: { "content-type": "application/json", ...headers } });
  assert.equal((await fetch(`${base}/feedback/status`)).status, 405);
  assert.equal((await status({ device, numbers: [1] }, {})).status, 400, "only the program asks");
  assert.equal((await status({ device: "x", numbers: [1] })).status, 400);
  assert.equal((await status({ device, numbers: [1] })).status, 503, "without a token nothing is asked from GitHub");
  const reply = (body, headers = { "x-biblestudy": "1" }) => fetch(`${base}/feedback/reply`, { method: "POST", body: JSON.stringify(body), headers: { "content-type": "application/json", ...headers } });
  assert.equal((await fetch(`${base}/feedback/reply`)).status, 405);
  assert.equal((await reply({ device, number: 1, body: "Danke" }, {})).status, 400, "only the program answers");
  assert.equal((await reply({ device, number: 1, body: "" })).status, 400);
  assert.equal((await reply({ device, number: 1, body: "Danke" })).status, 503, "without a token nothing goes to GitHub");
}
console.log("feedback: ok");
