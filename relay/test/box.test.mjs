// Checks the mailbox of the device sync against a running copy: start it with "npx wrangler dev", then "node test/box.test.mjs [http://127.0.0.1:8787]".
import assert from "node:assert/strict";
import { createHash, randomBytes } from "node:crypto";

const base = process.argv[2] ?? "http://127.0.0.1:8787";
const box = `${base}/s/${createHash("sha256").update("box " + randomBytes(8).toString("hex")).digest("hex")}`;
const dev = "a1b2c3d4e5f6", id = "0123456789abcdef0123456789abcdef";

let r = await fetch(box);
assert.equal(r.status, 200);
assert.deepEqual((await r.json()).files, [], "a new box is empty");

const data = randomBytes(2_500_000);   // more than two pieces in the storage
r = await fetch(`${box}/f/${dev}/${id}`, { method: "PUT", body: data, headers: { "x-meta": "c2VhbGVk" } });
assert.equal(r.status, 200, await r.clone().text());

r = await fetch(box);
const list = await r.json();
assert.equal(list.files.length, 1);
assert.deepEqual({ d: list.files[0].d, f: list.files[0].f, m: list.files[0].m, s: list.files[0].s }, { d: dev, f: id, m: "c2VhbGVk", s: data.length });
assert.equal(list.used, data.length);

r = await fetch(`${box}/f/${dev}/${id}`);
assert.equal(r.status, 200);
assert.ok(Buffer.from(await r.arrayBuffer()).equals(data), "the file comes back as it went in");

// replacing a file frees the room of the old one
const small = randomBytes(1000);
r = await fetch(`${box}/f/${dev}/${id}`, { method: "PUT", body: small, headers: { "x-meta": "c2VhbGVk" } });
assert.equal(r.status, 200);
r = await fetch(`${box}/f/${dev}/${id}`);
assert.ok(Buffer.from(await r.arrayBuffer()).equals(small));
assert.equal((await (await fetch(box)).json()).used, 1000);

// the quota
// (refused before the body is read: the connection may be cut instead of the answer arriving; the program looks at "used" and "quota" first)
try {
  r = await fetch(`${box}/f/${dev}/ffffffffffffffffffffffffffffffff`, { method: "PUT", body: new Uint8Array(51 * 1024 * 1024), headers: { "x-meta": "eA" } });
  assert.equal(r.status, 413);
  assert.equal((await r.json()).error, "full");
} catch (e) { if (e.cause?.code !== "ECONNRESET") throw e; }
assert.equal((await (await fetch(box)).json()).files.length, 1, "nothing was stored");

// what is refused
assert.equal((await fetch(`${box}/f/${dev}/${id}`, { method: "PUT", body: small })).status, 400, "no name");
assert.equal((await fetch(`${box}/f/${dev}/${id}`, { method: "PUT", body: small, headers: { "x-meta": "a b" } })).status, 400, "a strange name");
assert.equal((await fetch(`${box}/f/x/${id}`)).status, 404, "a strange device");
assert.equal((await fetch(`${box}/f/${dev}/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa`)).status, 404, "no such file");
assert.equal((await fetch(`${box}/f/${dev}/${id}`, { method: "DELETE" })).status, 405);
assert.equal((await fetch(`${base}/s/abc`)).status, 404, "not a box");

console.log("box: all good");
