// The relay for "Studying together" across networks (see RelayLink.cs in the program).
//
// Up to five BibleStudy programs meet in a room: GET /r/<room> as a WebSocket, where <room> is a hash of the room code (64 hex letters),
// so the relay never learns the code. Everything the programs send is sealed end to end; the relay cannot read it, it only passes it on.
//
// Every person in a room gets a small number (1 … 255). The relay speaks in text:
//   "hello <me> <others>"  to someone who comes in: their own number and those of the others already there (comma separated, may be empty)
//   "join <n>"             someone came in
//   "left <n>"             someone went
//   "full"                 the room already has five people (then the connection is closed)
// and answers the text "ping" with "pong" (without waking up, so a quiet room costs nothing).
// Binary messages: the first byte is the person it is for (0 = everybody else). The relay puts the number of the sender there instead and passes it on.
//
// Protection against misuse: at most five people per room, at most 256 KB per message, rooms hold nothing, and nothing is stored or logged.
//
// The internet mailbox of the device sync (see RelayCloudFolder.cs in the program): the devices of one sync group leave a sealed copy of each of
// their vaults here, so they need not be on at the same time and not in the same network. <box> is made from the pairing code (64 hex letters),
// the relay never learns the code, and everything in a box is sealed by the program (the names of the files too).
//   GET /s/<box>                  the list: {"files":[{"d":device,"f":file,"m":sealed name,"s":size,"t":time in ms}],"used":bytes,"quota":bytes}
//   GET /s/<box>/f/<device>/<file>  one file
//   PUT /s/<box>/f/<device>/<file>  stores one file (replaces it), the sealed name in the header x-meta; 413 when the box would be over its quota
//   DELETE /s/<box>               deletes the box with all it holds (a new pairing code after a device was lost)
//   GET /s/<box>/recovery          the sealed note of the recovery code (when and on which device it was made); 404 when there is none
//   PUT /s/<box>/recovery          sets it, the slot of the recovery code in the header x-slot (64 hex letters); the slot set before is deleted
// A box holds at most 50 MB and is deleted 90 days after it was last used, together with the slot of its recovery code.
//
// The slots of the recovery codes: a person writes the recovery code down; on a new device it opens the pairing code again, sealed with a key
// made from the recovery code. <slot> is made from the recovery code (64 hex letters), so the relay learns neither code.
//   GET /k/<slot>                  the sealed pairing code; 404 when the slot is not there (replaced, or gone after 90 days)
//   PUT /k/<slot>                  stores it (at most 256 bytes); only once: 409 when the slot is already there
// A slot lives as long as the box that links to it (see above); only that box can delete it.
//
// Feedback without a GitHub account (see MainWindow.Feedback.cs in the program):
//   POST /feedback  {"kind":"bug"|"idea"|"feedback","title":…,"body":…,"version":…,"os":…,"log":…(optional)}
// The relay opens an issue in the repository with the token it keeps as a secret (wrangler secret put GITHUB_TOKEN); the program never
// sees a token. Answers {"ok":true,"number":…,"url":…}; 400 for a bad report, 429 when too many came (5 an hour from one address,
// 40 a day in all), 503 when no token is set (then the program offers the GitHub page instead).
// With "device" (64 hex letters, a random secret that stays on the device) the issue also carries a hash of it as an invisible HTML comment,
// so that the program can later ask for its own reports:
//   POST /feedback/status  {"device":…,"numbers":[…]}   at most 20 numbers
// Answers {"items":[{"number","state":"open"|"closed","reason","title","url","replies":[{"id","at","body"}]}],"gone":[numbers]}: only issues
// whose hidden hash matches the secret (others count as gone, so nobody learns anything by guessing numbers), and of their comments only those of
// the owner and the maintainers (author_association OWNER/MEMBER/COLLABORATOR), never those of strangers. 429 when asked too often
// (30 an hour from one address, 1500 an hour in all), 503 without a token. The hash in a public issue cannot be used to ask: the relay hashes.
// The reporter's own answers written in the program come back apart, in "yours":[{"id","at","body"}] (older programs ignore them).
//   POST /feedback/reply  {"device":…,"number":…,"body":…}
// The reporter answers in the program: the relay adds the text as a comment to the issue, but only to an issue whose hidden hash matches the
// secret (others answer 404, like a missing one). The comment is posted with the token, so it is marked as the reporter's with a heading and
// an invisible <!-- biblestudy-reply: hash -->; links are shown as plain text (not clickable), pictures and HTML are left out, @names do not ping.
// Answers {"ok":true,"id":…,"at":…}; 400 for a bad text ("links" with more than 3 links), 404 not the device's report, 409 locked issue,
// 429 when too many came (10 an hour from one address, 20 a day from one device, 200 a day in all), 503 without a token.
//
// Errors the program sends by itself, only when the user ticked it (see errors.js, and ErrorReports.cs in the program):
//   POST /errors  {"reports":[…]}   at most 10; nothing that is not a word of the program gets in, and nothing of it is public
//   GET /errors/due, POST /errors/shown   for the workflow of the private repository (ERRORS_REPO_ID) that turns them into issues

