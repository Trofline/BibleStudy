// Draws the pictures of README.md and README.de.md into docs/img/readme/:
// the banner, the row of phones (from the screenshots in docs/img) and the buttons (SVG, lettering as outlines).
// Each comes in a wide and a phone version; the README picks one by the width of the screen.
//
//   cd tools/ReadmeImages && npm install && npm install --no-save playwright && npx playwright install chromium && node build.mjs
//
// Run it again after new screenshots or when the wording below changes.
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";
import { fileURLToPath, pathToFileURL } from "node:url";
import opentype from "opentype.js";
import { siAndroid, siApple, siLinux } from "simple-icons";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright");
const here = path.dirname(fileURLToPath(import.meta.url));
const docs = path.resolve(here, "../../docs");
const inter = path.join(here, "node_modules/@fontsource/inter/files/inter-latin-500-normal.woff");
const out = path.join(docs, "img/readme");
fs.mkdirSync(out, { recursive: true });

const words = {
  en: {
    lines: ["Scripture alone.", "Studied deeply."],
    lead: "Free Bible study for PC and phone",
    buttons: {
      download: ["Download", "The full program, free", "PC, Mac, Linux and phone"],
      browser: ["Open in browser", "Nothing to install", "Slower, with fewer features"],
      website: ["Visit the website", "Pictures, video, downloads", "Everything at a glance"],
    },
    devices: { windows: ["Windows", "1 minute"], macos: ["macOS", "2 minutes"], linux: ["Linux", "2 minutes"], android: ["Android", "1 minute · beta"], iphone: ["iPhone", "15 minutes · beta"] },
  },
  de: {
    lines: ["Allein die Schrift.", "Tief studiert."],
    lead: "Kostenloses Bibelstudium für PC und Handy",
    buttons: {
      download: ["Herunterladen", "Volles Programm, kostenlos", "PC, Mac, Linux und Handy"],
      browser: ["Im Browser testen", "Ohne Installation", "Langsamer, kann weniger"],
      website: ["Zur Webseite", "Bilder, Video, Downloads", "Alles auf einen Blick"],
    },
    devices: { windows: ["Windows", "1 Minute"], macos: ["macOS", "2 Minuten"], linux: ["Linux", "2 Minuten"], android: ["Android", "1 Minute · Beta"], iphone: ["iPhone", "15 Minuten · Beta"] },
  },
};

// ---- buttons ----

const load = file => { const b = fs.readFileSync(file); return opentype.parse(b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength)); };
const serif = load(path.join(docs, "fonts/CrimsonText-SemiBold.ttf"));
const sans = load(inter);

function text(font, value, x, y, size, fill, room) {
  const width = font.getAdvanceWidth(value, size);
  if (width > room) throw new Error(`"${value}" is ${Math.round(width - room)} px too wide`);
  return `<path fill="${fill}" d="${font.getPath(value, x, y, size).toPathData(1)}"/>`;
}

// drawn on a 24 x 24 grid
const line = d => c => `<path d="${d}" fill="none" stroke="${c}" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/>`;
const solid = d => c => `<path d="${d}" fill="${c}"/>`;
const icons = {
  download: line("M12 3v12M7 10.500l5 5 5-5M4 20.500h16"),
  browser: line("M4.500 4h15A1.500 1.500 0 0 1 21 5.500v13a1.500 1.500 0 0 1-1.500 1.500h-15A1.500 1.500 0 0 1 3 18.500v-13A1.500 1.500 0 0 1 4.500 4zM3 8.500h18M10 11.500l5 2.800-5 2.800z"),
  website: line("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM3 12h18M12 3c5 5 5 13 0 18M12 3c-5 5-5 13 0 18"),
  windows: solid("M3 3h8.500v8.500H3zM12.500 3H21v8.500h-8.500zM3 12.500h8.500V21H3zM12.500 12.500H21V21h-8.500z"),
  macos: solid(siApple.path),
  linux: solid(siLinux.path),
  android: solid(siAndroid.path),
  iphone: line("M8.500 2.500h7a2 2 0 0 1 2 2v15a2 2 0 0 1-2 2h-7a2 2 0 0 1-2-2v-15a2 2 0 0 1 2-2zM10.500 5.200h3"),
};
const looks = {
  download: { from: "#F0C873", to: "#D9A441", ink: "#23190A", soft: "#4A3510", disc: "#23190A", mark: "#F0C873" },
  browser: { from: "#2F5688", to: "#213F69", ink: "#FFFFFF", soft: "#D3E0F1", disc: "#FFFFFF", mark: "#213F69" },
  website: { from: "#8A5526", to: "#6A3E17", ink: "#FFFFFF", soft: "#F2DFC9", disc: "#FFFFFF", mark: "#6A3E17" },
};
const svg = (w, h, body) => `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">${body}</svg>\n`;

