"""Builds the file of the search in one's own words (src/BibleStudy.Core/Search/Meaning): a language model cut down to what a question needs, and
the meaning of every verse.

Usage:  python3 build_pack.py <model dir> <translations dir> <out.bsm>
        pip install numpy onnxruntime "tokenizers<1" safetensors wordfreq

Model dir: config.json, model.safetensors, tokenizer.json and onnx/model.onnx (saved as model.onnx; a version with one-byte weights is
twice as fast and as good) of sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2
(Apache-2.0), https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2
Translations dir: <id>.json for each id below, from https://bible.helloao.org/api/<id>/complete.json; only free ones, and only numbers computed from
them go into the file. The computed vectors are kept next to the translations (<id>.npy), so a second run is quick.

- The model reads about 100 languages. Kept are the word pieces of the program's languages (and some neighbours), which makes the file a fraction.
- Weights become whole numbers of one byte, with one scale per row.
- A verse is the mean of its meaning in several translations and languages, with a share of the verses around it and of the
  heading above it: a story is told over several verses, and "David Slays Goliath" says what none of them says alone.
- Bibles count verses differently. The rows follow the English way; for the others each book is laid beside the English one by meaning.
"""
import json, re, struct, sys, unicodedata
from pathlib import Path
import numpy as np
import onnxruntime as ort
from safetensors.numpy import load_file
from tokenizers import Tokenizer
from wordfreq import top_n_list

NAME = "paraphrase-multilingual-MiniLM-L12-v2"
AROUND, HEADING = 0.5, 0.25   # how much the verses around a verse and the heading of its section count
HEADINGS = "BSB"
ENGLISH_WAY = ["ENGWEBP", "BSB", "deu_l12", "spa_r09"]                       # verses counted as in the KJV
OTHER_WAYS = {"german": "deu_tkw", "french": "fra_lsg", "synodal": "rus_syn"}   # each counts in its own way
WORDS = {"de": 80000, "en": 60000, "es": 60000, "fr": 60000, "ru": 80000, "it": 20000, "pt": 20000, "nl": 20000, "pl": 20000, "uk": 20000}
MAX_TOKENS = 96

model_dir, bibles, out = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
config = json.loads((model_dir / "config.json").read_text())
DIM, LAYERS = config["hidden_size"], config["num_hidden_layers"]
tokenizer = Tokenizer.from_file(str(model_dir / "tokenizer.json"))
tokenizer.no_padding(); tokenizer.no_truncation()


def verses(translation):
    result = {}
    for book in json.loads((bibles / f"{translation}.json").read_text())["books"]:
        for chapter in book["chapters"]:
            for item in chapter["chapter"]["content"]:
                if item["type"] != "verse": continue
                text = " ".join(p if isinstance(p, str) else p.get("text", "") for p in item["content"])
                if text := re.sub(r"\s+", " ", text).strip(): result[(book["id"], chapter["chapter"]["number"], item["number"])] = text
    return result


def headings(translation):
    """The heading each verse stands under."""
    result = {}
    for book in json.loads((bibles / f"{translation}.json").read_text())["books"]:
        heading = None
        for chapter in book["chapters"]:
            for item in chapter["chapter"]["content"]:
                if item["type"] == "heading": heading = " ".join(item["content"])
                elif item["type"] == "verse" and heading: result[(book["id"], chapter["chapter"]["number"], item["number"])] = heading
    return result


def unit(m): return m / np.linalg.norm(m, axis=-1, keepdims=True)


_session = None
def embed(texts, batch=64):
    global _session
    _session = _session or ort.InferenceSession(str(model_dir / "model.onnx"))
    names = [i.name for i in _session.get_inputs()]
    ids = [e.ids[:128] for e in tokenizer.encode_batch(texts)]
    order = sorted(range(len(ids)), key=lambda i: len(ids[i]))
    result = np.zeros((len(ids), DIM), np.float32)
    for at in range(0, len(order), batch):
        part = order[at:at + batch]
        x = np.ones((len(part), max(len(ids[i]) for i in part)), np.int64); mask = np.zeros_like(x)
        for r, i in enumerate(part): x[r, :len(ids[i])] = ids[i]; mask[r, :len(ids[i])] = 1
        feed = {"input_ids": x, "attention_mask": mask, "token_type_ids": np.zeros_like(x)}
        hidden = _session.run(None, {n: feed[n] for n in names})[0]
        result[part] = unit((hidden * mask[..., None]).sum(1) / mask.sum(1, keepdims=True))
    return result


