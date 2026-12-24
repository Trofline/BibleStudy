"""Builds src/BibleStudy.Core/Data/person_names.txt: the names of the persons of the family tree in German, Spanish, French and Russian.

    python tools/PersonNames/build_person_names.py [folder for the downloads]

The data of the family tree (Theographic Bible Metadata, CC BY-SA 4.0) has English names only, but it says in which verses each person is named.
So the name is looked for in the same verses of an old Bible of each language: the capitalised word that sounds most like the English name and
stands in most of these verses. Case endings are taken off (Obeds -> Obed, Давида -> Давид). What goes wrong is set right in corrections.txt.
Only the standard library is needed; it downloads about 60 MB and runs for a minute or two.
"""
import collections, json, multiprocessing, os, re, sys, unicodedata, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "src", "BibleStudy.Core", "Data", "person_names.txt")
API = "https://bible.helloao.org/api/"
THEOGRAPHIC = "https://raw.githubusercontent.com/robertrouse/theographic-bible-metadata/master/json/"
BIBLES = {"de": ["deu_sch", "deu_l12", "deu_elbbk"], "es": ["spa_r09", "spa_rvg"], "fr": ["fra_lsg"], "ru": ["rus_syn"]}
BOOKS = ("GEN EXO LEV NUM DEU JOS JDG RUT 1SA 2SA 1KI 2KI 1CH 2CH EZR NEH EST JOB PSA PRO ECC SNG ISA JER LAM EZK DAN HOS JOL AMO OBA JON MIC NAM HAB "
         "ZEP HAG ZEC MAL MAT MRK LUK JHN ACT ROM 1CO 2CO GAL EPH PHP COL 1TH 2TH 1TI 2TI TIT PHM HEB JAS 1PE 2PE 1JN 2JN 3JN JUD REV").split()
WORD = re.compile(r"[^\W\d_]+(?:[-’'][^\W\d_]+)*")
VOWELS = "aeiou"
# words with a capital that are no names
NO_NAMES = {
    "de": set("Sohn Söhne Mann Vater Mutter Bruder Bund Männer Manne Tochter Haus Aber Und Der Die Das König Herr HERR Gott Frau Weib Er Sie Es Kinder Land Name Stadt Jude Juden Herrn".split()),
    "es": set("Hijo Y El La Los En De Rey Si Mujer Señor Dios".split()),
    "fr": set("La Le Les Et Fils En Il Elle De Roi Dieu Si".split()),
    "ru": set("И Сын От Сыновья В На Он Она Господь Бог Матери".split()),
}
CYRILLIC = dict(zip("абвгдеёжзийклмнопрстуфхцчшщъыьэюя",
                    "a b b g d e e s s i i k l m n o p r s t u f k s s s s  i  e iu ia".split(" ")))


def fetch(folder, name, url):
    path = os.path.join(folder, name)
    if not os.path.exists(path):
        urllib.request.urlretrieve(url, path + ".part")
        os.replace(path + ".part", path)
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def plain(content):
    if isinstance(content, str):
        return content
    if isinstance(content, list):
        return " ".join(map(plain, content))
    return "" if "noteId" in content else content.get("text", "")


def verses_of(bible):
    return {(BOOKS.index(b["id"]) + 1, c["chapter"]["number"], v["number"]): plain(v["content"])
            for b in bible["books"] if b["id"] in BOOKS for c in b["chapters"] for v in c["chapter"]["content"] if v.get("type") == "verse"}


# ---- how alike two names sound ------------------------------------------------------------------------------------------

SOUNDS = [("ß", "s"), ("tsch", "s"), ("sch", "s"), ("ph", "f"), ("th", "t"), ("sh", "s"), ("ch", "k"), ("ck", "k"), ("tz", "s"), ("ts", "s"), ("ce", "se"), ("ci", "si"),
          ("c", "k"), ("q", "k"), ("x", "ks"), ("z", "s"), ("j", "i"), ("y", "i"), ("w", "b"), ("v", "b"), ("h", "")]
NEAR = {"bf", "fb", "td", "dt", "gk", "kg", "sk", "ks", "bu", "ub", "ts", "st", "fp", "pf", "gi", "ig"}
_sounds = {}


