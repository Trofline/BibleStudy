// Tests of the browser version (docs/app) that need no browser: node --test tests/web/*.test.mjs
import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { parseRef, refText, IDS, chapterCount } from "../../docs/app/refs.js";
import { parseChapter, flatten, matcher, mark, plain, noteFile, zip, crc32 } from "../../docs/app/text.js";
import { tables } from "../../docs/app/i18n.js";

const kept = new Map();
globalThis.localStorage = { getItem: k => kept.get(k) ?? null, setItem: (k, v) => kept.set(k, String(v)), removeItem: k => kept.delete(k), key: i => [...kept.keys()][i], get length() { return kept.size; } };
globalThis.addEventListener ??= () => {};
const store = await import("../../docs/app/store.js");
const { parseLexicon } = await import("../../docs/app/api.js");

test("passages in English and German", () => {
  const at = (s, extra) => { const r = parseRef(s, extra); return r && `${r.book} ${r.chapter}:${r.verse}-${r.end}`; };
  for (const [s, want] of [["John 3:16", "JHN 3:16-16"], ["joh 3,16", "JHN 3:16-16"], ["1. Kor 13,4-7", "1CO 13:4-7"], ["1Cor 13:4–7", "1CO 13:4-7"], ["Ps 23", "PSA 23:0-0"], ["Psalm 119,105", "PSA 119:105-105"],
    ["1. Mose 1", "GEN 1:0-0"], ["Römer 8.28", "ROM 8:28-28"], ["roemer", null], ["Song of Solomon 2:1", "SNG 2:1-1"], ["Jude 5", "JUD 1:5-5"], ["Philipp 4", "PHP 4:0-0"], ["Offb 22,21", "REV 22:21-21"], ["Johannes", "JHN 1:0-0"],
    ["love", null], ["in the beginning", null], ["John 99", null], ["", null], ["3:16", null], ["144000", null]]) assert.equal(at(s), want, s);
  assert.equal(at("Génesis 3", [{ id: "GEN", name: "Génesis" }]), "GEN 3:0-0");
  assert.equal(at("Бытие 1:1", [{ id: "GEN", name: "Бытие" }]), "GEN 1:1-1");
});
test("every book is found by its own names, and written the usual way", () => {
  for (const id of IDS) for (const l of ["en", "de"]) for (const short of [true, false]) assert.equal(parseRef(refText(id, 1, 2, 2, l, short))?.book, id, `${id} ${l} ${short}`);
  assert.equal(refText("JHN", 3, 16, 18, "de"), "Johannes 3,16–18");
  assert.equal(refText("JHN", 3, 16, 16, "en"), "John 3:16");
  assert.equal(IDS.reduce((n, id) => n + chapterCount(id), 0), 1189);
});

const chapter = { number: 3, content: [
  { type: "heading", content: ["A", "heading"] }, { type: "line_break" },
  { type: "verse", number: 1, content: [{ text: "Blessed is the man", poem: 1 }, { text: "who walks", poem: 2 }, { noteId: 4 }] },
  { type: "verse", number: 2, content: ["He said, ", { text: "Follow me.", wordsOfJesus: true }] }] };