import { errors, Reports } from "./errors.js";
export { Reports };

const MAX_PEOPLE = 5;
const MAX_MESSAGE = 256 * 1024;
const GONE_AFTER = 70_000;   // the programs ping every 20 seconds: whoever is silent this long has vanished (battery, network)

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname === "/" || url.pathname === "/health") {
      return new Response("BibleStudy relay: ok\n", { headers: { "content-type": "text/plain; charset=utf-8" } });
    }
    if (url.pathname === "/feedback") return feedback(request, env);
    if (url.pathname === "/feedback/status") return feedbackStatus(request, env);
    if (url.pathname === "/feedback/reply") return feedbackReply(request, env);
    if (url.pathname === "/errors" || url.pathname.startsWith("/errors/")) return errors(request, env, url.pathname, take, sha256);
    const s = url.pathname.match(/^\/s\/([0-9a-f]{64})(\/|$)/);
    if (s) return env.BOXES.get(env.BOXES.idFromName(s[1])).fetch(request);
    const k = url.pathname.match(/^\/k\/([0-9a-f]{64})$/);
    if (k) return env.KEYS.get(env.KEYS.idFromName(k[1])).fetch(request);
    const m = url.pathname.match(/^\/r\/([0-9a-f]{64})$/);
    if (!m) return new Response("not found\n", { status: 404 });
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") return new Response("expected a WebSocket\n", { status: 426 });
    return env.ROOMS.get(env.ROOMS.idFromName(m[1])).fetch(request);
  },
};

export class Room {
  constructor(state) {
    this.state = state;
    this.state.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
  }

  people() {
    return this.state.getWebSockets().filter(ws => ws.readyState === 1 && ws.deserializeAttachment()?.id);
  }

  async fetch() {
    const now = Date.now();
    for (const o of this.people()) {
      const a = o.deserializeAttachment();
      const last = Math.max(this.state.getWebSocketAutoResponseTimestamp(o)?.getTime() ?? 0, a.since ?? 0);
      if (now - last > GONE_AFTER) {
        try { o.close(4002, "gone"); } catch { }
        o.serializeAttachment({});
        this.tell(o, "left " + a.id);
      }
    }
    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    const others = this.people();
    if (others.length >= MAX_PEOPLE) {
      server.accept();
      server.send("full");
      server.close(4001, "full");
      return new Response(null, { status: 101, webSocket: client });
    }
    const used = new Set(others.map(o => o.deserializeAttachment().id));
    let id = 1;
    while (used.has(id)) id++;
    this.state.acceptWebSocket(server);
    server.serializeAttachment({ id, since: now });
    trySend(server, `hello ${id} ${[...used].sort((x, y) => x - y).join(",")}`);
    this.tell(server, "join " + id);
    return new Response(null, { status: 101, webSocket: client });
  }

  tell(except, text) {
    for (const o of this.people()) if (o !== except) trySend(o, text);
  }

  async webSocketMessage(ws, message) {
    if (typeof message === "string") return;   // only the relay itself speaks in text
    const me = ws.deserializeAttachment();
    if (!me?.id) return;
    if (message.byteLength > MAX_MESSAGE || message.byteLength < 2) { ws.close(1009, "too big"); return; }
    const now = Date.now();
    if (now - (me.since ?? 0) > 10_000) ws.serializeAttachment({ id: me.id, since: now });   // a message counts as a sign of life too
    const data = new Uint8Array(message.slice(0));
    const target = data[0];
    data[0] = me.id;
    for (const o of this.people()) {
      if (o === ws) continue;
      if (target === 0 || o.deserializeAttachment().id === target) trySend(o, data);
    }
  }