def sound(word):
    """The word written as it roughly sounds, the same for all languages: Schemaja, Shemaiah, Шемаия -> semaia."""
    if word in _sounds:
        return _sounds[word]
    w = "".join(CYRILLIC.get(c, c) for c in word.lower())
    w = "".join(c for c in unicodedata.normalize("NFD", w) if not unicodedata.combining(c))
    for a, b in SOUNDS:
        w = w.replace(a, b)
    _sounds[word] = w = re.sub(r"(.)\1+", r"\1", re.sub("[^a-z]", "", w))
    return w


def weight(c):
    return 0.4 if c in VOWELS else 1


def alike(one, two):
    """1 = the same sounds, 0 = nothing in common; vowels count less than consonants."""
    a, b = sound(one), sound(two)
    if not a or not b:
        return 0
    row = [0]
    for c in b:
        row.append(row[-1] + weight(c))
    for c in a:
        new = [row[0] + weight(c)]
        for j, d in enumerate(b):
            change = 0 if c == d else 0.35 if c in VOWELS and d in VOWELS else 0.5 if c + d in NEAR else 1.1
            new.append(min(row[j] + change, new[j] + weight(d), row[j + 1] + weight(c)))
        row = new
    return 1 - row[-1] / max(sum(map(weight, a)), sum(map(weight, b)))


# ---- the word as it stands in a dictionary --------------------------------------------------------------------------------

def nominative(word, lang, name, female, count):
    ends = sound(name)[-1:]
    if lang == "de":
        if word.endswith("s") and not word.endswith(("ss", "us")) and not name.lower().endswith(("s", "sh", "z", "x")):
            if word[-2] not in VOWELS or count[word[:-1]] or (ends and ends in VOWELS):
                return word[:-1]
        if word.endswith("us") and word[:-1] in count and ends and ends in VOWELS:
            return word[:-1]
        return word
    if lang != "ru":
        return word
    found = [(alike(word, name) + (0.06 if count[word] else 0), word)]

    def add(form, more=0.0):
        if len(form) > 1:
            found.append((alike(form, name) + more + (0.06 if count[form] else 0), form))

    for e in ("овых", "ова", "ову", "ов", "ева", "ев"):
        if word.endswith(e):
            add(word[:-len(e)])
    if re.search("(ии|ию|ией)$", word):
        add(re.sub("(ии|ию|ией)$", "ия", word), 0.12)
    elif word.endswith(("ею", "еи")):
        add(word[:-1] + "я", 0.1); add(word[:-1] + "й", 0.1)
    if word.endswith("ы"):
        add(word[:-1] + "а", 0.15)
    if word.endswith(("у", "ой", "е")):
        add(re.sub("(у|ой|е)$", "а", word), 0.08 if female or ends == "a" else -0.05)
    if not female and word.endswith(("а", "у", "ом", "е")):
        add(re.sub("(ом|а|у|е)$", "", word), 0.05)
    if re.search("[аеоу](я|ю|ем)$", word):
        add(re.sub("(я|ю|ем)$", "й", word), 0.05)
    elif re.search("[лнмр](я|ю|ем)$", word):
        add(re.sub("(я|ю|ем)$", "ь", word), 0.03)
    return max(found)[1]


