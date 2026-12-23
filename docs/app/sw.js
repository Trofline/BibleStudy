// Keeps the page and every chapter you opened, so they come up again without a connection.
const SHELL = "bsweb-shell-1", TEXTS = "bsweb-texts-1", MAX = 1500;
const FILES = ["./", "app.css", "app.js", "api.js", "boot.js", "i18n.js", "refs.js", "store.js", "text.js", "manifest.webmanifest", "icon-192.png", "../fonts/CrimsonText-Regular.ttf", "../fonts/CrimsonText-Italic.ttf", "../fonts/CrimsonText-SemiBold.ttf"];

self.addEventListener("install", e => e.waitUntil(caches.open(SHELL).then(c => c.addAll(FILES.map(f => new Request(f, { cache: "no-cache" })))).then(() => self.skipWaiting())));
self.addEventListener("activate", e => e.waitUntil((async () => {
  // other pages of this site share the cache storage: only our own old ones go
  for (const k of await caches.keys()) if (k.startsWith("bsweb-") && k !== SHELL && k !== TEXTS) await caches.delete(k);
  await self.clients.claim();
})()));

/** The newest version when there is a connection, otherwise (or when it takes too long) the kept one. */
async function fresh(req, name, wait) {
  const cache = await caches.open(name);
  const net = fetch(req, { cache: "no-cache" }).then(async r => { if (r.ok) await cache.put(req, r.clone()); return r; });
  net.catch(() => {});
  const kept = await cache.match(req, { ignoreSearch: name === SHELL });
  if (!kept) return net;
  const late = new Promise(ok => setTimeout(ok, wait, kept));
  return Promise.race([net.then(r => (r.ok ? r : kept), () => kept), late]);
}
/** Texts do not change from one day to the next: the kept one first. */
async function kept(req) {
  const cache = await caches.open(TEXTS);
  const hit = await cache.match(req);
  if (hit) return hit;
  const r = await fetch(req);
  if (r.ok) {
    try {
      await cache.put(req, r.clone());
      const keys = await cache.keys();
      for (const k of keys.slice(0, Math.max(0, keys.length - MAX))) await cache.delete(k);
    } catch { /* storage full: shown anyway */ }
  }
  return r;
}
self.addEventListener("fetch", e => {
  const { request: req } = e, url = new URL(req.url);
  if (req.method !== "GET" || req.headers.has("range")) return;
  if (url.origin === location.origin) {
    // only this page and its fonts, never the rest of the site
    if (url.href.startsWith(self.registration.scope) || FILES.some(f => new URL(f, location).href === url.href)) e.respondWith(fresh(req, SHELL, 4000));
  } else if (url.origin === "https://bible.helloao.org") {
    if (/\/complete(\.simple)?\.json$/.test(url.pathname)) return;   // kept by the search itself
    e.respondWith(/available_translations|books\.json$/.test(url.pathname) ? fresh(req, TEXTS, 6000) : kept(req));
  } else if (url.origin === "https://raw.githubusercontent.com") e.respondWith(kept(req));
});