  async webSocketClose(ws, code) {
    const me = ws.deserializeAttachment();
    if (me?.id) this.tell(ws, "left " + me.id);
    ws.serializeAttachment({});
    try { ws.close(code === 1005 || code === 1006 ? 1000 : code, "bye"); } catch { }
  }

  async webSocketError(ws) {
    await this.webSocketClose(ws, 1011);
  }
}

function trySend(ws, data) {
  try { ws.send(data); } catch { }
}

// ---- the mailbox of the device sync ------------------------------------------------------------------------------------

const BOX_QUOTA = 50 * 1024 * 1024;
const BOX_KEEP = 90 * 24 * 3600 * 1000;
const CHUNK = 1024 * 1024;   // a value in the storage of a Durable Object may be 2 MB at most
const MAX_META = 1024;

const MAX_NOTE = 1024;
const MAX_SEALED_KEY = 256;

export class Box {
  constructor(state, env) {
    this.state = state;
    this.env = env;
    this.sql = state.storage.sql;
    this.tables();
  }

  /** Also after everything was deleted: the same object may get the next request at once. */
  tables() {
    this.sql.exec("CREATE TABLE IF NOT EXISTS files(dev TEXT, id TEXT, meta TEXT, size INTEGER, t INTEGER, PRIMARY KEY(dev, id))");
    this.sql.exec("CREATE TABLE IF NOT EXISTS chunks(dev TEXT, id TEXT, n INTEGER, data BLOB, PRIMARY KEY(dev, id, n))");
    this.sql.exec("CREATE TABLE IF NOT EXISTS recovery(one INTEGER PRIMARY KEY CHECK(one = 1), slot TEXT, note BLOB)");
  }

  async fetch(request) {
    const url = new URL(request.url);
    const f = url.pathname.match(/^\/s\/[0-9a-f]{64}\/f\/([0-9A-Za-z]{8,64})\/([0-9a-f]{32})$/);
    const whole = /^\/s\/[0-9a-f]{64}\/?$/.test(url.pathname);
    if (request.method === "GET" && whole) return this.list();
    if (request.method === "DELETE" && whole) return this.drop();
    if (/^\/s\/[0-9a-f]{64}\/recovery$/.test(url.pathname)) {
      if (request.method === "GET") return this.getRecovery();
      if (request.method === "PUT") return this.putRecovery(request);
      return new Response("method not allowed\n", { status: 405 });
    }
    if (!f) return new Response("not found\n", { status: 404 });
    const [, dev, id] = f;
    if (request.method === "GET") return this.get(dev, id);
    if (request.method === "PUT") return this.put(dev, id, request);
    return new Response("method not allowed\n", { status: 405 });
  }

  used() {
    return this.sql.exec("SELECT COALESCE(SUM(size), 0) AS u FROM files").one().u;
  }

  /** The box stays while it is used; 90 days after the last use it goes with all it holds (the slot of its recovery code too). */
  async keep() {
    const now = Date.now();
    const at = await this.state.storage.getAlarm();
    if (at === null || at < now + BOX_KEEP - 24 * 3600 * 1000) {
      await this.state.storage.setAlarm(now + BOX_KEEP);
      const slot = this.slot();
      if (slot) await this.tellSlot(slot, "touch");   // at most once a day: the slot lives as long as the box
    }
  }

  slot() {
    return this.sql.exec("SELECT slot FROM recovery").toArray()[0]?.slot ?? null;
  }

  async tellSlot(slot, what) {
    try { await this.env.KEYS.get(this.env.KEYS.idFromName(slot)).fetch("https://keys/" + what); } catch { }
  }

  getRecovery() {
    const row = this.sql.exec("SELECT note FROM recovery").toArray()[0];
    if (!row) return new Response("not found\n", { status: 404 });
    return new Response(new Uint8Array(row.note), { headers: { "content-type": "application/octet-stream" } });
  }

  async putRecovery(request) {
    const slot = request.headers.get("x-slot") ?? "";
    if (!/^[0-9a-f]{64}$/.test(slot)) return new Response("bad slot\n", { status: 400 });
    const note = new Uint8Array(await request.arrayBuffer());
    if (note.byteLength < 1 || note.byteLength > MAX_NOTE) return new Response("bad note\n", { status: 400 });
    const old = this.slot();
    this.sql.exec("INSERT OR REPLACE INTO recovery(one, slot, note) VALUES(1, ?, ?)", slot, note);
    if (old && old !== slot) await this.tellSlot(old, "drop");   // the old recovery code is no longer valid
    await this.tellSlot(slot, "touch");
    await this.keep();
    return Response.json({ ok: true });
  }

