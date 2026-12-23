// Everything that only works on texts: the chapter format of the Free Use Bible API, searching, and the files for export. No page, no network.
import { fold, bookName } from "./refs.js";

/** Cuts a text at the Strong's tags; offsets of the tags are relative to the text. */
function split(text, jesus, tags) {
  const out = [];
  let pos = 0;
  for (const t of [...tags].sort((a, b) => a.start - b.start)) {
    if (t.start < pos || t.end > text.length || t.end <= t.start) continue;
    if (t.start > pos) out.push({ text: text.slice(pos, t.start), jesus });
    out.push({ text: text.slice(t.start, t.end), jesus, strongs: t.strongs });
    pos = t.end;
  }
  if (pos < text.length) out.push({ text: text.slice(pos), jesus });
  return out;
}

/**
 * A chapter of the API as blocks: { type: "heading"|"subtitle", text } | { type: "break" } | { type: "verse", n, segs, text }.
 * A segment is { text, jesus, strongs?, line? } or { note } (a footnote sits here). `line` = a line of poetry starts, with its indent.
 */
export function parseChapter(chapter, words) {
  const blocks = [];
  for (const item of chapter?.content ?? []) {
    if (item.type === "line_break") { blocks.push({ type: "break" }); continue; }
    if (item.type === "heading" || item.type === "hebrew_subtitle") {
      const text = (item.content ?? []).map(c => (typeof c === "string" ? c : c?.text ?? "")).join(" ").replace(/\s+/g, " ").trim();
      if (text) blocks.push({ type: item.type === "heading" ? "heading" : "subtitle", text });
      continue;
    }
    if (item.type !== "verse") continue;
    const tags = words?.verses?.[String(item.number)] ?? [];
    const segs = [];
    let ended = false;
    // lines of poetry come as parts of their own without a space between them
    const gap = next => {
      const last = segs.findLast(s => s.text)?.text;
      if (last && !/\s$/.test(last) && next && !/^\s/.test(next)) segs.push({ text: " " });
    };
    (item.content ?? []).forEach((part, index) => {
      const mine = [];
      for (const t of tags) {
        if (t.contentIndex !== index || !t.strongs?.length) continue;
        const same = mine.find(x => x.start === t.start && x.end === t.end);
        if (same) same.strongs = [...new Set([...same.strongs, ...t.strongs])];
        else mine.push({ start: t.start, end: t.end, strongs: t.strongs });
      }
      if (typeof part === "string") {
        if (ended) gap(part);
        segs.push(...split(part, false, mine));
        ended = false;
      } else if (part?.noteId !== undefined) segs.push({ text: "", note: part.noteId });
      else if (part?.lineBreak) ended = true;
      else if (typeof part?.text === "string") {
        if (ended || part.poem !== undefined) gap(part.text);
        const pieces = split(part.text, part.wordsOfJesus === true, mine);
        if (pieces.length && typeof part.poem === "number") pieces[0].line = Math.max(1, part.poem);
        segs.push(...pieces);
        ended = part.poem !== undefined;
      }
    });
    blocks.push({ type: "verse", n: item.number, segs, text: segs.map(s => s.text).join("").replace(/\s+/g, " ").trim() });
  }
  return blocks;
}

/** A complete translation (complete.simple.json, or complete.json for older ones) as rows [book, chapter, verse, text]. */
export function flatten(complete) {
  const rows = [];
  for (const b of complete.books ?? [])
    for (const c of b.chapters ?? []) {
      const ch = c.chapter ?? c;
      const simple = (ch.content ?? []).some(x => x.type === "verse" && typeof x.text === "string");
      const verses = simple ? ch.content.filter(x => x.type === "verse").map(x => ({ n: x.number, text: x.text.replace(/\s+/g, " ").trim() })) : parseChapter(ch).filter(x => x.type === "verse");
      for (const v of verses) if (v.text) rows.push([b.id, ch.number, v.n, v.text]);
    }
  return rows;
}

/** What was typed: words (all must occur, the beginning of a word is enough), "phrases" and -words that must not occur. */
export function parseQuery(q) {
  const terms = [];
  for (const m of q.matchAll(/(-?)(?:["“„«]([^"“”„«»]+)["”“»]|([^\s"“”„«»]+))/gu)) {
    const text = plain(m[2] ?? m[3]);
    if (text) terms.push({ not: m[1] === "-", phrase: m[2] !== undefined, text });
  }
  return terms;
}

