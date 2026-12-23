// The books of the Bible and how people write a passage ("John 3:16", "1. Kor 13,4-7", "Ps 23").
// Names and short forms are the ones of the program (BookData.cs, DocumentLinks.cs).

export const IDS = "GEN EXO LEV NUM DEU JOS JDG RUT 1SA 2SA 1KI 2KI 1CH 2CH EZR NEH EST JOB PSA PRO ECC SNG ISA JER LAM EZK DAN HOS JOL AMO OBA JON MIC NAM HAB ZEP HAG ZEC MAL MAT MRK LUK JHN ACT ROM 1CO 2CO GAL EPH PHP COL 1TH 2TH 1TI 2TI TIT PHM HEB JAS 1PE 2PE 1JN 2JN 3JN JUD REV".split(" ");
const CHAPTERS = "50 40 27 36 34 24 21 4 31 24 22 25 29 36 10 13 10 42 150 31 12 8 66 52 5 48 12 14 3 9 1 4 7 3 3 3 2 14 4 28 16 24 21 28 16 16 13 6 6 4 4 5 3 6 4 3 1 13 5 5 3 5 1 1 1 22".split(" ").map(Number);
const NAMES = {
  en: "Genesis|Exodus|Leviticus|Numbers|Deuteronomy|Joshua|Judges|Ruth|1 Samuel|2 Samuel|1 Kings|2 Kings|1 Chronicles|2 Chronicles|Ezra|Nehemiah|Esther|Job|Psalms|Proverbs|Ecclesiastes|Song of Solomon|Isaiah|Jeremiah|Lamentations|Ezekiel|Daniel|Hosea|Joel|Amos|Obadiah|Jonah|Micah|Nahum|Habakkuk|Zephaniah|Haggai|Zechariah|Malachi|Matthew|Mark|Luke|John|Acts|Romans|1 Corinthians|2 Corinthians|Galatians|Ephesians|Philippians|Colossians|1 Thessalonians|2 Thessalonians|1 Timothy|2 Timothy|Titus|Philemon|Hebrews|James|1 Peter|2 Peter|1 John|2 John|3 John|Jude|Revelation".split("|"),
  de: "1. Mose|2. Mose|3. Mose|4. Mose|5. Mose|Josua|Richter|Rut|1. Samuel|2. Samuel|1. Könige|2. Könige|1. Chronika|2. Chronika|Esra|Nehemia|Esther|Hiob|Psalm|Sprüche|Prediger|Hoheslied|Jesaja|Jeremia|Klagelieder|Hesekiel|Daniel|Hosea|Joel|Amos|Obadja|Jona|Micha|Nahum|Habakuk|Zephanja|Haggai|Sacharja|Maleachi|Matthäus|Markus|Lukas|Johannes|Apostelgeschichte|Römer|1. Korinther|2. Korinther|Galater|Epheser|Philipper|Kolosser|1. Thessalonicher|2. Thessalonicher|1. Timotheus|2. Timotheus|Titus|Philemon|Hebräer|Jakobus|1. Petrus|2. Petrus|1. Johannes|2. Johannes|3. Johannes|Judas|Offenbarung".split("|"),
};
const SHORT = {
  en: "Gen|Exod|Lev|Num|Deut|Josh|Judg|Ruth|1 Sam|2 Sam|1 Kgs|2 Kgs|1 Chr|2 Chr|Ezra|Neh|Esth|Job|Ps|Prov|Eccl|Song|Isa|Jer|Lam|Ezek|Dan|Hos|Joel|Amos|Obad|Jonah|Mic|Nah|Hab|Zeph|Hag|Zech|Mal|Matt|Mark|Luke|John|Acts|Rom|1 Cor|2 Cor|Gal|Eph|Phil|Col|1 Thess|2 Thess|1 Tim|2 Tim|Titus|Phlm|Heb|Jas|1 Pet|2 Pet|1 John|2 John|3 John|Jude|Rev".split("|"),
  de: "1. Mo|2. Mo|3. Mo|4. Mo|5. Mo|Jos|Ri|Rt|1. Sam|2. Sam|1. Kön|2. Kön|1. Chr|2. Chr|Esra|Neh|Est|Hiob|Ps|Spr|Pred|Hld|Jes|Jer|Klgl|Hes|Dan|Hos|Joel|Amos|Obad|Jona|Mich|Nah|Hab|Zeph|Hag|Sach|Mal|Mt|Mk|Lk|Joh|Apg|Röm|1. Kor|2. Kor|Gal|Eph|Phil|Kol|1. Thes|2. Thes|1. Tim|2. Tim|Tit|Phlm|Heb|Jak|1. Pet|2. Pet|1. Joh|2. Joh|3. Joh|Jud|Off".split("|"),
};
// other ways to write a book: "name:ID"
const ALIASES = "Gen:GEN Ex:EXO Lev:LEV Num:NUM Dtn:DEU Deut:DEU Jos:JOS Ri:JDG Rut:RUT 1Sam:1SA 2Sam:2SA 1Kön:1KI 2Kön:2KI 1Chr:1CH 2Chr:2CH Ps:PSA Spr:PRO Pred:ECC Hld:SNG Jes:ISA Jer:JER Hes:EZK Mt:MAT Matt:MAT Mk:MRK Mar:MRK Lk:LUK Joh:JHN Jn:JHN Apg:ACT Röm:ROM Rom:ROM 1Kor:1CO 2Kor:2CO Gal:GAL Eph:EPH Phil:PHP Kol:COL 1Thess:1TH 2Thess:2TH 1Tim:1TI 2Tim:2TI Tit:TIT Heb:HEB Jak:JAS 1Petr:1PE 2Petr:2PE 1Joh:1JN 2Joh:2JN 3Joh:3JN Offb:REV Apk:REV Rev:REV Hebr:HEB Koh:ECC Hi:JOB Esr:EZR Obd:OBA Zef:ZEP Am:AMO Mi:MIC 1Kö:1KI 2Kö:2KI 1Kg:1KI 2Kg:2KI 1Kgs:1KI 2Kgs:2KI 1Ki:1KI 2Ki:2KI 1Kon:1KI 2Kon:2KI 1Mo:GEN 2Mo:EXO 3Mo:LEV 4Mo:NUM 5Mo:DEU 1Mos:GEN 2Mos:EXO 3Mos:LEV 4Mos:NUM 5Mos:DEU 1Sa:1SA 2Sa:2SA 1Ch:1CH 2Ch:2CH 1Chron:1CH 2Chron:2CH Esth:EST Ijob:JOB Psa:PSA Psalmen:PSA Prov:PRO Ecc:ECC Eccl:ECC Song:SNG Isa:ISA Lam:LAM Ez:EZK Ezek:EZK Jon:JON Mich:MIC Zeph:ZEP Sach:ZEC Zech:ZEC Mat:MAT Mrk:MRK Luk:LUK Act:ACT Rö:ROM 1Ko:1CO 2Ko:2CO 1Cor:1CO 2Cor:2CO Phl:PHP Php:PHP Col:COL 1Th:1TH 2Th:2TH 1Thes:1TH 2Thes:2TH 1Ti:1TI 2Ti:2TI Phm:PHM Philem:PHM Jas:JAS 1Pe:1PE 2Pe:2PE 1Pet:1PE 2Pet:2PE 1Jo:1JN 2Jo:2JN 3Jo:3JN 1Jn:1JN 2Jn:2JN 3Jn:3JN Jude:JUD Offbg:REV Offenb:REV";