  /** The whole box goes at once (a new pairing code: the old one, perhaps on a lost device, should reach nothing any more). */
  async drop() {
    const slot = this.slot();
    if (slot) await this.tellSlot(slot, "drop");
    await this.state.storage.deleteAlarm();
    await this.state.storage.deleteAll();
    this.tables();
    return Response.json({ ok: true });
  }

  async list() {
    const files = this.sql.exec("SELECT dev AS d, id AS f, meta AS m, size AS s, t FROM files").toArray();
    if (files.length) await this.keep();
    return Response.json({ files, used: this.used(), quota: BOX_QUOTA });
  }

  get(dev, id) {
    const row = this.sql.exec("SELECT size FROM files WHERE dev = ? AND id = ?", dev, id).toArray()[0];
    if (!row) return new Response("not found\n", { status: 404 });
    const out = new Uint8Array(row.size);
    let at = 0;
    for (const c of this.sql.exec("SELECT data FROM chunks WHERE dev = ? AND id = ? ORDER BY n", dev, id)) {
      const part = new Uint8Array(c.data);
      out.set(part, at); at += part.byteLength;
    }
    return new Response(out, { headers: { "content-type": "application/octet-stream" } });
  }

  async put(dev, id, request) {
    const meta = request.headers.get("x-meta") ?? "";
    if (!/^[A-Za-z0-9_-]{1,1024}$/.test(meta) || meta.length > MAX_META) return new Response("bad name\n", { status: 400 });
    const told = Number(request.headers.get("content-length") ?? "0");
    const old = this.sql.exec("SELECT size FROM files WHERE dev = ? AND id = ?", dev, id).toArray()[0]?.size ?? 0;
    const room = BOX_QUOTA - (this.used() - old);
    if (told > room) return quotaFull(room);
    const body = new Uint8Array(await request.arrayBuffer());
    if (body.byteLength < 1) return new Response("empty\n", { status: 400 });
    const room2 = BOX_QUOTA - (this.used() - (this.sql.exec("SELECT size FROM files WHERE dev = ? AND id = ?", dev, id).toArray()[0]?.size ?? 0));
    if (body.byteLength > room2) return quotaFull(room2);
    this.state.storage.transactionSync(() => {
      this.sql.exec("DELETE FROM chunks WHERE dev = ? AND id = ?", dev, id);
      for (let n = 0, at = 0; at < body.byteLength; n++, at += CHUNK)
        this.sql.exec("INSERT INTO chunks(dev, id, n, data) VALUES(?, ?, ?, ?)", dev, id, n, body.subarray(at, at + CHUNK));
      this.sql.exec("INSERT OR REPLACE INTO files(dev, id, meta, size, t) VALUES(?, ?, ?, ?, ?)", dev, id, meta, body.byteLength, Date.now());
    });
    await this.keep();
    return Response.json({ used: this.used(), quota: BOX_QUOTA });
  }

  async alarm() {
    const slot = this.slot();
    if (slot) await this.tellSlot(slot, "drop");
    await this.state.storage.deleteAll();
    this.tables();
  }
}

/** The slot of one recovery code: the pairing code, sealed with a key from the recovery code. */
export class Key {
  constructor(state) {
    this.state = state;
    this.sql = state.storage.sql;
    this.tables();
  }

  tables() {
    this.sql.exec("CREATE TABLE IF NOT EXISTS sealed(one INTEGER PRIMARY KEY CHECK(one = 1), data BLOB)");
  }