test("a chapter with poetry, footnotes, words of Jesus and Strong's tags", () => {
  const b = parseChapter(chapter, { verses: { 2: [{ contentIndex: 1, start: 0, end: 6, strongs: ["G190"] }, { contentIndex: 1, start: 0, end: 6, strongs: ["G1"] }, { contentIndex: 1, start: 90, end: 99, strongs: ["G2"] }, { contentIndex: 0, start: 0, end: 2, lemma: "x" }] } });
  assert.deepEqual(b.map(x => x.type), ["heading", "break", "verse", "verse"]);
  assert.equal(b[2].text, "Blessed is the man who walks");
  assert.deepEqual(b[2].segs.filter(s => s.line).map(s => s.line), [1, 2]);
  assert.equal(b[2].segs.at(-1).note, 4);
  assert.deepEqual(b[3].segs, [{ text: "He said, ", jesus: false }, { text: "Follow", jesus: true, strongs: ["G190", "G1"] }, { text: " me.", jesus: true }]);
  assert.deepEqual(parseChapter(undefined), []);
});
test("a whole translation in both formats gives the same rows", () => {
  const simple = { books: [{ id: "PSA", chapters: [{ chapter: { number: 3, content: [{ type: "verse", number: 1, text: "Blessed is the man\nwho walks" }, { type: "verse", number: 2, text: "He said, Follow me." }] } }] }] };
  assert.deepEqual(flatten({ books: [{ id: "PSA", chapters: [{ chapter }] }] }), flatten(simple));
});
test("search: words, phrases, exclusion, accents, scripts without spaces", () => {
  const has = (text, q) => matcher(q)(plain(text));
  assert.ok(has("For God so loved the world", "god love")); assert.ok(!has("For God so loved the world", "ove"));
  assert.ok(has("For God so loved the world", '"so loved"')); assert.ok(!has("God loved so", '"so loved"')); assert.ok(!has("God so lovedx", '"so loved"'));
  assert.ok(!has("God so loved", "god -love")); assert.ok(has("Die Größe", "grösse")); assert.ok(has("Lord’s house", "lords"));
  assert.ok(has("起初神创造天地", "创造")); assert.equal(matcher("-only"), null); assert.equal(matcher("…"), null);
  assert.deepEqual(mark("He loved Lovely", "love").filter(x => x.hit).map(x => x.text), ["loved", "Lovely"]);
});
test("own entries: kept, removed when empty, backup and merge", () => {
  kept.clear();
  store.change("JHN", 3, 16, { note: "mine" }); store.change("JHN", 3, 17, { mark: true }); store.change("JHN", 3, 17, { mark: false });
  assert.deepEqual(store.all().map(e => [e.book, e.verse, e.note]), [["JHN", 16, "mine"]]);
  const file = JSON.parse(store.backup());
  assert.equal(store.restore(JSON.stringify(file)), 0);
  file.verses["JHN.3.16"] = { note: "other", color: "blue", t: 9e15 }; file.verses["ROM.8.28"] = { color: "red", note: 5, mark: true }; file.verses["../x"] = { mark: true }; file.verses["ROM.8.1"] = { color: "red" };
  assert.equal(store.restore(JSON.stringify(file)), 2);
  assert.equal(store.entry("JHN", 3, 16).note, "other\n\nmine"); assert.equal(store.entry("JHN", 3, 16).color, "blue");
  assert.deepEqual(store.entry("ROM", 8, 28), { color: "", note: "", mark: true, t: 0 });
  assert.equal(store.all().length, 2);
  assert.equal(store.restore("nonsense"), -1); assert.equal(store.restore("{}"), -1); assert.equal(store.restore("null"), -1);
});
test("notes for the app and the ZIP around them", async () => {
  // the program's side of this format: MarkdownImportTests.A_note_of_the_browser_version_comes_in
  assert.deepEqual(noteFile({ book: "1CO", chapter: 13, verse: 4, text: "Love\r\nis patient\n" }), { name: "1 Corinthians 13_4.md", text: '---\nverse: "1 Corinthians 13:4"\n---\n\n# 1 Corinthians 13:4\n\nLove\nis patient\n' });
  assert.equal(crc32(new TextEncoder().encode("123456789")), 0xcbf43926);
  const bytes = new DataView(await zip([{ name: "ä.md", text: "a" }, { name: "b.md", text: "bc" }]).arrayBuffer());
  assert.equal(bytes.getUint32(0, true), 0x04034b50); assert.equal(bytes.getUint16(bytes.byteLength - 12, true), 2);
  assert.equal(bytes.getUint32(bytes.getUint32(bytes.byteLength - 6, true), true), 0x02014b50);
});
test("the long Hebrew definitions of the lexicon are never passed on", () => {
  const row = l => `${l}0430\ta\tb\tword\ttranslit\tx\tgloss\tlong definition`;
  assert.equal(parseLexicon("intro\n" + row("H"), "H").get(430).html, ""); assert.equal(parseLexicon(row("G"), "G").get(430).html, "long definition");
});
test("texts: every key in both languages, every used key exists, the same placeholders", () => {
  assert.deepEqual(Object.keys(tables.de).sort(), Object.keys(tables.en).sort());
  for (const k in tables.en) assert.deepEqual([...new Set(tables.de[k].match(/\{\d\}/g))], [...new Set(tables.en[k].match(/\{\d\}/g))], k);
  for (const m of readFileSync(new URL("../../docs/app/app.js", import.meta.url), "utf8").matchAll(/\bt\("(\w+)"/g)) assert.ok(m[1] in tables.en, m[1]);
});
test("the service worker keeps every file of the page", () => {
  const dir = new URL("../../docs/app/", import.meta.url), sw = readFileSync(new URL("sw.js", dir), "utf8");
  for (const m of readFileSync(new URL("app.js", dir), "utf8").matchAll(/from "\.\/([\w.]+)"/g)) assert.ok(sw.includes(`"${m[1]}"`), m[1]);
});
