// Where the texts come from: the Free Use Bible API (bible.helloao.org), the same source the program uses. This page itself ships no Bible text.
import { flatten } from "./text.js";

const BASE = "https://bible.helloao.org";
const LEXICON = "https://raw.githubusercontent.com/STEPBible/STEPBible-Data/master/Lexicons/";
const LEXICON_FILES = {
  G: "TBESG%20-%20Translators%20Brief%20lexicon%20of%20Extended%20Strongs%20for%20Greek%20-%20STEPBible.org%20CC%20BY.txt",
  H: "TBESH%20-%20Translators%20Brief%20lexicon%20of%20Extended%20Strongs%20for%20Hebrew%20-%20STEPBible.org%20CC%20BY.txt",
};

export class NotFound extends Error {}
export class Offline extends Error {}

const memory = new Map();   // the answers of this visit (the service worker keeps them for the next one)
const MAX = 80;

async function load(url) {
  let r;
  try { r = await fetch(url); } catch (e) { throw new Offline(String(e)); }
  if (r.status === 404) throw new NotFound(url);
  if (!r.ok) throw new Offline(`${r.status} ${url}`);
  return r;
}
function json(path) {
  if (memory.has(path)) return memory.get(path);
  const p = load(BASE + path).then(r => r.json());
  memory.set(path, p);
  p.catch(e => { if (!(e instanceof NotFound)) memory.delete(path); });   // "not there" stays so, a broken connection does not
  if (memory.size > MAX) memory.delete(memory.keys().next().value);
  return p;
}
const id = encodeURIComponent;

let list;
export function translations() {
  list ??= json("/api/available_translations.json").then(d => (d.translations ?? []).filter(t => typeof t?.id === "string" && t.id));
  list.catch(() => { list = undefined; });
  return list;
}
export const books = tr => json(`/api/${id(tr)}/books.json`).then(d => (d.books ?? []).toSorted((a, b) => a.order - b.order).map(b => ({
  id: b.id, name: b.commonName || b.name || b.id, chapters: b.numberOfChapters, first: b.firstChapterNumber ?? 1 })));
export const chapter = (tr, book, n) => json(`/api/${id(tr)}/${id(book)}/${n}.json`);
/** Strong's tags of a chapter; null when the translation has none. They are extra: a failure never stops the text. */
export const words = (tr, book, n, data) => ("thisChapterWordsLink" in data ? json(`/api/${id(tr)}/${id(book)}/${n}.words.json`).catch(() => null) : Promise.resolve(null));

const dataset = (name, book, n) => json(`/api/d/${name}/${id(book)}/${n}.json`).then(d => d.chapter, e => { if (e instanceof NotFound) return null; throw e; });
export const original = async (book, n, verse) => ((await dataset("bsb-interlinear", book, n))?.content?.find(v => v.verse === verse)?.words ?? []).toSorted((a, b) => (a.pos ?? 0) - (b.pos ?? 0));
export const crossRefs = async (book, n, verse) => ((await dataset("open-cross-ref", book, n))?.content?.find(v => v.verse === verse)?.references ?? []).toSorted((a, b) => (b.score ?? 0) - (a.score ?? 0));
export async function names(book, n) {
  const c = await dataset("theographic", book, n);
  return { people: c?.people ?? [], places: c?.places ?? [] };
}
export const nameEntry = async (kind, key) => { const d = await json(`/api/d/theographic/${kind}/${id(key)}.json`); return kind === "people" ? d.person : d.place; };

/** A whole translation for searching; `progress` gets the MB received so far. */
export async function complete(t, progress) {
  const path = t.simpleCompleteTranslationApiLink ?? t.completeTranslationApiLink ?? `/api/${id(t.id)}/complete.json`;
  const r = await load(new URL(path, BASE).href);
  const chunks = [];
  let n = 0;
  const reader = r.body.getReader();
  try {
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      chunks.push(value); n += value.length;
      progress?.(n / 1048576);
    }
  } catch (e) { throw new Offline(String(e)); }
  return flatten(JSON.parse(await new Blob(chunks).text()));
}

const lexicon = {};
/** Greek with the entry of Abbott-Smith; for Hebrew only the short meaning, because its long definitions may not be reused without asking (see StepLexicon.cs). */
export function parseLexicon(text, lang) {
  const map = new Map();
  for (const line of text.split("\n")) {
    const f = line.replace(/\r$/, "").split("\t");
    if (f.length < 8 || f[0].length !== 5 || f[0][0] !== lang || !/^\d{4}$/.test(f[0].slice(1))) continue;
    const n = Number(f[0].slice(1));
    if (!map.has(n)) map.set(n, { id: lang + n, word: f[3].trim(), translit: f[4].trim(), gloss: f[6].trim(), html: lang === "G" ? f[7] : "" });
  }
  return map;
}
export async function lookup(strong) {
  const m = /^([GH])0*(\d+)/i.exec(strong ?? "");
  if (!m) return null;
  const lang = m[1].toUpperCase();
  lexicon[lang] ??= load(LEXICON + LEXICON_FILES[lang]).then(r => r.text()).then(t => parseLexicon(t, lang));
  lexicon[lang].catch(() => { delete lexicon[lang]; });
  return (await lexicon[lang]).get(Number(m[2])) ?? null;
}