  async fetch(request) {
    const url = new URL(request.url);
    // what the box of the group tells (the worker passes only /k/<slot> on, so nobody from outside can ask for this)
    if (url.pathname === "/touch") { if (this.data()) await this.state.storage.setAlarm(Date.now() + BOX_KEEP); return new Response("ok"); }
    if (url.pathname === "/drop") { await this.state.storage.deleteAlarm(); await this.state.storage.deleteAll(); this.tables(); return new Response("ok"); }
    if (request.method === "GET") {
      const data = this.data();
      if (!data) return new Response("not found\n", { status: 404 });
      return new Response(new Uint8Array(data), { headers: { "content-type": "application/octet-stream" } });
    }
    if (request.method === "PUT") {
      if (this.data()) return new Response("already there\n", { status: 409 });
      const body = new Uint8Array(await request.arrayBuffer());
      if (body.byteLength < 1 || body.byteLength > MAX_SEALED_KEY) return new Response("bad size\n", { status: 400 });
      this.sql.exec("INSERT INTO sealed(one, data) VALUES(1, ?)", body);
      await this.state.storage.setAlarm(Date.now() + BOX_KEEP);   // a slot no box links to goes after 90 days by itself
      return Response.json({ ok: true });
    }
    return new Response("method not allowed\n", { status: 405 });
  }

  data() {
    return this.sql.exec("SELECT data FROM sealed").toArray()[0]?.data ?? null;
  }

  async alarm() {
    await this.state.storage.deleteAll();
    this.tables();
  }
}

function quotaFull(room) {
  return Response.json({ error: "full", room: Math.max(0, room), quota: BOX_QUOTA }, { status: 413 });
}

// ---- feedback without a GitHub account -----------------------------------------------------------------------------------

const KINDS = { bug: ["bug", "Bug"], idea: ["enhancement", "Idea"], feedback: ["feedback", "Feedback"] };
const PER_ADDRESS = 5, PER_ADDRESS_WINDOW = 3600 * 1000;
const IN_ALL = 40, IN_ALL_WINDOW = 24 * 3600 * 1000;

async function feedback(request, env) {
  if (request.method !== "POST") return new Response("method not allowed\n", { status: 405 });
  if (request.headers.get("x-biblestudy") !== "1") return Response.json({ error: "bad" }, { status: 400 });
  if (Number(request.headers.get("content-length") ?? "0") > 32 * 1024) return Response.json({ error: "too big" }, { status: 413 });
  let r;
  try { r = await request.json(); } catch { return Response.json({ error: "bad" }, { status: 400 }); }
  const report = checkReport(r);
  if (typeof report === "string") return Response.json({ error: report }, { status: 400 });
  if (r.device !== undefined && r.device !== "") {
    if (!isDevice(r.device)) return Response.json({ error: "device" }, { status: 400 });
    report.body += "\n\n" + deviceMark(await deviceTag(r.device));
  }
  if (!env.GITHUB_TOKEN) return Response.json({ error: "not set up" }, { status: 503 });

  // the brake against misuse: the address is only kept as a hash, and only for an hour
  const ip = request.headers.get("cf-connecting-ip") ?? "local";
  const who = await sha256("feedback " + ip);
  if (!await take(env, "ip " + who, PER_ADDRESS, PER_ADDRESS_WINDOW)) return Response.json({ error: "slow down" }, { status: 429 });
  if (!await take(env, "all", IN_ALL, IN_ALL_WINDOW)) return Response.json({ error: "slow down" }, { status: 429 });

  const repo = env.GITHUB_REPO || "Trofline/BibleStudy";
  let gh;
  try {
    gh = await fetch(`https://api.github.com/repos/${repo}/issues`, {
      method: "POST",
      headers: {
        authorization: `Bearer ${env.GITHUB_TOKEN}`, accept: "application/vnd.github+json", "x-github-api-version": "2022-11-28",
        "user-agent": "biblestudy-relay", "content-type": "application/json",
      },
      body: JSON.stringify({ title: report.title, body: report.body, labels: report.labels }),
    });
  } catch { return Response.json({ error: "github" }, { status: 502 }); }
  if (!gh.ok) return Response.json({ error: "github", status: gh.status }, { status: 502 });
  const issue = await gh.json();
  return Response.json({ ok: true, number: issue.number, url: issue.html_url });
}

const STATUS_PER_ADDRESS = 30, STATUS_IN_ALL = 1500, STATUS_WINDOW = 3600 * 1000, STATUS_MAX_NUMBERS = 20;
const MAINTAINERS = new Set(["OWNER", "MEMBER", "COLLABORATOR"]);

/** The secret of a device: 64 hex letters (32 random bytes made by the program). */
export function isDevice(d) { return typeof d === "string" && /^[0-9a-f]{64}$/.test(d); }

