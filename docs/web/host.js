// What the page does for the program (see BrowserHost.cs): keep its files, open addresses, play sound, speak.

// ---- the start picture -------------------------------------------------------------------------------------------------
const $ = id => document.getElementById(id);
export const say = (text, hint = "") => { $("say").textContent = text; $("hint").textContent = hint; };
export const progress = (done, all) => { $("bar").value = all ? done / all : 0; };
export function fail(text, again) {
  say(text); $("bar").hidden = true;
  if (again) { const b = document.createElement("button"); b.textContent = "↻"; b.setAttribute("aria-label", "Reload"); b.onclick = () => location.reload(); $("start").append(b); }
}
export const started = () => { $("start").classList.add("gone"); setTimeout(() => $("start").remove(), 400); };

// ---- the files: in memory while the program runs, kept in the browser's database (IndexedDB) ---------------------------------
let fs = null, busy = null, again = false;
const sync = back => new Promise((ok, no) => fs.syncfs(back, e => (e ? no(e) : ok())));
export async function useFiles(FS) {
  fs = FS;
  fs.mkdir("/data"); fs.mount(fs.filesystems.IDBFS, {}, "/data");
  await sync(true);
  navigator.storage?.persist?.().catch(() => {});   // else the browser may tidy the notes away
  setInterval(save, 5000);
  addEventListener("visibilitychange", () => { if (document.visibilityState === "hidden") { hide?.(); save(); } });
  addEventListener("pagehide", () => { hide?.(); save(); });
}
/** Writes what has changed since the last time. One run after the other; a wish during a run is followed by another run. */
export function save() {
  if (busy) { again = true; return busy; }
  return busy = (async () => {
    do { again = false; try { await sync(false); } catch (e) { console.error("[keep]", e); } } while (again);
    busy = null;
  })();
}
let hide = null;
export const onHide = f => { hide = f; };

// ---- the page -----------------------------------------------------------------------------------------------------------
export const isPhone = () => Math.min(innerWidth, innerHeight) < 600 || innerWidth < 850;
export const open = url => { const a = document.createElement("a"); a.href = url; a.target = "_blank"; a.rel = "noopener noreferrer"; a.click(); return true; };
export function download(name, data) {
  const a = document.createElement("a"), url = URL.createObjectURL(new Blob([data]));
  a.href = url; a.download = name; a.click(); setTimeout(() => URL.revokeObjectURL(url), 60000);
}
export const reload = async () => { await save(); location.reload(); };
export const leave = () => { location.href = new URL("../", location.href).href; };
let awake = null;
export async function keepAwake(on) {
  try { if (on) awake ??= await navigator.wakeLock?.request("screen"); else { await awake?.release(); awake = null; } } catch { awake = null; }
}

// ---- recordings (audio Bible) -----------------------------------------------------------------------------------------------
const players = new Map();
let lastPlayer = 0;
export function audioPlay(data, speed) {
  const url = URL.createObjectURL(new Blob([data], { type: "audio/mpeg" })), a = new Audio(url), id = ++lastPlayer, p = { a, url, bad: false };
  a.preservesPitch = true; a.defaultPlaybackRate = a.playbackRate = speed;
  a.addEventListener("error", () => { p.bad = true; });
  a.play().catch(e => { if (e.name !== "AbortError") p.bad = true; });
  players.set(id, p);
  return id;
}
export const audioPause = (id, pause) => { const a = players.get(id)?.a; if (a) pause ? a.pause() : a.play().catch(() => {}); };
export const audioSpeed = (id, speed) => { const a = players.get(id)?.a; if (a) a.playbackRate = speed; };
export const audioSeek = (id, s) => { const a = players.get(id)?.a; if (a) a.currentTime = s; };
export const audioTime = id => players.get(id)?.a.currentTime ?? 0;
export const audioLength = id => { const d = players.get(id)?.a.duration; return Number.isFinite(d) ? d : 0; };
export const audioState = id => { const p = players.get(id); return !p || p.bad ? 2 : p.a.ended ? 1 : 0; };
export function audioStop(id) { const p = players.get(id); if (!p) return; p.a.pause(); p.a.removeAttribute("src"); URL.revokeObjectURL(p.url); players.delete(id); }

// ---- reading aloud ---------------------------------------------------------------------------------------------------------
// Chrome stops a long utterance after about 15 seconds: the text is spoken in sentences.
let reading = 0;
export function speak(text, language, rate, word, done) {
  const my = ++reading, synth = window.speechSynthesis;
  if (!synth) { setTimeout(done, 0); return; }
  synth.cancel();
  const parts = [...text.matchAll(/[^.!?;:\n]+[.!?;:\n]*\s*|[.!?;:\n]+\s*/g)];
  const voices = synth.getVoices(), base = language.slice(0, 2).toLowerCase();
  const voice = voices.find(v => v.lang.replace("_", "-") === language) ?? voices.find(v => v.lang.toLowerCase().startsWith(base));
  const next = i => {
    if (my !== reading) return;
    if (i >= parts.length) { done(); return; }
    const u = new SpeechSynthesisUtterance(parts[i][0]);
    if (language) u.lang = language;
    if (voice) u.voice = voice;
    u.rate = rate;
    word(parts[i].index);
    u.onboundary = e => { if (my === reading) word(parts[i].index + e.charIndex); };
    u.onend = () => next(i + 1);
    u.onerror = () => { if (my === reading) done(); };
    synth.speak(u);
  };
  next(0);
}
export const speakStop = () => { reading++; window.speechSynthesis?.cancel(); };
export const speaking = () => !!window.speechSynthesis?.speaking;

// ---- the program's own sounds -------------------------------------------------------------------------------------------------
let ctx = null, rate = 0, until = 0;
export const soundOpen = r => { rate = r; ctx ??= new AudioContext(); ctx.resume().catch(() => {}); until = 0; };
export const soundAhead = () => (ctx?.state === "running" ? Math.max(0, until - ctx.currentTime) * 1000 : -1);
export function soundPush(bytes) {
  const pcm = new Int16Array(bytes.buffer, bytes.byteOffset, bytes.byteLength >> 1), b = ctx.createBuffer(1, pcm.length, rate), to = b.getChannelData(0);
  for (let i = 0; i < pcm.length; i++) to[i] = pcm[i] / 32768;
  const s = ctx.createBufferSource(); s.buffer = b; s.connect(ctx.destination);
  until = Math.max(until, ctx.currentTime + 0.03); s.start(until); until += b.duration;
}
export const soundClose = () => { ctx?.suspend().catch(() => {}); };
