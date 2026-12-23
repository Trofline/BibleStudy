// The page: bar, chapter, verse panel, search, own notes, dialogs. Every text is set as text (never as HTML), so nothing a server or a file sends can run.
import * as api from "./api.js";
import * as store from "./store.js";
import { t, use, ui, languages } from "./i18n.js";
import { IDS, GROUPS, bookName, bookShort, refText, parseRef, groupOf, isNew } from "./refs.js";
import { parseChapter, matcher, mark, plain, noteFile, zip } from "./text.js";

const $ = s => document.querySelector(s);
const main = $("#main"), side = $("#side"), bar = $("#bar");

function h(tag, props, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v === undefined || v === null || v === false) continue;
    if (k.startsWith("on")) e.addEventListener(k.slice(2), v);
    else if (k === "class") e.className = v;
    else if (k === "value") e.value = v;
    else e.setAttribute(k, v === true ? "" : v);
  }
  e.append(...kids.flat().filter(k => k !== null && k !== undefined && k !== false));
  return e;
}
const ICONS = {
  prev: "M15 5l-7 7 7 7", next: "M9 5l7 7-7 7", close: "M6 6l12 12M18 6L6 18", search: "M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14zM16 16l5 5",
  columns: "M4 5h7v14H4zM13 5h7v14h-7z", mark: "M7 4h10v16l-5-4-5 4z", note: "M5 4h14v11l-5 5H5zM14 20v-5h5", text: "M4 19l5-14 5 14M6 14h6M16 19l2.5-7 2.5 7M17 17h3",
  copy: "M9 9h11v11H9zM5 15H4V4h11v1", link: "M10 14a4 4 0 0 0 6 0l3-3a4 4 0 0 0-6-6l-1 1M14 10a4 4 0 0 0-6 0l-3 3a4 4 0 0 0 6 6l1-1", more: "M12 5v14M5 12h14", down: "M6 9l6 6 6-6",
};
function icon(name) {
  const ns = "http://www.w3.org/2000/svg", s = document.createElementNS(ns, "svg"), p = document.createElementNS(ns, "path");
  s.setAttribute("viewBox", "0 0 24 24"); s.setAttribute("class", "icon"); s.setAttribute("aria-hidden", "true"); p.setAttribute("d", ICONS[name]); s.append(p);
  return s;
}
const iconBtn = (name, label, onclick, more) => h("button", { type: "button", class: "ib", title: label, "aria-label": label, onclick, ...more }, icon(name));
let toastTimer;
function toast(text) { const b = $("#toast"); b.textContent = text; b.classList.add("on"); clearTimeout(toastTimer); toastTimer = setTimeout(() => b.classList.remove("on"), 3200); }
const web = u => (/^https?:\/\//i.test(u ?? "") ? u : null);

// ---- where we are -------------------------------------------------------------------------------------------------------
const at = { view: "read", tr: "", book: "JHN", chapter: 1, verse: 0, end: 0, q: "" };
let list = [], bookList = [], run = 0;
const info = id => list.find(x => x.id === id);
// book names in the language of the page; for a Bible in a language the page does not speak, the names that Bible uses
const nameOf = book => (["eng", "deu", undefined].includes(info(at.tr)?.language) && IDS.includes(book) ? bookName(book, ui()) : bookList.find(b => b.id === book)?.name ?? bookName(book, ui()));
const ref = (book, c, v, e, short) => refText(book, c, v, e, ui(), short, nameOf(book));
const readHash = (tr, book, c, v, e) => `#/read/${encodeURIComponent(tr)}/${book}/${c}${v ? "/" + v + (e > v ? "-" + e : "") : ""}`;
const go = hash => { if (location.hash === hash) route(); else location.hash = hash; };
const open = (book, c, v, e) => go(readHash(at.tr, book, c, v, e));

function startTranslation() {
  const langs = ui() === "de" ? ["de", ...navigator.languages] : navigator.languages;
  const want = { de: "deu_l12", es: "spa_r09", fr: "fra_lsg", ru: "rus_syn", en: "BSB" };
  for (const l of langs) { const id = want[l.slice(0, 2)]; if (id && (!list.length || info(id))) return id; }
  return "BSB";
}

async function route() {
  let p;
  try { p = location.hash.replace(/^#\/?/, "").split("/").map(decodeURIComponent); } catch { p = []; }
  if (p[0] === "search" && p[1]) { at.view = "search"; at.q = p.slice(1).join("/"); }
  else if (p[0] === "mine") at.view = "mine";
  else {
    at.view = "read";
    const last = store.get("last") ?? {};
    const m = /^(\d{1,3})(?:-(\d{1,3}))?$/.exec(p[4] ?? "");
    const linked = p[0] === "read" && /^[A-Za-z0-9_-]{2,40}$/.test(p[1] ?? "") && /^[1-6A-Z][A-Z0-9]{2}$/.test(p[2] ?? "") && /^\d{1,3}$/.test(p[3] ?? "");
    at.tr = linked ? p[1] : store.get("tr") || startTranslation();
    at.book = linked ? p[2] : last.book ?? "JHN"; at.chapter = linked ? +p[3] : last.chapter ?? 1;
    at.verse = linked && m ? +m[1] : 0; at.end = linked && m ? Math.max(+m[1], +(m[2] ?? m[1])) : 0;
  }
  if (!at.tr) at.tr = store.get("tr") || startTranslation();
  drawBar();
  if (at.view === "read") await showChapter(); else { closeSide(true); main.removeAttribute("aria-busy"); at.view === "search" ? await showSearch() : showMine(); }
}

// ---- bar ----------------------------------------------------------------------------------------------------------------
function drawBar() {
  const tr = info(at.tr), tr2 = store.get("tr2"), old = $("#q"), typing = old && document.activeElement === old ? [old.selectionStart, old.selectionEnd] : null;
  const box = h("input", { type: "search", id: "q", placeholder: t("search"), "aria-label": t("search"), autocomplete: "off", spellcheck: "false", enterkeyhint: "search", value: at.view === "search" ? at.q : typing ? old.value : "" });
  bar.replaceChildren(
    h("a", { class: "brand", href: "../", title: t("website") }, h("img", { src: "icon-192.png", alt: "", width: 28, height: 28 }), h("span", {}, "BibleStudy")),
    h("div", { class: "where" },
      h("button", { type: "button", class: "pill strong", onclick: pickPlace, title: t("open") }, h("span", { class: "full" }, ref(at.book, at.chapter)), h("span", { class: "short" }, ref(at.book, at.chapter, 0, 0, true)), icon("down")),
      h("button", { type: "button", class: "pill", onclick: () => pickTranslation("tr"), title: t("tr") }, tr?.shortName || at.tr, icon("down")),
      h("button", { type: "button", class: "pill" + (tr2 ? " on" : ""), onclick: () => pickTranslation("tr2"), title: t("compare"), "aria-label": t("compare") }, icon("columns"), tr2 ? h("span", { class: "wide" }, info(tr2)?.shortName || tr2) : null)),
    h("form", { role: "search", onsubmit: e => { e.preventDefault(); box.blur(); find(box.value); } }, icon("search"), box),
    h("div", { class: "tools" },
      iconBtn("mark", t("mine"), () => (at.view === "mine" ? open(at.book, at.chapter) : go("#/mine")), { "aria-pressed": String(at.view === "mine") }),
      iconBtn("text", t("settings"), showSettings)));
  if (typing) { box.focus({ preventScroll: true }); box.setSelectionRange(...typing); }
}
function find(q) {
  q = q.trim();
  if (!q) return;
  const r = parseRef(q, bookList);
  if (r) open(r.book, r.chapter, r.verse, r.end); else go("#/search/" + encodeURIComponent(q));
}

// ---- dialogs ------------------------------------------------------------------------------------------------------------
function dialog(title, body, cls = "") {
  const d = h("dialog", { class: cls, "aria-label": title });
  d.append(h("div", { class: "dhead" }, h("h2", {}, title), iconBtn("close", t("close"), () => d.close())), body);
  d.addEventListener("click", e => { if (e.target === d) d.close(); });
  d.addEventListener("close", () => d.remove());
  document.body.append(d);
  d.showModal();
  return d;
}
function pickPlace() {
  const body = h("div", { class: "dbody" });
  const d = dialog(t("open"), body, "tall");
  const groups = GROUPS.map(g => [g[0], bookList.filter(b => groupOf(b.id) === g[0])]);
  groups.push(["other", bookList.filter(b => groupOf(b.id) === "other")]);
  const chapters = b => {
    const nums = Array.from({ length: b.chapters }, (_, i) => i + (b.first || 1));
    if (nums.length === 1) { d.close(); return open(b.id, nums[0]); }
    body.replaceChildren(h("button", { type: "button", class: "pill", onclick: books }, icon("prev"), nameOf(b.id)),
      h("div", { class: "nums" }, nums.map(n => h("button", { type: "button", "aria-current": b.id === at.book && n === at.chapter ? "true" : null, "aria-label": t("chapter", n), onclick: () => { d.close(); open(b.id, n); } }, String(n)))));
    body.scrollTop = 0; body.querySelector(".nums button").focus();
  };
  const books = () => {
    body.replaceChildren(...groups.filter(g => g[1].length).map(([g, bs]) => h("section", { class: "g-" + g }, h("h3", {}, t(g)),
      h("div", { class: "books" }, bs.map(b => h("button", { type: "button", "aria-current": b.id === at.book ? "true" : null, onclick: () => chapters(b) }, nameOf(b.id)))))));
    const cur = body.querySelector("[aria-current]");
    cur?.scrollIntoView({ block: "center" }); cur?.focus({ preventScroll: true });
  };
  if (bookList.length) books(); else body.append(h("p", { class: "muted" }, t("offline")));
}
function pickTranslation(which) {
  const second = which === "tr2";
  const now = second ? store.get("tr2") : at.tr;
  const out = h("div", { class: "trlist" }), box = h("input", { type: "search", placeholder: t("trFind"), "aria-label": t("trFind"), autocomplete: "off" });
  const d = dialog(second ? t("compare") : t("tr"), h("div", { class: "dbody" }, box, out), "tall");
  const choose = id => {
    d.close();
    if (id) store.set("recent", [id, ...store.get("recent").filter(x => x !== id)].slice(0, 6));
    if (second) { store.set("tr2", id); drawBar(); if (at.view === "read") showChapter(); }
    else { store.set("tr", id); at.tr = id; if (at.view === "search") { drawBar(); showSearch(); } else go(readHash(id, at.book, at.chapter, at.verse, at.end)); }
  };
  const row = x => h("button", { type: "button", class: "tr", "aria-current": x.id === now ? "true" : null, onclick: () => choose(x.id) },
    h("b", {}, x.name || x.englishName), h("small", {}, [x.languageName && x.languageEnglishName && x.languageName !== x.languageEnglishName ? `${x.languageName} (${x.languageEnglishName})` : x.languageEnglishName || x.languageName || x.language, x.shortName, x.numberOfBooks < 66 ? t("partial", x.numberOfBooks) : ""].filter(Boolean).join(" · ")));
  const own = { en: "eng", de: "deu", es: "spa", fr: "fra", ru: "rus" };
  const first = [...new Set([ui(), ...navigator.languages.map(l => l.slice(0, 2))].map(l => own[l]).filter(Boolean)), "grc", "hbo"];
  const rank = x => { const i = first.indexOf(x.language); return i < 0 ? 99 : i; };
  const sorted = list.toSorted((a, b) => rank(a) - rank(b) || (a.languageEnglishName ?? "").localeCompare(b.languageEnglishName ?? "") || (b.numberOfBooks >= 66) - (a.numberOfBooks >= 66) || (a.name ?? "").localeCompare(b.name ?? ""));
  const draw = () => {
    const words = plain(box.value).split(" ").filter(Boolean);
    const hits = sorted.filter(x => { const hay = " " + plain([x.name, x.englishName, x.shortName, x.languageName, x.languageEnglishName, x.id].filter(Boolean).join(" ")); return words.every(w => hay.includes(" " + w)); });
    const recent = words.length ? [] : store.get("recent").map(info).filter(Boolean);
    out.replaceChildren(...[
      second && !words.length && now ? h("button", { type: "button", class: "tr", onclick: () => choose("") }, h("b", {}, t("noCompare"))) : null,
      recent.length ? h("h3", {}, t("recent")) : null, ...recent.map(row),
      h("h3", {}, t("trCount", hits.length)), ...hits.slice(0, 150).map(row), hits.length ? null : h("p", { class: "muted" }, t("trNone"))].filter(Boolean));
  };
  box.addEventListener("input", draw); draw(); box.focus();
}

// ---- the chapter --------------------------------------------------------------------------------------------------------
/** A chapter as blocks; without a connection from the text kept for searching. */
async function chapterOf(tr, book, n) {
  try {
    const data = await api.chapter(tr, book, n);
    const words = store.get("words") ? await api.words(tr, book, n, data) : null;
    return { blocks: parseChapter(data.chapter, words), notes: data.chapter.footnotes ?? [], audio: Object.values(data.thisChapterAudioLinks ?? {}).find(u => /^https:/.test(u)), tagged: !!words };
  } catch (e) {
    if (!(e instanceof api.Offline)) throw e;
    const rows = (await store.texts.get(tr))?.rows?.filter(r => r[0] === book && r[1] === n);
    if (!rows?.length) throw e;
    return { blocks: rows.map(r => ({ type: "verse", n: r[2], segs: [{ text: r[3] }], text: r[3] })), notes: [] };
  }
}
const message = (text, ...more) => h("div", { class: "message" }, h("p", {}, text), ...more);
const retry = () => h("button", { type: "button", class: "btn", onclick: () => start() }, t("retry"));

let shown = "", verses = new Map();   // the chapter on the page, so choosing a verse does not load it again
async function showChapter() {
  const tr2 = store.get("tr2") !== at.tr ? store.get("tr2") : "";
  const key = [at.tr, tr2, at.book, at.chapter, store.get("words"), ui()].join("|");
  if (key === shown && main.querySelector(".verse")) { select(at.verse, at.end, true); return; }
  const my = ++run;
  shown = "";
  if (!main.querySelector(".chapter")) main.replaceChildren(message(t("loading")));
  // until the new chapter is there the old one is still on the page: a tap on it must not mark a verse of the new one
  closeSide(true); main.setAttribute("aria-busy", "true");
  let one, two = null;
  try {
    const [books, first, second] = await Promise.all([api.books(at.tr).catch(e => { if (e instanceof api.NotFound) throw e; return []; }), chapterOf(at.tr, at.book, at.chapter), tr2 ? chapterOf(tr2, at.book, at.chapter).catch(() => ({ blocks: [], notes: [] })) : null]);
    if (my !== run) return;
    bookList = books.length ? books : IDS.map(id => ({ id, name: bookName(id, ui()), chapters: 0 })); one = first; two = second;
  } catch (e) {
    if (my !== run) return;
    main.removeAttribute("aria-busy"); closeSide(true);
    if (e instanceof api.NotFound) api.books(at.tr).then(b => { if (my === run) { bookList = b; drawBar(); } }, () => {});
    main.replaceChildren(e instanceof api.NotFound ? message(t("noChapter"), h("button", { type: "button", class: "btn", onclick: pickPlace }, t("open")), " ", h("button", { type: "button", class: "btn", onclick: () => pickTranslation("tr") }, t("tr"))) : message(t("offline"), retry()));
    return;
  }
  main.removeAttribute("aria-busy");
  store.set("last", { book: at.book, chapter: at.chapter });
  store.set("tr", at.tr);
  drawBar();
  document.title = `${ref(at.book, at.chapter)} · BibleStudy`;
  verses = new Map(one.blocks.filter(b => b.type === "verse").map(b => [b.n, b]));

  const info1 = info(at.tr), info2 = info(tr2);
  const page = h("article", { class: "chapter g-" + groupOf(at.book) + (two ? " two" : "") + (store.get("jesus") ? " jesus" : "") });
  page.append(h("header", {}, h("p", { class: "kicker" }, t(groupOf(at.book))), h("h1", { dir: "auto" }, `${nameOf(at.book)} ${at.chapter}`),
    one.audio ? h("details", { class: "audio" }, h("summary", {}, t("listen")), h("audio", { controls: true, preload: "none", src: one.audio })) : null));
  const text = h("div", { class: "text" });
  if (two) {
    text.append(h("div", { class: "row head" }, h("span", { dir: "auto" }, info1?.name ?? at.tr), h("span", { dir: "auto" }, info2?.name ?? tr2)));
    const right = new Map(two.blocks.filter(b => b.type === "verse").map(b => [b.n, b]));
    for (const n of [...new Set([...verses.keys(), ...right.keys()])].sort((a, b) => a - b)) {
      const cell = (b, i, notes) => (b ? verseEl(b, i, notes) : h("p", { class: "verse none muted" }, t("noHere")));
      text.append(h("div", { class: "row" }, cell(verses.get(n), info1, one.notes), cell(right.get(n), info2, two.notes)));
      if (!verses.has(n)) verses.set(n, right.get(n));
    }
  } else {
    let gap = false;
    for (const b of one.blocks) {
      if (b.type === "break") { gap = true; continue; }
      const el = b.type === "verse" ? verseEl(b, info1, one.notes) : h(b.type === "heading" ? "h2" : "p", { class: b.type, dir: info1?.textDirection ?? "auto", lang: null }, b.text);
      if (gap) el.classList.add("para");
      gap = false; text.append(el);
    }
  }
  page.append(text, pager(), h("footer", { class: "source" }, licence(info1, at.tr), two ? licence(info2, tr2) : null));
  main.replaceChildren(...(store.get("intro") ? [] : [intro()]), page);
  shown = key;
  paint();
  if (at.verse) select(at.verse, at.end, true); else { closeSide(true); scrollTo(0, 0); }
  const next = step(1);
  if (next) setTimeout(() => { if (my === run) chapterOf(at.tr, ...next).catch(() => {}); }, 1200);
}
const intro = () => { const b = h("div", { class: "intro" }, h("p", {}, t("intro")), h("button", { type: "button", class: "btn main", onclick: () => { store.set("intro", true); b.remove(); } }, t("introOk"))); return b; };
function licence(x, id) {
  if (!x) return h("p", {}, id);
  const url = web(x.licenseUrl);
  return h("p", {}, h("span", { dir: "auto" }, x.name), x.licenseNotice ? " · " + x.licenseNotice : x.license?.publicDomain ? " · " + t("publicDomain") : "", url ? [" · ", h("a", { href: url, target: "_blank", rel: "noopener noreferrer" }, t("licence"))] : "");
}
function verseEl(b, tr, notes) {
  const p = h("p", { class: "verse", "data-v": b.n, dir: tr?.textDirection ?? "auto" });
  const number = h("button", { type: "button", class: "vn", "aria-label": t("verse", b.n) }, String(b.n));
  p.append(number);
  let line = null;
  for (const s of b.segs) {
    if (s.line) { line = h("span", { class: "line l" + Math.min(3, s.line) }); if (p.childNodes.length === 1 && p.firstChild === number) line.append(number); p.append(line); }
    const into = line ?? p;
    if (s.note !== undefined) {
      const text = notes.find(f => f.noteId === s.note)?.text;
      if (text) into.append(h("button", { type: "button", class: "fn", "aria-expanded": "false", "aria-label": t("footnote"), "data-note": text }, "*"));
    } else if (s.strongs || s.jesus) into.append(h("span", { class: [s.jesus ? "j" : "", s.strongs ? "w" : ""].join(" ").trim(), "data-s": s.strongs?.join(" ") }, s.text));
    else into.append(s.text);
  }
  return p;
}
/** The chapter before or after this one, also in the next book. */
function step(d) {
  const i = bookList.findIndex(b => b.id === at.book);
  if (i < 0 || !bookList[i].chapters) return null;
  const b = bookList[i], c = at.chapter + d, last = x => x.chapters + (x.first || 1) - 1;
  if (c >= (b.first || 1) && c <= last(b)) return [b.id, c];
  const o = bookList[i + d];
  return o ? [o.id, d > 0 ? o.first || 1 : last(o)] : null;
}
const pager = () => h("nav", { class: "pager" }, [[-1, "prev"], [1, "next"]].map(([d, n]) => {
  const s = step(d);
  return s ? h("a", { class: "btn", href: readHash(at.tr, ...s), "aria-label": t(n) + ": " + ref(...s) }, d < 0 ? icon("prev") : null, ref(...s), d > 0 ? icon("next") : null) : h("span");
}));
/** Highlights, bookmarks and notes of the shown verses. */
function paint() {
  for (const p of main.querySelectorAll(".verse[data-v]")) {
    const e = store.entry(at.book, at.chapter, +p.dataset.v);
    if (e?.color) p.dataset.color = e.color; else delete p.dataset.color;
    p.classList.toggle("marked", !!e?.mark); p.classList.toggle("noted", !!e?.note.trim());
  }
}
function select(v, end, scroll) {
  at.verse = v; at.end = Math.max(v, end || v);
  let first = null;
  for (const p of main.querySelectorAll(".verse[data-v]")) {
    const on = !!v && +p.dataset.v >= v && +p.dataset.v <= at.end;
    p.classList.toggle("sel", on);
    p.querySelector(".vn").setAttribute("aria-pressed", String(on));
    if (on) first ??= p;
  }
  if (!first) { closeSide(true); return; }
  showSide();
  // on the phone the panel covers the lower half: the beginning of the verse goes to the top of what is left
  if (scroll) first.scrollIntoView({ block: matchMedia("(max-width:820px)").matches ? "start" : "center" });
}
function choose(v, end) {
  history.replaceState(null, "", readHash(at.tr, at.book, at.chapter, v, end));
  select(v, end, false);
}
main.addEventListener("click", e => {
  const fn = e.target.closest(".fn");
  if (fn) {
    const openNow = fn.nextElementSibling?.classList.contains("fntext");
    openNow ? fn.nextElementSibling.remove() : fn.after(h("span", { class: "fntext", dir: "auto" }, fn.dataset.note));
    fn.setAttribute("aria-expanded", String(!openNow));
    return;
  }
  const p = e.target.closest(".verse[data-v]");
  if (!p || main.hasAttribute("aria-busy") || e.target.closest("a, .fntext") || !getSelection().isCollapsed) return;   // selecting text to copy is no tap
  const v = +p.dataset.v, word = e.target.closest("[data-s]");
  if (e.shiftKey && at.verse) return choose(Math.min(v, at.verse), Math.max(v, at.end));
  if (word && store.get("words")) {
    tab = "original"; wanted = word.dataset.s.split(" ");
    wantedNth = [...p.querySelectorAll("[data-s]")].filter(x => x.dataset.s === word.dataset.s).indexOf(word);
    return choose(v, v);
  }
  wanted = [];
  if (v === at.verse && at.end === v) closeSide(); else choose(v, v);
});

// ---- the verse panel ----------------------------------------------------------------------------------------------------
let tab = "original", wanted = [], wantedNth = 0, sideRun = 0;
function closeSide(quiet) {
  sideRun++; side.hidden = true; side.replaceChildren(); document.body.classList.remove("panel");
  if (quiet) return;
  const was = main.querySelector(`.verse[data-v="${at.verse}"] .vn`);
  history.replaceState(null, "", readHash(at.tr, at.book, at.chapter));
  at.verse = at.end = 0;
  main.querySelectorAll(".sel").forEach(p => { p.classList.remove("sel"); p.querySelector(".vn").setAttribute("aria-pressed", "false"); });
  was?.focus({ preventScroll: true });
}
const chosen = () => Array.from({ length: at.end - at.verse + 1 }, (_, i) => at.verse + i).filter(v => verses.has(v));
function changeChosen(what) {
  const ok = chosen().map(v => store.change(at.book, at.chapter, v, what)).every(Boolean);
  paint(); if (!ok) toast(t("notSaved")); return ok;
}
async function copy(text) { try { await navigator.clipboard.writeText(text); toast(t("copied")); } catch { toast(t("copyFail")); } }

function showSide() {
  const my = ++sideRun, { book, chapter, verse } = at;
  const e = store.entry(book, chapter, verse);
  const tools = h("div", { class: "vtools" },
    h("div", { class: "colors", role: "group", "aria-label": t("highlight") }, store.COLORS.map(c => h("button", { type: "button", class: "swatch " + c, title: t(c), "aria-label": t("highlight") + ": " + t(c), "aria-pressed": String(e?.color === c), onclick: () => { changeChosen({ color: store.entry(book, chapter, verse)?.color === c ? "" : c }); showSide(); } }))),
    iconBtn("mark", e?.mark ? t("marked") : t("mark"), () => { changeChosen({ mark: !e?.mark }); showSide(); }, { "aria-pressed": String(!!e?.mark) }),
    iconBtn("copy", t("copy"), () => copy(`${chosen().map(v => verses.get(v).text).join(" ")}\n${ref(book, chapter, verse, at.end)} (${info(at.tr)?.shortName || at.tr})`)),
    iconBtn("link", t("link"), () => copy(location.href)),
    verses.has(at.end + 1) ? iconBtn("more", t("more"), () => choose(at.verse, at.end + 1)) : null);
  const body = h("div", { class: "sbody", id: "sbody", role: "tabpanel", tabindex: "-1" });
  const tabs = ["original", "refs", "names", "note"];
  const strip = h("div", { class: "stabs", role: "tablist", onkeydown: k => {
    const d = k.key === "ArrowRight" ? 1 : k.key === "ArrowLeft" ? -1 : 0;
    if (d) { k.preventDefault(); k.stopPropagation(); pick(tabs[(tabs.indexOf(tab) + d + tabs.length) % tabs.length]); strip.querySelector("[aria-selected=true]").focus(); }
  } }, tabs.map(x => h("button", { type: "button", role: "tab", "data-t": x, "aria-controls": "sbody", onclick: () => pick(x) }, t(x))));
  const fill = async f => {
    const mine = ++sideRun;
    body.replaceChildren(h("p", { class: "muted" }, t("loading")));
    try { const r = await f(); if (mine === sideRun) body.replaceChildren(...r); }
    catch { if (mine === sideRun) body.replaceChildren(h("p", { class: "muted" }, t("offline")), h("button", { type: "button", class: "btn", onclick: () => fill(f) }, t("retry"))); }
  };
  const pick = x => {
    tab = x;
    strip.querySelectorAll("button").forEach(b => { b.setAttribute("aria-selected", String(b.dataset.t === x)); b.tabIndex = b.dataset.t === x ? 0 : -1; });
    if (x === "note") { sideRun++; body.replaceChildren(...notePart(book, chapter, verse)); }
    else fill({ original: () => originalPart(book, chapter, verse), refs: () => refsPart(book, chapter, verse), names: () => namesPart(book, chapter, verse) }[x]);
  };
  side.replaceChildren(h("div", { class: "shead" }, h("h2", {}, ref(book, chapter, verse, at.end)), iconBtn("close", t("close"), () => closeSide())), tools, strip, body);
  side.setAttribute("aria-label", ref(book, chapter, verse, at.end));
  side.hidden = false; document.body.classList.add("panel");
  if (my === sideRun) pick(tab);
}
const strongNo = s => /^([GH])0*(\d+)/i.exec(s ?? "")?.slice(1).join("").toUpperCase() ?? "";
async function originalPart(book, chapter, verse) {
  const words = await api.original(book, chapter, verse);
  if (!words.length) return [h("p", { class: "muted" }, t("noOriginal"))];
  const greek = words[0].language === "greek", card = h("div", { class: "entry", "aria-live": "polite" });
  const letter = greek ? "G" : "H";
  // the tags of a translation say "G26", the interlinear only "26"
  const idOf = w => strongNo(/^\d/.test(w.strongs ?? "") ? letter + w.strongs : w.strongs);
  const btns = words.map(w => h("button", { type: "button", class: "word", "aria-pressed": "false", onclick: e => { show(w, e.currentTarget); card.scrollIntoView({ block: "nearest" }); } }, h("b", { lang: greek ? "grc" : "hbo", dir: greek ? "ltr" : "rtl" }, w.text), w.transliteration ? h("i", {}, w.transliteration) : null, h("span", {}, w.gloss || "–")));
  let last = 0;
  const show = async (w, btn) => {
    const my = ++last;
    btns.forEach(b => b.setAttribute("aria-pressed", String(b === btn)));
    const id = idOf(w), out = h("div");
    card.replaceChildren(h("h3", {}, h("span", { class: "orig", lang: greek ? "grc" : "hbo", dir: greek ? "ltr" : "rtl" }, w.text), " ", h("small", {}, [w.transliteration, id].filter(Boolean).join(" · "))),
      h("p", {}, w.gloss || ""), w.parsingFull || w.parsing ? h("p", { class: "muted" }, w.parsingFull || w.parsing) : "", out);
    if (!id) return;
    out.append(h("p", { class: "muted" }, t("loading")));
    try {
      const x = await api.lookup(id);
      if (my !== last) return;
      out.replaceChildren(...(x ? [h("h4", {}, t("dict")), h("p", {}, h("span", { class: "orig small", lang: greek ? "grc" : "hbo" }, x.word), " ", h("i", {}, x.translit), " – ", x.gloss), ...long(htmlText(x.html))] : []));
    } catch { if (my === last) out.replaceChildren(h("p", { class: "muted" }, t("offline"))); }
  };
  // "the world" carries two numbers, article and noun: the noun is meant. A word that occurs twice in the verse: the same one of them.
  const small = ["G3588", "H853"], ids = wanted.map(strongNo), real = ids.filter(x => !small.includes(x));
  const same = words.flatMap((w, n) => ((real.length ? real : ids).includes(idOf(w)) ? [n] : []));
  const i = same[wantedNth] ?? same[0] ?? -1;
  if (i >= 0) queueMicrotask(() => { show(words[i], btns[i]); setTimeout(() => btns[i].scrollIntoView({ block: "nearest" })); });
  return [h("div", { class: "words", dir: greek ? "ltr" : "rtl" }, btns), card];
}
/** The lexicon's small HTML as plain paragraphs. DOMParser runs no scripts and loads nothing. */
const htmlText = s => new DOMParser().parseFromString((s ?? "").replace(/<br\s*\/?>/gi, "\n"), "text/html").body.textContent.replaceAll("__", "  ").split("\n").map(x => x.trim()).filter(Boolean);
function long(paras) {
  if (!paras.length) return [];
  const rest = paras.join("\n").length > 420;
  return rest ? [h("details", { class: "long" }, h("summary", {}, t("showMore")), paras.map(p => h("p", {}, p)))] : paras.map(p => h("p", {}, p));
}
async function refsPart(book, chapter, verse) {
  const refs = await api.crossRefs(book, chapter, verse);
  if (!refs.length) return [h("p", { class: "muted" }, t("noRefs"))];
  const box = h("div", { class: "refs" }), more = h("button", { type: "button", class: "btn", onclick: () => add() }, t("showMore"));
  let n = 0;
  const tr = at.tr;
  const add = () => {
    for (const r of refs.slice(n, n += 12)) {
      const end = !r.endChapter || r.endChapter === r.chapter ? r.endVerse ?? r.verse : r.verse, text = h("span", { dir: "auto" }, "…");
      box.append(h("a", { href: readHash(tr, r.book, r.chapter, r.verse, end) }, h("b", {}, ref(r.book, r.chapter, r.verse, end)), text));
      chapterOf(tr, r.book, r.chapter).then(c => { text.textContent = c.blocks.filter(b => b.type === "verse" && b.n >= r.verse && b.n <= Math.min(end, r.verse + 3)).map(b => b.text).join(" "); }, () => { text.textContent = ""; });
    }
    more.hidden = n >= refs.length;
  };
  add();
  return [box, more];
}
async function namesPart(book, chapter, verse) {
  const { people, places } = await api.names(book, chapter);
  const everyone = [...people.map(p => ({ ...p, kind: "people" })), ...places.map(p => ({ ...p, kind: "places" }))];
  if (!everyone.length) return [h("p", { class: "muted" }, t("noNames"))];
  const card = h("div", { class: "entry", "aria-live": "polite" });
  let last = 0;
  const show = async p => {
    const my = ++last;
    card.replaceChildren(h("p", { class: "muted" }, t("loading")));
    try {
      const x = await api.nameEntry(p.kind, p.id);
      if (my !== last) return;
      const refs = x.references ?? [], text = (x.description ?? []).filter(s => typeof s === "string");
      card.replaceChildren(h("h3", {}, x.name), ...text.map(s => h("p", {}, s)), refs.length ? h("h4", {}, t("mentions", refs.length)) : "",
        h("p", { class: "chips" }, refs.slice(0, 60).map(r => h("a", { href: readHash(at.tr, r.book, r.chapter, r.verse) }, ref(r.book, r.chapter, r.verse, 0, true)))));
      card.scrollIntoView({ block: "nearest" });
    } catch { if (my === last) card.replaceChildren(h("p", { class: "muted" }, t("offline"))); }
  };
  const chips = ps => h("p", { class: "chips" }, ps.map(p => h("button", { type: "button", onclick: () => show(p) }, p.name)));
  const here = everyone.filter(p => p.verses?.includes(verse)), others = everyone.filter(p => !here.includes(p));
  return [here.length ? h("h4", {}, t("inVerse")) : "", here.length ? chips(here) : "", others.length ? h("h4", {}, t("inChapter")) : "", others.length ? chips(others) : "", card];
}
function notePart(book, chapter, verse) {
  const state = h("p", { class: "muted", role: "status" });
  const box = h("textarea", { placeholder: t("noteHint"), "aria-label": t("note"), dir: "auto", value: store.entry(book, chapter, verse)?.note ?? "", oninput: () => {
    const ok = store.change(book, chapter, verse, { note: box.value });
    state.textContent = ok ? t("noteSaved") : t("notSaved"); state.classList.toggle("bad", !ok);
    if (at.book === book && at.chapter === chapter) paint();
    if (ok) navigator.storage?.persist?.().catch(() => {});
  } });
  return [box, state];
}

// ---- search -------------------------------------------------------------------------------------------------------------
const folded = { id: "", rows: [], plain: [] };
async function showSearch() {
  const my = ++run, q = at.q, tr = at.tr;
  shown = "";
  document.title = `${t("searchTitle", q)} · BibleStudy`;
  const out = h("div", {}, h("p", { class: "muted" }, t("loading")));
  main.replaceChildren(h("section", { class: "results" }, h("button", { type: "button", class: "pill", onclick: () => open(at.book, at.chapter) }, icon("prev"), t("back")),
    h("h1", {}, t("searchTitle", q)), h("p", { class: "muted" }, t("searchIn", info(tr)?.name ?? tr)), out));
  scrollTo(0, 0);
  if (!bookList.length) bookList = await api.books(tr).catch(() => []);
  const kept = folded.id === tr ? folded : await store.texts.get(tr);
  if (my !== run) return;
  const load = async () => {
    const state = h("p", { class: "muted", role: "status" }, t("loading"));
    out.replaceChildren(state);
    try {
      const x = info(tr) ?? { id: tr };
      const rows = await api.complete(x, mb => { state.textContent = t("got", mb.toFixed(1)); });
      const ok = await store.texts.put(tr, { rows, sha: x.sha256 ?? "" });
      if (my !== run) return;
      if (!ok) toast(t("notKept"));
      await results(out, tr, rows, q, my);
    } catch { if (my === run) out.replaceChildren(message(t("offline"), h("button", { type: "button", class: "btn", onclick: load }, t("retry")))); }
  };
  if (kept?.rows?.length) await results(out, tr, kept.rows, q, my);
  else out.replaceChildren(h("div", { class: "message" }, h("p", {}, t("needText")), h("button", { type: "button", class: "btn main", onclick: load }, t("needBtn"))));
}
async function results(out, tr, rows, q, my) {
  if (folded.id !== tr) {
    out.replaceChildren(h("p", { class: "muted", role: "status" }, t("preparing")));
    const texts = [];
    for (let i = 0; i < rows.length; i++) {
      texts.push(plain(rows[i][3]));
      if (i % 3000 === 2999) { await new Promise(r => setTimeout(r)); if (my !== run) return; }   // the page stays usable meanwhile
    }
    Object.assign(folded, { id: tr, rows, plain: texts });
  }
  const test = matcher(q), hits = test ? folded.rows.filter((_, i) => test(folded.plain[i])) : [];
  if (!hits.length) return out.replaceChildren(h("p", {}, t("noResults")), h("p", { class: "muted" }, t("searchHelp")));
  const count = new Map();
  for (const r of hits) count.set(r[0], (count.get(r[0]) ?? 0) + 1);
  const top = Math.max(...count.values()), order = b => { const i = IDS.indexOf(b); return i < 0 ? 99 : i; };
  const dir = info(tr)?.textDirection ?? "auto";
  const listEl = h("div", { class: "refs" }), more = h("button", { type: "button", class: "btn", onclick: () => add() }, t("showMore")), head = h("p", { class: "count", role: "status" });
  let where = "", part = hits, n = 0;
  const add = () => {
    for (const [b, c, v, text] of part.slice(n, n += 60)) listEl.append(h("a", { href: readHash(tr, b, c, v) }, h("b", {}, ref(b, c, v)), h("span", { dir }, mark(text, q).map(x => (x.hit ? h("mark", {}, x.text) : x.text)))));
    more.hidden = n >= part.length;
  };
  const filters = h("div", { class: "chips", role: "group" }), bars = h("div", { class: "bars", role: "group" });
  const draw = () => {
    part = hits.filter(r => !where || (where === "ot" ? IDS.includes(r[0]) && !isNew(r[0]) : where === "nt" ? isNew(r[0]) : r[0] === where));
    head.textContent = t("results", part.length.toLocaleString(ui()));
    [...filters.children, ...bars.children].forEach(b => b.setAttribute("aria-pressed", String(b.dataset.w === where)));
    listEl.replaceChildren(); n = 0; add();
  };
  const filter = w => { where = where === w ? "" : w; draw(); };
  filters.append(...[["", "everywhere"], ["ot", "ot"], ["nt", "nt"]].map(([w, k]) => h("button", { type: "button", "data-w": w, onclick: () => filter(w) }, t(k))));
  bars.append(...[...count].sort((a, b) => order(a[0]) - order(b[0])).map(([b, c]) => {
    const fill = h("i"); fill.style.height = Math.max(6, Math.round(100 * c / top)) + "%";
    return h("button", { type: "button", "data-w": b, class: "g-" + groupOf(b), title: `${nameOf(b)}: ${c}`, "aria-label": `${nameOf(b)}: ${c}`, onclick: () => filter(b) }, h("span", {}, fill), h("small", {}, bookShort(b, ui())));
  }));
  out.replaceChildren(head, filters, bars, listEl, more);
  draw();
}

// ---- my notes -----------------------------------------------------------------------------------------------------------
let kind = "all";
function save(name, blob) {
  const a = h("a", { href: URL.createObjectURL(blob), download: name });
  document.body.append(a); a.click(); a.remove(); setTimeout(() => URL.revokeObjectURL(a.href), 60000);
}
const byPlace = (a, b) => IDS.indexOf(a.book) - IDS.indexOf(b.book) || a.chapter - b.chapter || a.verse - b.verse;
function showMine() {
  const my = ++run;
  shown = "";
  document.title = `${t("mineTitle")} · BibleStudy`;
  const everything = store.all().sort(byPlace), tr = at.tr;
  const day = () => new Date().toLocaleDateString("sv");
  const file = h("input", { type: "file", accept: ".json,application/json", hidden: true, onchange: async () => {
    const f = file.files[0]; if (!f) return;
    const n = store.restore(await f.text());
    showMine(); toast(n < 0 ? t("badFile") : t("restored", n));
  } });
  const test = { all: () => true, notes: e => e.note.trim(), highlights: e => e.color, bookmarks: e => e.mark }[kind];
  const items = everything.filter(test);
  const listEl = h("div", { class: "refs" });
  for (const e of items) {
    const text = h("span", { dir: "auto" });
    listEl.append(h("a", { href: readHash(tr, e.book, e.chapter, e.verse), "data-color": e.color || null }, h("b", {}, ref(e.book, e.chapter, e.verse), e.mark ? icon("mark") : null), text, e.note.trim() ? h("span", { class: "own", dir: "auto" }, e.note.trim()) : null));
    e.show = c => { text.textContent = c.blocks.find(b => b.type === "verse" && b.n === e.verse)?.text ?? ""; };
  }
  // the verses themselves, chapter after chapter (not hundreds of requests at once)
  (async () => {
    for (const e of items.slice(0, 200)) { if (my !== run) return; try { e.show(await chapterOf(tr, e.book, e.chapter)); } catch (x) { if (x instanceof api.Offline) return; } }
  })();
  const notes = everything.filter(e => e.note.trim());
  main.replaceChildren(h("section", { class: "results" }, h("button", { type: "button", class: "pill", onclick: () => open(at.book, at.chapter) }, icon("prev"), t("back")), h("h1", {}, t("mineTitle")),
    h("div", { class: "chips", role: "group" }, ["all", "notes", "highlights", "bookmarks"].map(k => h("button", { type: "button", "aria-pressed": String(k === kind), onclick: () => { kind = k; showMine(); } }, t(k)))),
    items.length ? listEl : h("p", { class: "message" }, t("mineEmpty")),
    h("div", { class: "box" }, h("p", {}, t("mineWhere")), h("div", { class: "btns" },
      h("button", { type: "button", class: "btn main", disabled: !everything.length, onclick: () => save(`BibleStudy-web-${day()}.json`, new Blob([store.backup()], { type: "application/json" })) }, t("save")),
      h("button", { type: "button", class: "btn", onclick: () => file.click() }, t("load")), file,
      h("button", { type: "button", class: "btn", disabled: !notes.length, onclick: () => save(`BibleStudy-notes-${day()}.zip`, zip(notes.map(e => noteFile({ ...e, text: e.note })))) }, t("toApp"))),
      h("p", { class: "muted" }, t("toAppHint")),
      everything.length ? h("button", { type: "button", class: "btn bad", onclick: () => { const d = dialog(t("forget"), h("div", { class: "dbody" }, h("p", {}, t("forgetAsk")), h("div", { class: "btns" }, h("button", { type: "button", class: "btn", onclick: () => d.close() }, t("cancel")), h("button", { type: "button", class: "btn bad", onclick: () => { store.forgetAll(); d.close(); showMine(); } }, t("forgetYes"))))); } }, t("forget")) : null)));
  scrollTo(0, 0);
}

// ---- settings -----------------------------------------------------------------------------------------------------------
function look() {
  const theme = store.get("theme"), size = Math.min(34, Math.max(14, Number(store.get("size")) || 20));
  if (theme) document.documentElement.dataset.theme = theme; else delete document.documentElement.dataset.theme;
  document.documentElement.style.setProperty("--size", size + "px");
  document.documentElement.lang = ui(); $("#skip").textContent = t("skip");
}
async function showSettings() {
  const pick = (k, options, now, then) => h("div", { class: "seg", role: "group", "aria-label": k }, options.map(([v, name]) => h("button", { type: "button", "aria-pressed": String(v === now), onclick: e => { e.currentTarget.parentElement.querySelectorAll("button").forEach(b => b.setAttribute("aria-pressed", String(b === e.currentTarget))); then(v); } }, name)));
  const check = (k, label, then) => h("label", { class: "check" }, h("input", { type: "checkbox", checked: store.get(k), onchange: e => { store.set(k, e.target.checked); then(); } }), h("span", {}, label));
  const kept = h("div", {}, h("p", { class: "muted" }, t("loading")));
  const drawKept = async () => {
    const ids = await store.texts.ids();
    kept.replaceChildren(...(ids.length ? ids.map(id => h("div", { class: "kept" }, h("span", { dir: "auto" }, info(id)?.name ?? id), h("button", { type: "button", class: "btn", onclick: async () => { await store.texts.drop(id); if (folded.id === id) folded.id = ""; drawKept(); } }, t("remove")))) : [h("p", { class: "muted" }, t("nothingStored"))]));
  };
  const d = dialog(t("settings"), h("div", { class: "dbody" },
    h("h3", {}, t("uiLang")), pick(t("uiLang"), Object.entries(languages), ui(), v => { store.set("ui", v); use(v); look(); d.close(); route(); }),
    h("h3", {}, t("theme")), pick(t("theme"), [["", t("auto")], ["light", t("light")], ["dark", t("dark")]], store.get("theme"), v => { store.set("theme", v); look(); }),
    h("h3", {}, t("size")), h("input", { type: "range", min: 14, max: 34, step: 1, value: store.get("size"), "aria-label": t("size"), oninput: e => { store.set("size", +e.target.value); look(); } }),
    check("jesus", t("jesus"), () => main.querySelector(".chapter")?.classList.toggle("jesus", store.get("jesus"))),
    check("words", t("wordStudy"), () => { if (at.view === "read") showChapter(); }),
    h("h3", {}, t("stored")), kept,
    h("h3", {}, t("limits")), h("p", {}, t("limitsText")), h("a", { class: "btn main", href: "https://github.com/Trofline/BibleStudy/releases/latest" }, t("getApp")),
    h("h3", {}, t("about")), h("p", { class: "muted" }, t("aboutText")),
    h("p", {}, h("a", { href: "../privacy.html#" + ui() }, t("privacy")), " · ", h("a", { href: "../" }, t("website")))), "tall");
  drawKept();
}

// ---- start --------------------------------------------------------------------------------------------------------------
addEventListener("hashchange", route);
addEventListener("keydown", e => {
  if (e.ctrlKey || e.metaKey || e.altKey || document.querySelector("dialog[open]") || e.target.closest("input, textarea, select, audio")) return;
  if (e.key === "/") { e.preventDefault(); $("#q").select(); }
  else if (e.key === "Escape" && !side.hidden) closeSide();
  else if (at.view === "read" && (e.key === "ArrowLeft" || e.key === "ArrowRight")) { const s = step(e.key === "ArrowLeft" ? -1 : 1); if (s) open(...s); }
});
side.addEventListener("keydown", e => { if (e.key === "Escape") { e.stopPropagation(); closeSide(); } });
store.onOtherTab(() => { if (at.view === "read") paint(); else if (at.view === "mine") showMine(); });

async function start() {
  use(store.get("ui") || (navigator.languages.find(l => /^(de|en)/i.test(l)) ?? "en").slice(0, 2).toLowerCase());
  look();
  // the list of translations gives names and licences; the chapter does not wait for it
  const names = api.translations().then(l => { list = l; }, () => {});
  if (!store.get("tr")) await Promise.race([names, new Promise(r => setTimeout(r, 2500))]);
  // the text font first (it comes from this site): when it arrived later the lines moved and a linked verse slid out of sight
  await Promise.race([document.fonts.load('20px "Crimson Text"').catch(() => {}), new Promise(r => setTimeout(r, 1500))]);
  await route();
  await names;
  if (!list.length) return;
  drawBar();
  if (shown) { shown = ""; await route(); }   // now with name, direction and licence of the translation
}
start();
if ("serviceWorker" in navigator) navigator.serviceWorker.register("sw.js").catch(() => {});