def vectors(translation, texts):
    kept = bibles / f"{translation}.npy"
    if not kept.exists(): np.save(kept, embed([texts[k] for k in sorted(texts)]).astype(np.float16))
    return dict(zip(sorted(texts), np.load(kept).astype(np.float32)))


def lay_beside(a, b, band=130):
    """For each row of a the row of b that says the same, with both in the same order (dynamic time warping by similarity)."""
    sim = a @ b.T
    n, m = sim.shape
    best = np.full((n + 1, m + 1), -np.inf); best[0, 0] = 0
    step = np.zeros((n + 1, m + 1), np.int8)
    for i in range(1, n + 1):
        middle = i * m // n
        for j in range(max(1, middle - band), min(m, middle + band) + 1):
            options = (best[i - 1, j - 1] + sim[i - 1, j - 1], best[i - 1, j] + sim[i - 1, j - 1] * .5 - .1, best[i, j - 1] + sim[i - 1, j - 1] * .5 - .1)
            step[i, j] = k = int(np.argmax(options)); best[i, j] = options[k]
    match = np.full(n, -1); i, j = n, m
    while i > 0 and j > 0:
        if match[i - 1] < 0 or sim[i - 1, j - 1] > sim[i - 1, match[i - 1]]: match[i - 1] = j - 1
        i, j = [(i - 1, j - 1), (i - 1, j), (i, j - 1)][step[i, j]]
    return match


# ---- the verses --------------------------------------------------------------------------------------------------------------------
reference = verses("eng_kjv")
keys = sorted(reference); row = {k: i for i, k in enumerate(keys)}
total = np.zeros((len(keys), DIM), np.float32)
seen = [reference]
for translation in ENGLISH_WAY:
    texts = verses(translation); seen.append(texts)
    for k, v in vectors(translation, texts).items():
        if k in row: total[row[k]] += v
print("verses without a vector:", int((np.abs(total).sum(1) == 0).sum()))
total[np.abs(total).sum(1) == 0] = total.mean(0)
middle = unit(total).mean(0)
english = unit(unit(total) - middle)

numberings, rows = [], []
def number(name, table):
    books = {}
    for book, chapter, verse in table:
        counts = books.setdefault(book, [])
        while len(counts) < chapter: counts.append(0)
        counts[chapter - 1] = max(counts[chapter - 1], verse)
    numberings.append({"name": name, "books": books})
    for book in sorted(books):
        for chapter, count in enumerate(books[book], 1): rows.extend(table.get((book, chapter, v), -1) for v in range(1, count + 1))
number("english", row)
for name, translation in OTHER_WAYS.items():
    texts = verses(translation); seen.append(texts); own = vectors(translation, texts); table = {}; moved = 0
    for book in sorted({k[0] for k in texts} & {k[0] for k in keys}):
        mine = [k for k in sorted(texts) if k[0] == book]; theirs = [k for k in keys if k[0] == book]
        a = np.array([own[k] for k in mine]); a = unit(a - np.array(list(own.values())).mean(0))
        for k, j in zip(mine, lay_beside(a, english[[row[t] for t in theirs]])):
            table[k] = row[theirs[j]]; moved += theirs[j] != k
    # a chapter that is as long as the English one has the same verses: one laid elsewhere is a mistake (psalms are looked at more closely:
    # their numbers move, and one may have a heading more and a verse less)
    length = lambda t: {c: sum(1 for k in t if k[:2] == c) for c in {k[:2] for k in t}}
    mine, theirs = length(table), length(row)
    for c in mine:
        inside = [k for k in table if k[:2] == c and k in row]
        if mine[c] == theirs.get(c) == len(inside) and sum(table[k] == row[k] if c[0] == "PSA" else keys[table[k]][:2] == c for k in inside) * 2 > len(inside): table.update({k: row[k] for k in inside})
    for k, r in table.items(): total[r] += own[k]
    number(name, table)
    print(name, len(table), "verses,", moved, "with another number than in English")

verse = unit(total); around = np.zeros_like(verse)
chapter = np.array([hash(k[:2]) for k in keys])
for distance, weight in ((1, 1), (2, .5), (3, .25)):
    same = (chapter[distance:] == chapter[:-distance])[:, None]
    around[distance:] += weight * same * verse[:-distance]; around[:-distance] += weight * same * verse[distance:]
