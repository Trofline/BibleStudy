// Keeps the page and the program, so BibleStudy starts without a connection (and without loading 20 MB again).
const PAGE = "bsfull-page-1", PROGRAM = "bsfull-program", CDN = "https://cdn.jsdelivr.net/gh/Trofline/BibleStudy@";
const FILES = ["./", "main.js", "host.js", "host.css", "manifest.webmanifest"];

self.addEventListener("install", e => e.waitUntil(caches.open(PAGE).then(c => c.addAll(FILES.map(f => new Request(f, { cache: "no-cache" })))).then(() => self.skipWaiting())));
self.addEventListener("activate", e => e.waitUntil((async () => {
  // other pages of this site share the cache storage: only our own old ones go
  for (const k of await caches.keys()) if (k.startsWith("bsfull-") && k !== PAGE && k !== PROGRAM) await caches.delete(k);
  await self.clients.claim();
})()));

async function page(req) {
  const cache = await caches.open(PAGE);
  try { const r = await fetch(req, { cache: "no-cache" }); if (r.ok) await cache.put(req, r.clone()); return r; }
  catch (e) { const kept = await cache.match(req, { ignoreSearch: true }); if (kept) return kept; throw e; }
}
/** The files of one build never change. A file whose name carries its fingerprint is the same in the next build: it is not loaded again. */
async function program(req) {
  const cache = await caches.open(PROGRAM), url = req.url.split("?")[0], name = url.slice(url.lastIndexOf("/") + 1), stamped = /\.[a-z0-9]{10}\.\w+$/.test(name);
  const key = stamped ? CDN + "any/" + name : url;
  const kept = await cache.match(key);
  if (kept) return kept;
  const r = await fetch(req);
  if (r.ok) try { await cache.put(key, r.clone()); } catch { /* storage full: loaded again next time */ }
  if (r.ok && name === "dotnet.js") tidy(cache, r.clone(), url);
  return r;
}
/** A new build: what it does not name any more goes. */
async function tidy(cache, r, url) {
  const text = await r.text(), base = url.slice(0, url.lastIndexOf("/") + 1);
  for (const k of await cache.keys()) if (!k.url.startsWith(base) && !text.includes(k.url.slice(k.url.lastIndexOf("/") + 1))) await cache.delete(k);
}
self.addEventListener("fetch", e => {
  const { request: req } = e;
  if (req.method !== "GET" || req.headers.has("range")) return;
  if (req.url.startsWith(CDN)) e.respondWith(program(req));
  else if (FILES.some(f => new URL(f, location).href === req.url.split(/[?#]/)[0])) e.respondWith(page(req));
});