/** Folded text with every sign that is no letter or digit as one space. */
export const plain = s => fold(s).replace(/['’ʼ]/g, "").replace(/[^\p{L}\p{N}]+/gu, " ").trim();

// scripts written without spaces between the words have no beginning of a word to look for
const NO_SPACES = /[\p{sc=Han}\p{sc=Hiragana}\p{sc=Katakana}\p{sc=Thai}\p{sc=Lao}\p{sc=Khmer}\p{sc=Myanmar}]/u;

export function matcher(query) {
  const terms = typeof query === "string" ? parseQuery(query) : query;
  const need = terms.filter(t => !t.not), no = terms.filter(t => t.not);
  if (!need.length) return null;
  const has = (hay, t) => NO_SPACES.test(t.text) ? hay.replaceAll(" ", "").includes(t.text.replaceAll(" ", ""))
    : t.phrase ? (" " + hay + " ").includes(" " + t.text + " ") : (" " + hay).includes(" " + t.text);
  return folded => need.every(t => has(folded, t)) && !no.some(t => has(folded, t));
}

/** The parts of a text for showing a hit: [{ text, hit }]. */
export function mark(text, query) {
  const words = new Set(parseQuery(query).filter(t => !t.not).flatMap(t => (t.phrase ? t.text.split(" ").map(w => "=" + w) : t.text.split(" "))));
  const out = [];
  for (const m of text.matchAll(/[\p{L}\p{M}\p{N}'’ʼ]+|[^\p{L}\p{M}\p{N}'’ʼ]+/gu)) {
    const w = plain(m[0]);
    const hit = !!w && [...words].some(x => (x[0] === "=" ? w === x.slice(1) : w.startsWith(x) || (NO_SPACES.test(x) && w.includes(x))));
    const last = out.at(-1);
    if (last && last.hit === hit) last.text += m[0]; else out.push({ text: m[0], hit });
  }
  return out;
}

/** A note as the Markdown file the program reads as the note of its verse ("verse:" in the head, see MarkdownImport.cs). */
export function noteFile(note) {
  // "Song", because the program does not find a place behind a name of several words ("Song of Solomon 1:2")
  const book = note.book === "SNG" ? "Song" : bookName(note.book, "en"), verse = `${book} ${note.chapter}:${note.verse}`;
  const text = note.text.replace(/\r\n?/g, "\n").trim();
  return { name: `${book} ${note.chapter}_${note.verse}.md`, text: `---\nverse: "${verse}"\n---\n\n# ${verse}\n\n${text}\n` };
}

const CRC = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0; });
export function crc32(bytes) { let c = 0xffffffff; for (const b of bytes) c = CRC[(c ^ b) & 255] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; }

/** A ZIP file (stored, not compressed) of text files [{ name, text }]. */
export function zip(files) {
  const enc = new TextEncoder(), parts = [], dir = [];
  let at = 0;
  const now = new Date();
  const time = (now.getHours() << 11) | (now.getMinutes() << 5) | (now.getSeconds() >> 1);
  const day = ((now.getFullYear() - 1980) << 9) | ((now.getMonth() + 1) << 5) | now.getDate();
  const head = (sig, size) => { const v = new DataView(new ArrayBuffer(size)); v.setUint32(0, sig, true); return v; };
  for (const f of files) {
    const name = enc.encode(f.name), data = enc.encode(f.text), crc = crc32(data);
    const fill = (v, o) => { // from "version needed" on, both headers are alike; 0x800 = names in UTF-8
      v.setUint16(o, 20, true); v.setUint16(o + 2, 0x800, true); v.setUint16(o + 6, time, true); v.setUint16(o + 8, day, true);
      v.setUint32(o + 10, crc, true); v.setUint32(o + 14, data.length, true); v.setUint32(o + 18, data.length, true); v.setUint16(o + 22, name.length, true);
    };
    const local = head(0x04034b50, 30); fill(local, 4);
    const entry = head(0x02014b50, 46); entry.setUint16(4, 20, true); fill(entry, 6); entry.setUint32(42, at, true);
    parts.push(new Uint8Array(local.buffer), name, data);
    dir.push(new Uint8Array(entry.buffer), name);
    at += 30 + name.length + data.length;
  }
  const size = dir.reduce((n, d) => n + d.length, 0);
  const end = head(0x06054b50, 22);
  end.setUint16(8, files.length, true); end.setUint16(10, files.length, true); end.setUint32(12, size, true); end.setUint32(16, at, true);
  return new Blob([...parts, ...dir, new Uint8Array(end.buffer)], { type: "application/zip" });
}
