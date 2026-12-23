// What the reader keeps: settings, highlights, notes and bookmarks. All of it stays in this browser (localStorage), one entry per verse,
// so two open tabs never overwrite each other's verses. The key starts with "bsweb:" because every page of this site shares the storage.
const P = "bsweb:", V = P + "v:";
export const COLORS = ["yellow", "green", "blue", "pink", "purple"];
let blocked = false;   // private windows of some browsers refuse to save

const read = k => { try { return JSON.parse(localStorage.getItem(k)); } catch { return null; } };
const write = (k, v) => {
  try { v === null ? localStorage.removeItem(k) : localStorage.setItem(k, JSON.stringify(v)); blocked = false; return true; }
  catch { blocked = true; return false; }
};
export const cannotSave = () => blocked;

let settings = { ui: "", theme: "", size: 20, tr: "", tr2: "", last: null, words: true, jesus: true, intro: false, recent: [] };
{ const s = read(P + "settings"); if (s && typeof s === "object" && !Array.isArray(s)) settings = { ...settings, ...s }; }
export const get = k => settings[k];
export const set = (k, v) => { settings[k] = v; return write(P + "settings", settings); };

const keyOf = (book, chapter, verse) => `${V}${book}.${chapter}.${verse}`;
/** Only what this page can show: a file from elsewhere may hold anything. */
export function clean(e) {
  if (!e || typeof e !== "object") return null;
  const color = COLORS.includes(e.color) ? e.color : "";
  const note = typeof e.note === "string" ? e.note.slice(0, 100000) : "";
  const mark = e.mark === true;
  return color || note.trim() || mark ? { color, note, mark, t: Number.isFinite(e.t) ? e.t : 0 } : null;
}
export const entry = (book, chapter, verse) => clean(read(keyOf(book, chapter, verse)));
/** Changes a verse's entry; an entry with nothing left in it is removed. */
export function change(book, chapter, verse, what) {
  const next = clean({ color: "", note: "", mark: false, ...entry(book, chapter, verse), ...what, t: Date.now() });
  return write(keyOf(book, chapter, verse), next);
}
const REF = /^([1-6A-Z][A-Z0-9]{2})\.(\d{1,3})\.(\d{1,3})$/;
export function all() {
  const out = [];
  try {
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i);
      const m = k.startsWith(V) && REF.exec(k.slice(V.length));
      const e = m && clean(read(k));
      if (e) out.push({ book: m[1], chapter: +m[2], verse: +m[3], ...e });
    }
  } catch { /* no storage: nothing kept */ }
  return out;
}

export const backup = () => JSON.stringify({ format: "biblestudy-web", version: 1, saved: new Date().toISOString(), verses: Object.fromEntries(all().map(({ book, chapter, verse, ...e }) => [`${book}.${chapter}.${verse}`, e])) }, null, 1);

/** Reads a backup. The newer entry of a verse wins; two different notes are both kept. Returns how many verses changed, or -1 for another kind of file. */
export function restore(text) {
  let data;
  try { data = JSON.parse(text); } catch { return -1; }
  if (data?.format !== "biblestudy-web" || !data.verses || typeof data.verses !== "object") return -1;
  let n = 0;
  for (const [ref, raw] of Object.entries(data.verses)) {
    const m = REF.exec(ref), theirs = clean(raw);
    if (!m || !theirs) continue;
    const mine = entry(m[1], +m[2], +m[3]);
    const next = !mine ? theirs : { ...(theirs.t > mine.t ? theirs : mine) };
    if (mine && mine.note.trim() && theirs.note.trim() && mine.note !== theirs.note) {
      const [a, b] = theirs.t > mine.t ? [theirs.note, mine.note] : [mine.note, theirs.note];
      next.note = a.includes(b) ? a : b.includes(a) ? b : `${a}\n\n${b}`;
    } else if (mine) { next.note = next.note || mine.note || theirs.note; next.color ||= mine.color || theirs.color; next.mark ||= mine.mark || theirs.mark; }
    if (JSON.stringify(next) !== JSON.stringify(mine) && write(keyOf(m[1], +m[2], +m[3]), next)) n++;
  }
  return n;
}

export function forgetAll() { for (const e of all()) write(keyOf(e.book, e.chapter, e.verse), null); }
/** Called when another tab changed something. */
export const onOtherTab = f => addEventListener("storage", e => { if (!e.key || e.key.startsWith(V)) f(); });

// ---- whole translations for searching (IndexedDB, they are several MB) --------------------------------------------------
const db = () => new Promise((ok, no) => {
  const r = indexedDB.open("bsweb", 1);
  r.onupgradeneeded = () => r.result.createObjectStore("texts");
  r.onsuccess = () => ok(r.result); r.onerror = () => no(r.error);
});
async function tx(mode, f) {
  const d = await db();
  try {
    return await new Promise((ok, no) => {
      const t = d.transaction("texts", mode), r = f(t.objectStore("texts"));
      t.oncomplete = () => ok(r.result); t.onerror = t.onabort = () => no(t.error);
    });
  } finally { d.close(); }
}
export const texts = {
  get: id => tx("readonly", s => s.get(id)).catch(() => undefined),
  put: (id, rows) => tx("readwrite", s => s.put(rows, id)).then(() => true, () => false),
  drop: id => tx("readwrite", s => s.delete(id)).catch(() => {}),
  ids: () => tx("readonly", s => s.getAllKeys()).catch(() => []),
};