function button(kind, [title, first, second], w) {
  const c = looks[kind], h = 100, x = 76, room = w - x - 10, big = w > 300, sub = big ? 14.5 : 12.5;
  return svg(w, h,
    `<defs><linearGradient id="g" x2="0" y2="1"><stop stop-color="${c.from}"/><stop offset="1" stop-color="${c.to}"/></linearGradient></defs>` +
    `<rect x=".5" y=".5" width="${w - 1}" height="${h - 1}" rx="16" fill="url(#g)" stroke="#fff" stroke-opacity=".22"/>` +
    `<circle cx="40" cy="50" r="23" fill="${c.disc}"/><g transform="translate(27 37) scale(1.083)">${icons[kind](c.mark)}</g>` +
    text(serif, title, x, 38, big ? 28 : 24, c.ink, room) + text(sans, first, x, 60, sub, c.soft, room) + text(sans, second, x, 80, sub, c.soft, room));
}

function device(kind, [title, time]) {
  const w = 158, h = 58, x = 48;
  return svg(w, h,
    `<rect x=".5" y=".5" width="${w - 1}" height="${h - 1}" rx="13" fill="#26303D" stroke="#8B97A8" stroke-opacity=".55"/>` +
    `<g transform="translate(14 17)">${icons[kind]("#F0C873")}</g>` +
    text(sans, title, x, 26, 15, "#FFFFFF", w - x - 6) + text(sans, time, x, 44, 11, "#C3CCD8", w - x - 6));
}

for (const [lang, t] of Object.entries(words)) {
  for (const [kind, label] of Object.entries(t.buttons)) {
    fs.writeFileSync(path.join(out, `${kind}-${lang}.svg`), button(kind, label, 270));
    fs.writeFileSync(path.join(out, `${kind}-${lang}-phone.svg`), button(kind, label, 358));
  }
  for (const [kind, label] of Object.entries(t.devices)) fs.writeFileSync(path.join(out, `${kind}-${lang}.svg`), device(kind, label));
}

// ---- banner and phones ----

const url = f => pathToFileURL(path.join(docs, f)).href;
const css = `
@font-face{font-family:C;src:url(${url("fonts/CrimsonText-SemiBold.ttf")});font-weight:600}
@font-face{font-family:C;src:url(${url("fonts/CrimsonText-Italic.ttf")});font-style:italic;font-weight:400}
@font-face{font-family:I;src:url(${pathToFileURL(inter).href})}
*{box-sizing:border-box;margin:0}body{background:transparent}
#p{position:relative;overflow:hidden;border-radius:22px;color:#F4EEDF;text-align:center;font-family:I;
 background:radial-gradient(60% 55% at 50% 62%,#5A4A63 0,transparent 72%),radial-gradient(90% 40% at 50% 78%,#8F6A55aa 0,transparent 75%),linear-gradient(#0B1220,#1B2740 55%,#2B2B3C)}
#p:after{content:"";position:absolute;inset:0;border-radius:22px;border:1px solid #ffffff24}
.s{position:absolute;border-radius:50%;background:#fff}
.brand{display:flex;align-items:center;justify-content:center;gap:10px;font:600 25px C}.brand img{width:38px;border-radius:10px}
h1{font:600 60px/1.02 C;letter-spacing:-.01em}h1 em{font-weight:400;color:#F0C873}
.lead{color:#D5DAE4;font-size:17px}
.pc{position:absolute;border:1px solid #ffffff33;border-radius:12px;box-shadow:0 24px 70px #000b}
.ph{border:5px solid #05070B;outline:1px solid #ffffff40;border-radius:30px;box-shadow:0 20px 50px #000a;display:block}`;

