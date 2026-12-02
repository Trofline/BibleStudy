// Checks the recovery codes against a running copy: start it with "npx wrangler dev", then "node test/recovery.test.mjs [http://127.0.0.1:8787]".
import assert from "node:assert/strict";
import { createHash, randomBytes } from "node:crypto";

const base = process.argv[2] ?? "http://127.0.0.1:8787";
const hex = () => createHash("sha256").update(randomBytes(16)).digest("hex");
const box = `${base}/s/${hex()}`;
const slot1 = hex(), slot2 = hex();
const sealed = randomBytes(60);

assert.equal((await fetch(`${base}/k/${slot1}`)).status, 404, "a slot that was never made");
assert.equal((await fetch(`${box}/recovery`)).status, 404, "a box without a recovery code");

// a recovery code is made: its slot first, then the box links to it
let r = await fetch(`${base}/k/${slot1}`, { method: "PUT", body: sealed });
assert.equal(r.status, 200, await r.clone().text());
assert.equal((await fetch(`${base}/k/${slot1}`, { method: "PUT", body: randomBytes(60) })).status, 409, "a slot is written only once");
r = await fetch(`${base}/k/${slot1}`);
assert.equal(r.status, 200);
assert.ok(Buffer.from(await r.arrayBuffer()).equals(sealed), "the sealed pairing code comes back as it went in");

const note1 = randomBytes(40);
r = await fetch(`${box}/recovery`, { method: "PUT", body: note1, headers: { "x-slot": slot1 } });
assert.equal(r.status, 200, await r.clone().text());
r = await fetch(`${box}/recovery`);
assert.ok(Buffer.from(await r.arrayBuffer()).equals(note1));

// a new recovery code: the old one stops working
assert.equal((await fetch(`${base}/k/${slot2}`, { method: "PUT", body: sealed })).status, 200);
assert.equal((await fetch(`${box}/recovery`, { method: "PUT", body: randomBytes(40), headers: { "x-slot": slot2 } })).status, 200);
assert.equal((await fetch(`${base}/k/${slot1}`)).status, 404, "the old recovery code is gone");
assert.equal((await fetch(`${base}/k/${slot2}`)).status, 200, "the new one works");

// a file in the box, then the whole box is deleted (a new pairing code): the recovery code goes with it
const dev = "a1b2c3d4e5f6", id = "0123456789abcdef0123456789abcdef";
assert.equal((await fetch(`${box}/f/${dev}/${id}`, { method: "PUT", body: randomBytes(100), headers: { "x-meta": "eA" } })).status, 200);
assert.equal((await fetch(box, { method: "DELETE" })).status, 200);
assert.deepEqual((await (await fetch(box)).json()).files, [], "the box is empty");
assert.equal((await fetch(`${box}/recovery`)).status, 404);
assert.equal((await fetch(`${base}/k/${slot2}`)).status, 404, "the recovery code of a deleted box is gone");
// the same box can be used again at once
assert.equal((await fetch(`${box}/f/${dev}/${id}`, { method: "PUT", body: randomBytes(100), headers: { "x-meta": "eA" } })).status, 200);
assert.equal((await (await fetch(box)).json()).files.length, 1);

// what is refused
assert.equal((await fetch(`${box}/recovery`, { method: "PUT", body: randomBytes(40), headers: { "x-slot": "abc" } })).status, 400, "a strange slot");
assert.equal((await fetch(`${box}/recovery`, { method: "PUT", body: randomBytes(2000), headers: { "x-slot": slot1 } })).status, 400, "too big");
assert.equal((await fetch(`${base}/k/${hex()}`, { method: "PUT", body: randomBytes(300) })).status, 400, "too big");
assert.equal((await fetch(`${base}/k/${slot1}`, { method: "DELETE" })).status, 405, "nobody deletes a slot from outside");
assert.equal((await fetch(`${base}/k/abc`)).status, 404, "not a slot");

console.log("recovery: all good");