/** What goes into the public issue: a hash of the secret, never the secret itself. Exported for the tests. */
export async function deviceTag(device) { return (await sha256("biblestudy feedback device " + device)).slice(0, 40); }
export function deviceMark(tag) { return `<!-- biblestudy-device: ${tag} -->`; }

async function feedbackStatus(request, env) {
  if (request.method !== "POST") return new Response("method not allowed\n", { status: 405 });
  if (request.headers.get("x-biblestudy") !== "1") return Response.json({ error: "bad" }, { status: 400 });
  if (Number(request.headers.get("content-length") ?? "0") > 4 * 1024) return Response.json({ error: "too big" }, { status: 413 });
  let r;
  try { r = await request.json(); } catch { return Response.json({ error: "bad" }, { status: 400 }); }
  const ask = checkStatusAsk(r);
  if (typeof ask === "string") return Response.json({ error: ask }, { status: 400 });
  if (!env.GITHUB_TOKEN) return Response.json({ error: "not set up" }, { status: 503 });

  const ip = request.headers.get("cf-connecting-ip") ?? "local";
  const who = await sha256("feedback status " + ip);
  if (!await take(env, "status ip " + who, STATUS_PER_ADDRESS, STATUS_WINDOW)) return Response.json({ error: "slow down" }, { status: 429 });
  if (!await take(env, "status all", STATUS_IN_ALL, STATUS_WINDOW)) return Response.json({ error: "slow down" }, { status: 429 });

  const repo = env.GITHUB_REPO || "Trofline/BibleStudy";
  const get = async path => {
    const res = await fetch(`https://api.github.com/repos/${repo}${path}`, {
      headers: { authorization: `Bearer ${env.GITHUB_TOKEN}`, accept: "application/vnd.github+json", "x-github-api-version": "2022-11-28", "user-agent": "biblestudy-relay" },
    });
    if (res.status === 404 || res.status === 410) return null;
    if (!res.ok) throw new Error("github " + res.status);
    return res.json();
  };
  const tag = await deviceTag(ask.device);
  try {
    const found = await Promise.all(ask.numbers.map(async n => {
      const issue = await get(`/issues/${n}`);
      if (!issue) return null;
      const comments = issue.comments > 0 && ownIssue(issue, tag) ? await get(`/issues/${n}/comments?per_page=100`) : [];
      return statusItem(issue, comments ?? [], tag);
    }));
    const items = found.filter(Boolean);
    const gone = ask.numbers.filter(n => !items.some(i => i.number === n));
    return Response.json({ items, gone });
  } catch { return Response.json({ error: "github" }, { status: 502 }); }
}

/** The device and the numbers asked for, or the reason why the question is refused. Exported for the tests. */
export function checkStatusAsk(r) {
  if (!r || typeof r !== "object" || !isDevice(r.device)) return "device";
  if (!Array.isArray(r.numbers) || r.numbers.length === 0 || r.numbers.length > STATUS_MAX_NUMBERS) return "numbers";
  if (!r.numbers.every(n => Number.isInteger(n) && n > 0 && n < 1e7)) return "numbers";
  return { device: r.device, numbers: [...new Set(r.numbers)] };
}

function ownIssue(issue, tag) {
  return !issue.pull_request && typeof issue.body === "string" && issue.body.includes(deviceMark(tag));
}

/** What the program learns about one issue: null when it is not one of the device's reports. Exported for the tests. */
export function statusItem(issue, comments, tag) {
  if (!issue || !ownIssue(issue, tag)) return null;
  // the relay posts the reporter's answers with the owner's token: they look like the owner's, so the hidden mark sets them apart
  const trusted = (Array.isArray(comments) ? comments : [])
    .filter(c => c && MAINTAINERS.has(c.author_association) && c.user?.type !== "Bot" && typeof c.body === "string");
  const isReply = c => c.body.includes(REPLY_MARK_START);
  const replies = trusted.filter(c => !isReply(c)).slice(-50).map(c => ({ id: c.id, at: c.created_at, body: c.body.slice(0, 8000) }));
  const yours = trusted.filter(c => c.body.includes(replyMark(tag))).slice(-50).map(c => ({ id: c.id, at: c.created_at, body: replyText(c.body) }));
  return {
    number: issue.number, state: issue.state === "closed" ? "closed" : "open", reason: issue.state_reason ?? null,
    title: String(issue.title ?? "").slice(0, 200), url: issue.html_url, replies, yours,
  };
}

