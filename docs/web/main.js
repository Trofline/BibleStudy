// Starts the program (src/BibleStudy.Web): one page at a time may use the data, the kept data comes back first, then .NET runs.
import * as host from "./host.js";

const { useFiles, say, progress, fail } = host;
const german = (navigator.language || "").toLowerCase().startsWith("de");
const T = (en, de) => (german ? de : en);

/**
 * Where the built program lies. It is too big for the main branch: the workflow web.yml puts every build into the branch "web-build" of this
 * repository, current.json there names the commit, and jsDelivr serves the files of exactly that commit. On this computer (tests): beside the page.
 */
async function programAt() {
  if (location.hostname === "localhost") return new URL("_framework/dotnet.js", location.href).href;
  let commit = localStorage.getItem("bsfull:commit");
  try {
    const now = (await (await fetch("https://raw.githubusercontent.com/Trofline/BibleStudy/web-build/current.json", { cache: "no-cache", signal: AbortSignal.timeout(8000) })).json()).commit;
    if (/^[0-9a-f]{40}$/.test(now)) localStorage.setItem("bsfull:commit", commit = now);
  } catch { /* no connection: the build of the last time */ }
  if (!/^[0-9a-f]{40}$/.test(commit ?? "")) throw new Error(T("no internet connection", "keine Internetverbindung"));
  return `https://cdn.jsdelivr.net/gh/Trofline/BibleStudy@${commit}/_framework/dotnet.js`;
}

/**
 * One file of the program. jsDelivr may refuse a file of a new build for a minute (403) and keeps that answer for as long: asked again, and with
 * another address so the kept answer is not in the way. The browser compares every file with its checksum, whichever address it came from.
 */
async function load(url, integrity) {
  for (let i = 0; ; i++) {
    let why;
    try {
      const r = await fetch(i ? `${url}?again=${i}` : url, { integrity, credentials: "omit" });
      if (r.ok) return r;
      why = r.status;
    } catch (e) { why = e?.message ?? e; }
    if (i === 6) throw new Error(`${url.slice(url.lastIndexOf("/") + 1)}: ${why}`);
    await new Promise(ok => setTimeout(ok, 1000 * 2 ** i));   // about a minute in all
  }
}

if (german) {
  const put = (id, text) => { document.getElementById(id).textContent = text; };
  put("notehead", "Das Programm kann mehr als die Web-Version");
  put("notetext", "Im Browser läuft BibleStudy deutlich langsamer. Das installierte Programm ist schneller, sieht schöner aus und hat mehr Funktionen. Es ist kostenlos.");
  put("get", "Programm herunterladen");
}

let broken;
async function run() {
  if (!window.WebAssembly || !navigator.locks) return fail(T("This browser is too old for BibleStudy.", "Dieser Browser ist zu alt für BibleStudy."));
  // two open pages would overwrite each other's notes
  const mine = await new Promise(ok => navigator.locks.request("biblestudy-data", { ifAvailable: true }, lock => { ok(!!lock); return lock ? new Promise(() => {}) : undefined; }));
  if (!mine) return fail(T("BibleStudy is already open in another tab.", "BibleStudy ist schon in einem anderen Tab offen."), true);
  say(T("Loading the program …", "Das Programm wird geladen …"), T("The first time takes a while. After that it is kept in your browser.", "Beim ersten Mal dauert es etwas. Danach bleibt es in deinem Browser."));
  const { dotnet } = await import(await programAt());
  const lost = new Promise((_, no) => { broken = no; });   // .NET does not end its own start when a file is missing
  const own = (type, _, url, integrity) => type === "dotnetjs" ? null : load(url, integrity).catch(e => { broken(e); throw e; });
  const { getConfig, runMain, Module, setModuleImports } = await Promise.race([lost, dotnet.withModuleConfig({ onDownloadResourceProgress: progress }).withResourceLoader(own).create()]);
  setModuleImports("bsweb", host);
  await useFiles(Module.FS);
  say(T("Starting …", "Wird gestartet …"));
  await runMain(getConfig().mainAssemblyName, []);
}
if ("serviceWorker" in navigator) navigator.serviceWorker.register("sw.js").catch(() => {});
run().catch(e => { console.error(e); fail(T("BibleStudy could not start: ", "BibleStudy konnte nicht starten: ") + (e?.message ?? e), true); });