/** Lower case, without accents, dots and spaces: "1. Könige" and "1 konige" are the same. */
export const fold = s => s.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase().replace(/ß/g, "ss");
const key = s => fold(s).replace(/[^\p{L}\p{N}]/gu, "");

const TABLE = new Map();
const put = (name, id) => { const k = key(name); if (k && !TABLE.has(k)) TABLE.set(k, id); };
IDS.forEach((id, i) => [id, NAMES.de[i], NAMES.en[i], SHORT.de[i], SHORT.en[i]].forEach(n => put(n, id)));
for (const a of ALIASES.split(" ")) { const [n, id] = a.split(":"); put(n, id); }

const lang = l => (l === "de" ? "de" : "en");
export const bookName = (id, l) => NAMES[lang(l)][IDS.indexOf(id)] ?? id;
export const bookShort = (id, l) => SHORT[lang(l)][IDS.indexOf(id)] ?? id;
export const chapterCount = id => CHAPTERS[IDS.indexOf(id)] ?? 1;
export const isNew = id => IDS.indexOf(id) >= 39;

/** The program's groups of books, for the headings of the book list. */
export const GROUPS = [
  ["law", 0, 5], ["history", 5, 17], ["poetry", 17, 22], ["major", 22, 27], ["minor", 27, 39],
  ["gospels", 39, 43], ["acts", 43, 44], ["paul", 44, 57], ["general", 57, 65], ["revelation", 65, 66],
];
export const groupOf = id => { const i = IDS.indexOf(id); return GROUPS.find(g => i >= g[1] && i < g[2])?.[0] ?? "other"; };

/**
 * The id of a book by its name. `extra` are the names in the open translation (for languages this page has no names for).
 * The beginning of a name is enough when it is at least two letters ("Philipp" finds Philippians).
 */
export function findBook(name, extra = []) {
  const k = key(name);
  if (!k) return null;
  const own = extra.find(b => key(b.name) === k);
  if (own) return own.id;
  if (TABLE.has(k)) return TABLE.get(k);
  if (k.replace(/\d/g, "").length < 2) return null;
  for (const b of extra) if (key(b.name).startsWith(k)) return b.id;
  for (const [n, id] of TABLE) if (n.startsWith(k)) return id;
  return null;
}

/** "John 3:16-18" → { book, chapter, verse, end }; null when the text is not a passage. A book alone is one only with its exact name. */
export function parseRef(text, extra = []) {
  const m = /^\s*((?:[1-5]\s?\.?\s*)?\p{L}[\p{L}\p{M}\s.'’-]*?)\.?\s*(?:(\d{1,3})(?:\s*[:,.]\s*(\d{1,3})(?:\s*[-–—]\s*(\d{1,3}))?)?)?\s*$/u.exec(text);
  if (!m) return null;
  const known = TABLE.has(key(m[1])) || extra.some(b => key(b.name) === key(m[1]));
  if (!m[2] && !known) return null;
  const book = findBook(m[1], extra);
  if (!book) return null;
  let chapter = Number(m[2] ?? 1), verse = m[3] ? Number(m[3]) : 0;
  // "Jude 5" is a verse: the book has one chapter only
  if (!m[3] && IDS.includes(book) && chapterCount(book) === 1 && chapter > 1) { verse = chapter; chapter = 1; }
  if (chapter < 1 || (IDS.includes(book) && chapter > chapterCount(book) + 1)) return null;
  const end = m[4] ? Number(m[4]) : verse;
  return { book, chapter, verse, end: Math.max(end, verse) };
}

/** "Joh 3,16" in German, "John 3:16" otherwise. */
export function refText(book, chapter, verse, end, l, short = false, name) {
  const b = short ? bookShort(book, l) : (name ?? bookName(book, l));
  if (!verse) return `${b} ${chapter}`;
  return `${b} ${chapter}${l === "de" ? "," : ":"}${verse}${end > verse ? "–" + end : ""}`;
}