// ---- the reporter answers from the program --------------------------------------------------------------------------------

const REPLY_PER_ADDRESS = 10, REPLY_ADDRESS_WINDOW = 3600 * 1000;
const REPLY_PER_DEVICE = 20, REPLY_IN_ALL = 200, REPLY_DAY = 24 * 3600 * 1000;
const REPLY_MAX = 2000, REPLY_MAX_LINKS = 3;
const REPLY_HEAD = "**Reply from the reporter** (sent from the app):";
const REPLY_MARK_START = "<!-- biblestudy-reply:";
export function replyMark(tag) { return `${REPLY_MARK_START} ${tag} -->`; }

/** The reporter's text as the program shows it again: without the heading and the mark. */
function replyText(body) {
  let t = body;
  const m = t.indexOf(REPLY_MARK_START);
  if (m >= 0) t = t.slice(0, m);
  if (t.startsWith(REPLY_HEAD)) t = t.slice(REPLY_HEAD.length);
  return t.trim().slice(0, 8000);
}

/** The comment made from what the program sent, or the reason why it is refused. Exported for the tests. */
export function checkReply(r, tag) {
  if (!r || typeof r !== "object" || !isDevice(r.device)) return "device";
  if (!Number.isInteger(r.number) || r.number <= 0 || r.number >= 1e7) return "number";
  if (typeof r.body !== "string") return "body";
  let t = r.body.replace(/\r\n?/g, "\n").replace(/[\u0000-\u0008\u000b-\u001f\u007f\u200b-\u200f\u202a-\u202e\u2066-\u2069]/g, "").trim();
  if (t.length < 2) return "body";
  if (t.length > REPLY_MAX) return "long";
  const links = t.match(/\b(?:https?:\/\/|www\.)\S+|\b[a-z0-9-]+(?:\.[a-z0-9-]+)*\.(?:com|net|org|io|me|ru|xyz|top|link|click|info|biz|app|site|online|shop)\b\S*/gi) ?? [];
  if (links.length > REPLY_MAX_LINKS) return "links";
  t = t
    .replace(/!\[([^\]]*)\]\(([^)]*)\)/g, "$1 $2")         // no pictures (they could track who opens the issue)
    .replace(/\[([^\]]*)\]\(([^)]*)\)/g, "$1 ($2)")        // no hidden link targets: the address shows
    .replace(/</g, "&lt;").replace(/>/g, "&gt;")               // no HTML (and no fake marks)
    .replace(/`/g, "ʼ")                                         // no code spans the links below could break out of
    .replace(/\b(?:https?:\/\/|www\.)[^\s()]+/gi, u => "`" + u + "`")   // links show as text, not clickable
    .replace(/@(?=[A-Za-z0-9-])/g, "@\u200b")                  // @names do not ping
    .replace(/#(?=\d)/g, "#\u200b");                          // no links to other issues
  return { number: r.number, body: `${REPLY_HEAD}\n\n${t}\n\n${replyMark(tag)}` };
}

async function feedbackReply(request, env) {
  if (request.method !== "POST") return new Response("method not allowed\n", { status: 405 });
  if (request.headers.get("x-biblestudy") !== "1") return Response.json({ error: "bad" }, { status: 400 });
  if (Number(request.headers.get("content-length") ?? "0") > 16 * 1024) return Response.json({ error: "too big" }, { status: 413 });
  let r;
  try { r = await request.json(); } catch { return Response.json({ error: "bad" }, { status: 400 }); }
  if (!r || !isDevice(r.device)) return Response.json({ error: "device" }, { status: 400 });
  const tag = await deviceTag(r.device);
  const reply = checkReply(r, tag);
  if (typeof reply === "string") return Response.json({ error: reply }, { status: 400 });
  if (!env.GITHUB_TOKEN) return Response.json({ error: "not set up" }, { status: 503 });

  const ip = request.headers.get("cf-connecting-ip") ?? "local";
  const who = await sha256("feedback reply " + ip);
  if (!await take(env, "reply ip " + who, REPLY_PER_ADDRESS, REPLY_ADDRESS_WINDOW)) return Response.json({ error: "slow down" }, { status: 429 });
  if (!await take(env, "reply device " + tag, REPLY_PER_DEVICE, REPLY_DAY)) return Response.json({ error: "slow down" }, { status: 429 });
  if (!await take(env, "reply all", REPLY_IN_ALL, REPLY_DAY)) return Response.json({ error: "slow down" }, { status: 429 });

  const repo = env.GITHUB_REPO || "Trofline/BibleStudy";
  const headers = {
    authorization: `Bearer ${env.GITHUB_TOKEN}`, accept: "application/vnd.github+json", "x-github-api-version": "2022-11-28", "user-agent": "biblestudy-relay",
  };
  try {
    const got = await fetch(`https://api.github.com/repos/${repo}/issues/${reply.number}`, { headers });
    if (got.status === 404 || got.status === 410) return Response.json({ error: "gone" }, { status: 404 });
    if (!got.ok) return Response.json({ error: "github", status: got.status }, { status: 502 });
    const issue = await got.json();
    if (!ownIssue(issue, tag)) return Response.json({ error: "gone" }, { status: 404 });
    if (issue.locked) return Response.json({ error: "locked" }, { status: 409 });
    const gh = await fetch(`https://api.github.com/repos/${repo}/issues/${reply.number}/comments`, {
      method: "POST", headers: { ...headers, "content-type": "application/json" }, body: JSON.stringify({ body: reply.body }),
    });
    if (gh.status === 403 || gh.status === 422) return Response.json({ error: "locked" }, { status: 409 });
    if (!gh.ok) return Response.json({ error: "github", status: gh.status }, { status: 502 });
    const c = await gh.json();
    // so the owner sees it in the issue list (the comment is posted with the owner's token, so GitHub sends no notice); a missing label is left off
    await fetch(`https://api.github.com/repos/${repo}/issues/${reply.number}/labels`, {
      method: "POST", headers: { ...headers, "content-type": "application/json" }, body: JSON.stringify({ labels: ["reply from app"] }),
    }).catch(() => {});
    return Response.json({ ok: true, id: c.id, at: c.created_at });
  } catch { return Response.json({ error: "github" }, { status: 502 }); }
}

