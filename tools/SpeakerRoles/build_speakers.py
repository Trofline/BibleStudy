#!/usr/bin/env python3
"""Builds src/BibleStudy.Core/Data/speakers.txt: who speaks in which verse of the Bible, for reading it with assigned roles.

  python3 tools/SpeakerRoles/build_speakers.py <folder of Clear-Bible/speaker-quotations> <CharacterVerse.txt of sillsdev/Glyssen>

Where a speech begins and ends comes from the MACULA Quotation and Speaker Data (Clear Bible, CC BY 4.0, word for word in the original text), who
speaks in a verse from Glyssen (SIL and Faith Comes By Hearing, MIT). Only the outermost speech counts: what Jesus quotes, Jesus reads. Names of
persons come from Data/person_names.txt, everyone else from roles.txt next to this script.
"""
import collections, itertools, json, os, re, sys

MACULA, GLYSSEN = sys.argv[1], sys.argv[2]
HERE = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(HERE, "..", "..", "src", "BibleStudy.Core", "Data")
BOOKS = ("GEN EXO LEV NUM DEU JOS JDG RUT 1SA 2SA 1KI 2KI 1CH 2CH EZR NEH EST JOB PSA PRO ECC SNG ISA JER LAM EZK DAN HOS JOL AMO OBA JON MIC NAM HAB ZEP HAG ZEC MAL "
         "MAT MRK LUK JHN ACT ROM 1CO 2CO GAL EPH PHP COL 1TH 2TH 1TI 2TI TIT PHM HEB JAS 1PE 2PE 1JN 2JN 3JN JUD REV").split()
read = lambda *p: open(os.path.join(*p), encoding="utf-8-sig")

# ---- the words of the original text, and which of them lie in one speech -----------------------------------------------------
words, runs, inside = [], collections.defaultdict(list), False   # words: (book, chapter, verse), id, letters
run = -1
for line in read(MACULA, "tsv", "alignment-quotations-clear.tsv"):
    if line.startswith("+++"): inside, run = True, run + 1; continue
    if line.startswith("---"): inside = False; continue
    f = line.rstrip("\n").split("\t")
    if len(f) < 5 or f[0] == "depth": continue
    book, place = f[3].split("!")[0].split(" ")
    c, v = map(int, place.split(":"))
    words.append(((book, c, v), f[2], len(f[4])))
    if inside: runs[run].append(len(words) - 1)

# ---- the numbers of the verses: the source counts as the Hebrew Bible does, Glyssen and most English Bibles differ in places ---
hebrew = collections.defaultdict(dict)
for (b, c, v), _, _ in words: hebrew[b][c] = max(hebrew[b].get(c, 0), v)
kjv = [x for l in read(DATA, "sword_versifications.txt") if l.startswith("kjv|") for x in l.strip().split("|")[2].split(";") if x]
english = {b: dict(enumerate(map(int, x.split(":")[1].split(",")), 1)) for b, x in zip(BOOKS, kjv)}
to_english = {}
for b in hebrew:
    h = [(c, v) for c in sorted(hebrew[b]) for v in range(1, hebrew[b][c] + 1)]
    e = [(c, v) for c in sorted(english[b]) for v in range(1, english[b][c] + 1)]
    for i, (c, v) in enumerate(h):
        if b == "PSA": to_english[b, c, v] = (c, max(1, v - max(0, hebrew[b][c] - english[b][c])))   # the heading is a verse of its own
        elif len(h) == len(e): to_english[b, c, v] = e[i]
        elif hebrew[b][c] == english[b].get(c): to_english[b, c, v] = (c, v)
        else: to_english[b, c, v] = min(e, key=lambda x: (abs(e.index(x) - i)))   # one verse more or less in the whole book

# ---- who speaks --------------------------------------------------------------------------------------------------------------
WEIGHT = {"Normal": 3, "Dialogue": 3, "Implicit": 3, "Quotation": 1.5}
listed = collections.defaultdict(list)
for line in read(GLYSSEN):
    f = line.rstrip("\r\n").split("\t")
    if line.startswith("#") or len(f) < 7 or not (m := re.match(r"(\d+)(?:-(\d+))?$", f[2])): continue
    if f[6] in ("Indirect", "Interruption", "Rare", "Alternate") or f[3] == "Needs Review" or f[3].startswith(("interruption", "BC-", "extra", "intro")): continue
    name = "Joseph's brothers" if f[3].count("/") >= 5 and "Dan" in f[3].split("/") else f[7] if len(f) > 7 and f[7] else f[3].split("/")[0]
    for v in range(int(m[1]), int(m[2] or m[1]) + 1): listed[f[0], int(f[1]), v].append((name, WEIGHT.get(f[6], 1)))

hints = {}   # the subject of the verb of saying, as the source gives it
for x in json.load(read(MACULA, "json", "SpeakerProjections-clear.json")).values():
    for p in x["Projections"]:
        if p["Words"]: hints.setdefault(p["Words"][0]["Id"], " ".join(p.get("ClearSubjectReferentLabels") or []).lower())

def telling(name): return set(re.findall(r"[a-z]{4,}", name.lower())) - {"king", "from", "with", "that", "some", "young", "their", "other"}

at, scores = collections.defaultdict(list), {}
for r, ws in sorted(runs.items()):
    verses = list(dict.fromkeys(words[w][0] for w in ws))
    s = collections.Counter()
    for h in verses:
        for name, weight in listed.get((h[0],) + to_english[h], ()): s[name] += weight / len(verses)
    scores[r] = s
    at[verses[0]].append(r)