def names_in(job):
    """Per person the best word of one Bible: id -> (word, how alike, share of the verses)."""
    lang, bible, people = job
    text = verses_of(bible)
    count = collections.Counter(w for t in text.values() for w in WORD.findall(t))
    capital = {k: {w for w in WORD.findall(t) if w[0].isupper()} for k, t in text.items()}
    result = {}
    for pid, name, forms, female, where in people:
        seen = collections.Counter()
        for b, c, v in where:
            here = capital.get((b, c, v), set())
            # the verses are not numbered the same everywhere: the neighbours count too, a little less
            near = set().union(*(capital.get((b, c, v + d), set()) for d in (-2, -1, 1, 2))) - here
            for w in here:
                seen[w] += 1
            for w in near:
                seen[w] += 0.45
        best = None
        for word, n in seen.items():
            if word in NO_NAMES[lang] or count[word.lower()] >= count[word] or max(alike(word, f) for f in forms) < 0.45:
                continue
            form = nominative(word, lang, name, female, count)
            like = max([alike(form, name)] + [alike(form, f) * 0.93 for f in forms]); share = min(1, n / max(1, len(where)))
            if best is None or (like + share * 0.35, form) > best[0]:
                best = ((like + share * 0.35, form), form, like, share)
        if best and (best[2] >= 0.62 or (best[2] >= 0.5 and best[3] >= 0.6 and len(where) <= 3)):
            result[pid] = best[1:]
    return result


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "downloads")
    os.makedirs(folder, exist_ok=True)
    known = {p["id"] for p in fetch(folder, "people.json", API + "d/theographic/people.json")["people"]}
    place, forms = {}, collections.defaultdict(collections.Counter)
    for v in fetch(folder, "t_verses.json", THEOGRAPHIC + "verses.json"):
        f = v["fields"]; i = f["verseID"]
        place[v["id"]] = (int(i[:2]), int(i[2:5]), int(i[5:]))
        for name, pid in re.findall(r"\[([^\]]+)\]\(/person/([^)]+)\)", f.get("mdText", "")):
            forms[pid][name] += 1
    people = []
    for p in fetch(folder, "t_people.json", THEOGRAPHIC + "people.json"):
        f = p["fields"]
        if f.get("personLookup") in known:
            pid = f["personLookup"]
            people.append((pid, f["name"], list(dict.fromkeys([n for n, _ in forms[pid].most_common(3)] + [f["name"]])), f.get("gender") == "Female",
                           [place[x] for x in f.get("verses", []) if x in place]))

    jobs = [(lang, fetch(folder, f"b_{t}.json", f"{API}{t}/complete.json"), people) for lang, ts in BIBLES.items() for t in ts]
    with multiprocessing.Pool() as pool:
        found = pool.map(names_in, jobs, chunksize=1)
    names = {p[0]: dict.fromkeys(BIBLES, "") for p in people}
    where = {p[0]: p[4] for p in people}; english = {p[0]: p[1] for p in people}
    for lang in BIBLES:
        got = {}
        for (l, _, _), result in zip(jobs, found):   # the first Bible decides, unless a later one fits far better
            if l == lang:
                for pid, (word, like, _) in result.items():
                    if pid not in got or like > got[pid][1] + 0.25:
                        got[pid] = (word, like)
        # the name of someone else in the same verse, taken by mistake: the one it fits best keeps it
        claims = collections.defaultdict(set)
        for pid, (word, like) in got.items():
            for v in where[pid]:
                claims[v, word].add((like, pid))
        for claim in claims.values():
            top, owner = max(claim)
            for like, pid in claim:
                if like < 0.78 and top > like + 0.12 and sound(english[pid]) != sound(english[owner]):
                    got.pop(pid, None)
        for pid, (word, _) in got.items():
            names[pid][lang] = "".join(dict(zip("âêîôûÂÊÎÔÛ", "aeiouAEIOU")).get(c, c) for c in word) if lang == "es" else word

    with open(os.path.join(HERE, "corrections.txt"), encoding="utf-8") as f:
        for line in f:
            if line.strip() and not line.startswith("#"):
                pid, *right = line.rstrip("\n").split("|")
                for lang, word in zip(BIBLES, right):
                    if word:
                        names[pid][lang] = "" if word == "!" else word

    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("# The names of the persons of the family tree in the languages of the program. Built by tools/PersonNames/build_person_names.py: do not edit,\n"
                "# corrections go into tools/PersonNames/corrections.txt. The ids are those of Theographic Bible Metadata (CC BY-SA 4.0), whose English names come\n"
                "# with the persons; the others are the names as the old Bibles of each language spell them. Empty: not found, the English name is shown.\n"
                "# id|German|Spanish|French|Russian\n")
        for pid in sorted(names):
            if any(names[pid].values()):
                f.write(pid + "|" + "|".join(names[pid].values()) + "\n")
    for lang in BIBLES:
        print(lang, sum(1 for n in names.values() if n[lang]), "of", len(names))


if __name__ == "__main__":
    main()