/** The issue made from what the program sent, or the reason why it is refused. Exported for the tests. */
export function checkReport(r) {
  if (!r || typeof r !== "object") return "bad";
  const kind = KINDS[r.kind];
  if (!kind) return "kind";
  const text = (v, max) => typeof v === "string" ? v.replace(/\r\n?/g, "\n").replace(/[\u0000-\u0008\u000b-\u001f\u007f]/g, "").trim().slice(0, max) : "";
  const title = text(r.title, 120).replace(/\s+/g, " ");
  const body = text(r.body, 8000), version = text(r.version, 40), os = text(r.os, 120), log = text(r.log, 4000);
  if (title.length < 3) return "title";
  if (body.length < 5) return "body";
  // an @name in public text would ping that GitHub user: the zero-width space keeps the text but not the ping
  const quiet = s => s.replace(/@(?=[A-Za-z0-9-])/g, "@\u200b");
  let md = quiet(body) + "\n\n---\n" + `BibleStudy ${quiet(version) || "?"} · ${quiet(os) || "?"}` + "\n_Sent from the app, without a GitHub account._";
  if (log) md += "\n\n<details><summary>Last error in the log</summary>\n\n```\n" + log.replace(/```/g, "ʼʼʼ") + "\n```\n</details>";
  return { title: `${kind[1]}: ${quiet(title)}`, body: md, labels: [kind[0]] };
}

async function take(env, name, max, window) {
  const r = await env.GATES.get(env.GATES.idFromName(name)).fetch("https://gate/", { method: "POST", headers: { "x-max": String(max), "x-window": String(window) } });
  return r.status === 200;
}

async function sha256(s) {
  const d = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(s));
  return [...new Uint8Array(d)].map(b => b.toString(16).padStart(2, "0")).join("");
}

/** Counts the reports of one address (or of all) in a time window; forgets everything once the window is over. */
export class Gate {
  constructor(state) { this.state = state; }

  async fetch(request) {
    const max = Number(request.headers.get("x-max")), window = Number(request.headers.get("x-window"));
    const now = Date.now();
    const times = ((await this.state.storage.get("t")) ?? []).filter(t => now - t < window);
    if (times.length >= max) return new Response("no\n", { status: 429 });
    times.push(now);
    await this.state.storage.put("t", times);
    await this.state.storage.setAlarm(now + window);
    return new Response("ok\n");
  }

  async alarm() { await this.state.storage.deleteAll(); }
}