speaker, last = {}, None
places = list(at)
for number, h in enumerate(places):
    rs = at[h]
    after = scores[at[places[number + 1]][0]] if number + 1 < len(places) else {}
    after = next(iter(after)) if len(after) == 1 else None
    choices = []
    for r in rs:
        s = scores[r]
        many = len({words[w][0] for w in runs[r]}) > 1
        choices.append([n for n in s if not many or s[n] >= max(s.values()) * .6][:(1 if len(rs) > 8 else 3 if len(rs) > 5 else 6)] or [None])
    several = len(set().union(*map(set, choices))) > 1
    best = None
    for combo in itertools.product(*choices):   # everyone who speaks in the verse gets a turn, and who answers is not who asked
        value, before = 1.2 * len(set(combo)), last
        for r, name in zip(rs, combo):
            if name is None: continue
            value += scores[r][name]
            if telling(name) & set(re.findall(r"[a-z]+", hints.get(words[runs[r][0]][1], ""))): value += 3
            if several and name == before: value -= .5
            before = name
        if several and combo[-1] is not None and combo[-1] == after: value -= .5
        if best is None or value > best[0]: best = (value, combo)
    speaker.update(zip(rs, best[1])); last = best[1][-1]

# ---- the names of the roles ---------------------------------------------------------------------------------------------------
persons = collections.defaultdict(list)
for line in read(DATA, "person_names.txt"):
    if line.startswith("#"): continue
    f = line.rstrip("\n").split("|")
    persons[f[0].rpartition("_")[0].replace("-", "")].append(f[1:])
patterns = [(re.compile(p), v) for p, v in (l.rstrip("\n").rsplit(" = ", 1) for l in read(HERE, "roles.txt") if l.strip() and not l.startswith("#"))]
crowd = {f[0]: f[1] != "1" for f in (l.split("\t") for l in read(MACULA, "tsv", "character_detail.semantic_data.tsv"))}

def role(name):
    """English|German|Spanish|French|Russian, None for the narrator."""
    if name is None or name.startswith("narrator") or name in ("scripture", "no one", "someone"): return None
    short = re.sub(r"\s*\((old|boy|.*hypothetical.*|.*vision.*)\)", "", name)
    for pattern, value in patterns:
        if pattern.pattern.startswith("!") and re.search(pattern.pattern[1:], short): return value
    base = re.split(r",| \(| the | of | \d", short)[0].strip()
    key = base.lower().replace("-", "")
    group = re.search(r"men of|people of|elders of|tribes|, all|leaders|messengers", short)
    if base[0].isupper() and " " not in base and key in persons and "'" not in short.split(",")[0] and not group:
        names = max(persons[key], key=lambda x: sum(map(bool, x)))
        return "|".join([base] + [n or base for n in names])
    for pattern, value in patterns:
        if pattern.search(short): return None if value == "-" else value
    sys.exit(f"no role for: {name}")

# ---- writing it: the chapter with its last verse, then every speech from verse.percent to verse.percent ------------------------
length, before = collections.Counter(), []
for h, _, n in words: before.append(length[h]); length[h] += n
used, groups, chapters = collections.Counter(), collections.Counter(), collections.defaultdict(list)
speeches = []
for r, ws in sorted(runs.items()):
    if (name := role(speaker.get(r))) is None: continue
    used[name] += 1; groups[name] += 1 if crowd.get(speaker[r], speaker[r].endswith("s brothers")) else -1
    speeches.append((ws, name))
order = {n: i for i, (n, _) in enumerate(used.most_common())}
for ws, name in speeches:
    parts = {}
    for w in ws:
        h, _, n = words[w]
        a, b = parts.get(h, (before[w], 0)); parts[h] = (a, before[w] + n)
    for h, (a, b) in parts.items():
        a, b = round(100 * a / length[h]), round(100 * b / length[h])
        if b <= a: continue
        for numbering in (0, 1):
            c, v = (h[1], h[2]) if numbering == 0 else to_english[h]
            chapters[h[0], c, numbering].append((v, a, b, order[name]))

def line(book, c, numbering):
    out = []
    for v, a, b, o in chapters[book, c, numbering]:
        if out and out[-1][3] == o and out[-1][2] == (v - 1, 100) and a == 0: out[-1][2] = (v, b)
        else: out.append([None, (v, a), (v, b), o])
    place = lambda p, whole: str(p[0]) if p[1] == whole else f"{p[0]}.{p[1]}"
    return ";".join(f"{place(x[1], 0)}-{place(x[2], 100)}={x[3]}" for x in out)

with open(os.path.join(DATA, "speakers.txt"), "w", encoding="utf-8", newline="\n") as o:
    o.write("# Who speaks where in the Bible, for reading with assigned roles. Built by tools/SpeakerRoles/build_speakers.py: do not edit, corrections go into the tool.\n"
            "# MACULA Quotation and Speaker Data, (c) 2023 by Clear Bible, Inc (CC BY 4.0), https://github.com/Clear-Bible/speaker-quotations/, and Glyssen,\n"
            "# Copyright (c) 2014-2020 SIL LSDev and Faith Comes By Hearing (MIT); put together and changed for this program.\n"
            "# @English|German|Spanish|French|Russian, numbered from 0; * = several speak together\n"
            "# book chapter last verse|from-to=role;...: verse, or verse.percent of its letters; a chapter that Bibles number differently stands twice\n")
    for n in order: o.write(("@*" if groups[n] > 0 else "@") + n + "\n")
    for b in BOOKS:
        for c in sorted({k[1] for k in chapters if k[0] == b}):
            seen = set()
            for numbering, count in ((0, hebrew[b].get(c)), (1, english[b].get(c))):
                if count is None or count in seen or (b, c, numbering) not in chapters: continue
                seen.add(count); o.write(f"{b} {c} {count}|{line(b, c, numbering)}\n")
print(len(order), "roles,", len(speeches), "speeches,", sum(1 for s in speaker.values() if s is None), "without a speaker")