verse = unit(verse + AROUND * unit(around))
above = headings(HEADINGS); texts = sorted(set(above.values()))
meaning = dict(zip(texts, embed(texts)))
verse += HEADING * np.array([meaning[above[k]] if k in above else verse[row[k]] for k in keys])
verse /= 1 + HEADING   # not made length 1 again: the score stays the mean of both

# ---- the word pieces ---------------------------------------------------------------------------------------------------------------
spec = json.loads((model_dir / "tokenizer.json").read_text())
pieces = spec["model"]["vocab"]
special = [pieces.index(p) for p in pieces if p[0] in ("<s>", "</s>", "<unk>")]
keep = set(special)
def use(texts):
    for e in tokenizer.encode_batch(texts, add_special_tokens=False): keep.update(e.ids)
for texts in seen: use(list(texts.values()))
for language, count in WORDS.items():
    words = top_n_list(language, count)
    use(words); use([w.capitalize() for w in words])
scripts = ("LATIN", "CYRILLIC", "GREEK", "HEBREW", "DIGIT")
for i, (piece, _) in enumerate(pieces):
    if len(piece.strip("\u2581")) <= 1 and (piece == "\u2581" or not piece.strip("\u2581").isalpha() or unicodedata.name(piece.strip("\u2581"), "").startswith(scripts)): keep.add(i)
keep = sorted(i for i in keep if i < len(pieces))
print("word pieces:", len(keep), "of", len(pieces))

# ---- the file ----------------------------------------------------------------------------------------------------------------------
sections, blob = {}, bytearray()
def add(name, data):
    data = data if isinstance(data, (bytes, bytearray)) else np.ascontiguousarray(data).tobytes()
    while len(blob) % 4: blob.append(0)
    sections[name] = [len(blob), len(data)]; blob.extend(data)
def add_bytes(name, scale_name, m):
    scale = np.abs(m).max(1) / 127; scale[scale == 0] = 1
    add(name, np.round(m / scale[:, None]).astype(np.int8)); add(scale_name, scale.astype("<f4"))

w = {k.removeprefix("bert.").removeprefix("0.auto_model."): v.astype(np.float32) for k, v in load_file(model_dir / "model.safetensors").items() if v.dtype.kind == "f"}
emb = w["embeddings.word_embeddings.weight"][keep]
add("vocab", b"".join(struct.pack("<H", len(p := pieces[i][0].encode())) + p + struct.pack("<f", pieces[i][1]) for i in keep))
add_bytes("emb", "emb.s", emb)
first = config["pad_token_id"] + 1 if config["model_type"] == "xlm-roberta" else 0   # where the positions of a text begin
add("pos", (w["embeddings.position_embeddings.weight"][first:first + MAX_TOKENS] + w["embeddings.token_type_embeddings.weight"][0]).astype("<f4"))
def norm(name, key): add(name, np.concatenate([w[key + ".weight"], w[key + ".bias"]]).astype("<f4"))
norm("embnorm", "embeddings.LayerNorm")
for i in range(LAYERS):
    layer = f"encoder.layer.{i}."
    for short, key in {"q": "attention.self.query", "k": "attention.self.key", "v": "attention.self.value", "o": "attention.output.dense", "up": "intermediate.dense", "down": "output.dense"}.items():
        add_bytes(f"{i}.{short}.w", f"{i}.{short}.s", w[layer + key + ".weight"]); add(f"{i}.{short}.b", w[layer + key + ".bias"].astype("<f4"))
    norm(f"{i}.norm1", layer + "attention.output.LayerNorm"); norm(f"{i}.norm2", layer + "output.LayerNorm")
add_bytes("vec", "vec.s", verse)
add("rows", np.array(rows, "<i4"))
where = {pieces[i][0]: n for n, i in enumerate(keep) if i in special}
header = json.dumps({"name": NAME, "dim": DIM, "layers": LAYERS, "heads": config["num_attention_heads"], "ffn": config["intermediate_size"], "maxTokens": MAX_TOKENS,
    "tokens": len(keep), "verses": len(keys), "bos": where["<s>"], "eos": where["</s>"], "unk": where["<unk>"], "normEps": config["layer_norm_eps"],
    "numberings": numberings, "sections": sections}, separators=(",", ":")).encode()
header += b" " * (-(12 + len(header)) % 4)
out.write_bytes(b"BSMEAN01" + struct.pack("<i", len(header)) + header + blob)
print(out, round(out.stat().st_size / 1e6, 1), "MB")
