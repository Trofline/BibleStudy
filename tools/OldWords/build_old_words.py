"""Finds the places in the KJV where an old word means what words.txt says and writes
src/BibleStudy.Core/Data/old_words.txt.

    python3 build_old_words.py <folder>            write the data file
    python3 build_old_words.py <folder> --list X   print every place chosen for the word X, to read through

<folder> holds complete.json (https://bible.helloao.org/api/eng_kjv/complete.json) and w/<BOOK>.<chapter>.json
(https://bible.helloao.org/api/eng_kjv/<BOOK>/<chapter>.words.json: which Greek or Hebrew word stands behind which
English one). The Strong's numbers are used here only, so the app needs neither them nor the network.
"""
import json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "../../src/BibleStudy.Core/Data/old_words.txt")


def verses(folder):
    with open(f"{folder}/complete.json", encoding="utf-8") as f:
        bible = json.load(f)
    out = {}
    for book in bible["books"]:
        for c in book["chapters"]:
            n = c["chapter"]["number"]
            with open(f'{folder}/w/{book["id"]}.{n}.json', encoding="utf-8") as f:
                words = json.load(f)["verses"]
            for item in c["chapter"]["content"]:
                if item["type"] != "verse":
                    continue
                text, tags = "", []
                for i, part in enumerate(item["content"]):
                    s = part if isinstance(part, str) else part.get("text")
                    if s is None:
                        continue
                    if text and not text[-1].isspace() and s and s[0].isalnum():
                        text += " "
                    at = len(text)
                    text += s
                    tags += [(at + t["start"], at + t["end"], t["strongs"])
                             for t in words.get(str(item["number"]), []) if t["contentIndex"] == i]
                out[f'{book["id"]} {n}:{item["number"]}'] = (text, tags)
    return out


def finder(forms):
    # The same rule as OldWords.cs: whole words, any case, the longest form first
    return re.compile(r"(?<![\w’'-])(?:" + "|".join(
        re.escape(f).replace(r"\ ", r"\s+") for f in sorted(forms, key=len, reverse=True)) + r")(?![\w-])", re.I)


def spec():
    with open(os.path.join(HERE, "words.txt"), encoding="utf-8") as f:
        for no, line in enumerate(f, 1):
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            cols = [c.strip() for c in line.split("|")]
            if len(cols) != 4 or not cols[1]:
                sys.exit(f"words.txt:{no}: four columns expected")
            forms = list(dict.fromkeys(x.strip() for x in cols[0].split(",")))
            where = re.findall(r"\*|[GH]\d+|[+-]\w{3} \d+:\d+(?:#\d+)?", cols[3])
            if " ".join(where) != " ".join(cols[3].split()):
                sys.exit(f"words.txt:{no}: cannot read {cols[3]}")
            yield no, forms, cols[1], cols[2], where


def choose(bible):
    """entry -> [(verse, n-th hit in the verse, hits in the verse, start, end)]"""
    taken, chosen, trouble = {}, [], []
    low = {ref: text.lower() for ref, (text, _) in bible.items()}
    for no, forms, then, now, where in sorted(spec(), key=lambda e: (-max(f.count(" ") for f in e[1]), e[0])):
        rx, everywhere = finder(forms), "*" in where
        strongs = {w for w in where if w[0] in "GH"}
        plus = {w[1:] for w in where if w[0] == "+"}
        minus = {w[1:] for w in where if w[0] == "-"}
        unused, places = set(where) - {"*"}, []
        starts = {f.split()[0].lower() for f in forms}
        for ref, (text, tags) in bible.items():
            if not any(s in low[ref] for s in starts):
                continue
            found = list(rx.finditer(text))
            for n, m in enumerate(found, 1):
                here = {s for a, b, ss in tags if a < m.end() and b > m.start() for s in ss}
                names = {ref, f"{ref}#{n}"}
                unused -= {"-" + x for x in names}
                if names & minus or not (everywhere or strongs & here or names & plus):
                    continue
                unused -= {"+" + x for x in names} | here
                if any(a < m.end() and b > m.start() for a, b in taken.get(ref, [])):
                    continue
                taken.setdefault(ref, []).append(m.span())
                places.append((ref, n, len(found), *m.span()))
        if unused or not places:
            trouble.append(f"words.txt:{no} {forms[0]}: never matched: {' '.join(sorted(unused)) or 'anything'}")
        chosen.append((no, forms, then, now, places))
    return sorted(chosen), trouble


def refs(places):
    """GEN 1:28,30 9:1;EXO 2:3#2 : a # names the hit when not every one in the verse is meant"""
    books, perverse = {}, {}
    for ref, n, total, *_ in places:
        perverse.setdefault(ref, [total]).append(n)
    for ref, (total, *ns) in perverse.items():
        book, cv = ref.split(" ")
        c, v = cv.split(":")
        for x in ([v] if len(ns) == total else [f"{v}#{n}" for n in ns]):
            books.setdefault(book, {}).setdefault(c, []).append(x)
    return ";".join(b + " " + " ".join(f"{c}:{','.join(vs)}" for c, vs in cs.items()) for b, cs in books.items())


def main():
    bible = verses(sys.argv[1])
    chosen, trouble = choose(bible)
    if "--list" in sys.argv:
        for w in sys.argv[sys.argv.index("--list") + 1:]:
            for no, forms, then, now, places in chosen:
                if w in forms or w == "all":
                    print(f"## {', '.join(forms)} = {then} ({len(places)})")
                    for ref, n, total, a, b in places:
                        t = bible[ref][0]
                        print(f"  {ref}  {t[max(0, a - 35):a]}[{t[a:b]}]{t[b:b + 35]}".replace("\n", " "))
    else:
        with open(OUT, "w", encoding="utf-8", newline="\n") as f:
            f.write("# Written by tools/OldWords/build_old_words.py from words.txt. Do not edit by hand.\n")
            f.write("# forms|meaning in these verses|meaning today|verses (#n: only the n-th time in the verse)\n")
            for _, forms, then, now, places in chosen:
                if places:
                    f.write(f"{','.join(forms)}|{then}|{now}|{refs(places)}\n")
        print(len(chosen), "entries,", sum(len(e[4]) for e in chosen), "places,", os.path.getsize(OUT), "bytes")
    print("\n".join(trouble), file=sys.stderr)


if __name__ == "__main__":
    main()