// a fixed little random row, so that a new run gives the same sky
let seed = 7;
const next = () => (seed = seed * 16807 % 2147483647) / 2147483647;
// no star behind the lettering (the first 200 px, except at the edges)
const stars = (n, w, h, edge) => { seed = 7; return Array.from({ length: n }, () => { const r = 1 + next() * 1.4, x = next() * w, y = next() * h; return y > 20 && y < 205 && x > edge && x < w - edge ? "" : `<i class="s" style="left:${x.toFixed(1)}px;top:${y.toFixed(1)}px;width:${r.toFixed(1)}px;height:${r.toFixed(1)}px;opacity:${(.2 + next() * .6).toFixed(2)}"></i>`; }).join(""); };
const brand = `<div class="brand"><img src="${url("img/icon-128.png")}">BibleStudy</div>`;

const banner = t => `<div id="p" style="width:840px;height:460px;padding-top:30px">${stars(110, 840, 300, 66)}${brand}
<h1 style="margin:14px 0 12px">${t.lines[0]} <em>${t.lines[1]}</em></h1><p class="lead">${t.lead}</p>
<img class="pc" src="${url("img/pc-psalm-dark.webp")}" style="left:60px;top:222px;width:660px">
<img class="ph" src="${url("img/phone-john-light.webp")}" style="position:absolute;right:48px;top:252px;width:172px"></div>`;
const bannerPhone = t => `<div id="p" style="width:358px;height:400px;padding-top:26px">${stars(80, 358, 260, 24)}${brand}
<h1 style="font-size:43px;margin:14px 0 12px">${t.lines[0]}<br><em>${t.lines[1]}</em></h1><p class="lead" style="font-size:15px">${t.lead}</p>
<img class="pc" src="${url("img/pc-psalm-dark.webp")}" style="left:22px;top:236px;width:480px">
<img class="ph" src="${url("img/phone-john-light.webp")}" style="position:absolute;right:20px;top:258px;width:138px;border-radius:25px"></div>`;
const shots = [["john", "light"], ["highlights", "dark"], ["globe", "light"], ["tabernacle", "dark"]];
const phone = ([n, look], w) => `<img class="ph" src="${url(`img/phone-${n}-${look}.webp`)}" style="width:${w}px">`;
const phones = `<div id="p" style="width:840px;padding:34px 0 38px;display:flex;justify-content:center;gap:22px">${shots.map(s => phone(s, 176)).join("")}</div>`;
const phonesPhone = `<div id="p" style="width:358px;padding:20px 0 24px;display:grid;grid-template-columns:auto auto;justify-content:center;gap:16px">${shots.map(s => phone(s, 152)).join("")}</div>`;

const pictures = { "phones": phones, "phones-phone": phonesPhone };
for (const [lang, t] of Object.entries(words)) { pictures[`banner-${lang}`] = banner(t); pictures[`banner-${lang}-phone`] = bannerPhone(t); }

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 900, height: 900 }, deviceScaleFactor: 2 });
const work = path.join(here, ".page.html");
for (const [name, html] of Object.entries(pictures)) {
  await page.setViewportSize(name.endsWith("-phone") ? { width: 358, height: 900 } : { width: 840, height: 900 });
  fs.writeFileSync(work, `<!doctype html><meta charset="utf-8"><style>${css}</style>${html}`);
  await page.goto(pathToFileURL(work).href);
  await page.evaluate(() => document.fonts.ready);
  const png = await page.locator("#p").screenshot({ omitBackground: true });
  const data = await page.evaluate(async b64 => {
    const i = new Image(); i.src = "data:image/png;base64," + b64; await i.decode();
    const c = document.createElement("canvas"); c.width = i.width; c.height = i.height; c.getContext("2d").drawImage(i, 0, 0);
    return c.toDataURL("image/webp", .86).split(",")[1];
  }, png.toString("base64"));
  fs.writeFileSync(path.join(out, name + ".webp"), Buffer.from(data, "base64"));
}
fs.unlinkSync(work);
await browser.close();
