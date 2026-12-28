# Builds src/BibleStudy.Core/Data/echo_words.tsv.gz: the words of the Hebrew Old and the Greek New Testament with their base form, and for the
# Hebrew words the Greek word the Septuagint has there. The "echoes" (EchoIndex in the app) are worked out from it.
# Source: MACULA Hebrew (WLC/tsv/macula-hebrew.tsv, kept in Git LFS: media.githubusercontent.com) and MACULA Greek
# (Nestle1904/tsv/macula-greek-Nestle1904.tsv), Clear Bible, CC BY 4.0, https://github.com/Clear-Bible
# Usage: python3 -I build_echo_words.py <macula-hebrew.tsv> <macula-greek-Nestle1904.tsv> <out.tsv.gz>
#
# Format, one line each, fields separated by tabs:
#   L  Strong number  base form  most frequent English gloss  1 when it is nearly always a name     (numbered from 0 in this order)
#   V  book  chapter  verse  words          a word is text[|base form[|Greek word of the Septuagint]], the numbers in base 36
# Only words with a meaning of their own have a base form: no articles, prepositions, conjunctions, pronouns or "not".
import collections, csv, gzip, re, sys, unicodedata

csv.field_size_limit(10 ** 9)
DIGITS = '0123456789abcdefghijklmnopqrstuvwxyz'


def base36(n):
    s = ''
    while True:
        n, r = divmod(n, 36)
        s = DIGITS[r] + s
        if n == 0:
            return s


def rows(path):
    with open(path, encoding='utf-8') as f:
        yield from csv.DictReader(f, delimiter='\t', quoting=csv.QUOTE_NONE)


def plain(s):  # without the accents of the reading tradition, the vowels stay
    return ''.join(c for c in unicodedata.normalize('NFC', s) if not ('\u0591' <= c <= '\u05AF' or c in '\u05BD\u2060\u200d|')).strip()


def gloss(s):  # "he.will.make" -> "he will make", "[the] beginning" -> "beginning", "the.land" -> "land"
    s = re.sub(r'\s+', ' ', re.sub(r'\[[^\]]*\]|\([^)]*\)', ' ', s).replace('.', ' ')).strip(' ,;:!?')
    return re.sub(r'^((the|a|an|of) )+', '', s)


verses, lemma, names, seen = {}, {}, collections.Counter(), collections.Counter()
glosses, greek_forms = collections.defaultdict(collections.Counter), collections.defaultdict(collections.Counter)

open_word = None
for r in rows(sys.argv[1]):
    ref = r['ref'].split('!')[0]
    number = r['strongnumberx'].lstrip('0')
    content = r['class'] in ('noun', 'verb', 'adj', 'adv', 'num', 'ij') and number and r['type'] not in ('interrogative', 'negative')
    key = 'H' + number if content else ''
    lxx = 'G' + r['greekstrong'].strip() if content and r['greekstrong'].strip().isdigit() else ''
    name = r['type'] in ('proper', 'gentilic')
    if key:
        lemma.setdefault(key, r['lemma'])
        glosses[key][gloss(r['gloss'])] += 1
    for k in filter(None, (key, lxx)):
        seen[k] += 1
        names[k] += name
    if lxx:
        glosses[lxx][gloss(r['gloss'])] += 0
        greek_forms[lxx][r['greek']] += 1
    # one word in writing can be several here (preposition + noun + suffix): they are put together again
    if open_word and open_word[0] == ref:
        w = open_word[1]
        w[0] += r['text']
        if key and not w[1]:
            w[1], w[2] = key, lxx
    else:
        w = [r['text'], key, lxx]
        verses.setdefault(ref, []).append(w)
    open_word = None if r['after'] else (ref, w)

NOT = {'3756', '3361', '3780', '3761', '3366'}  # οὐ, μή, οὐχί, οὐδέ, μηδέ
for r in rows(sys.argv[2]):
    ref = r['ref'].split('!')[0]
    content = r['class'] in ('noun', 'verb', 'adj', 'adv', 'num', 'intj') and r['strong'].isdigit() and r['strong'] not in NOT
    key = 'G' + r['strong'] if content else ''
    if key:
        lemma.setdefault(key, r['lemma'])
        glosses[key][gloss(r['gloss'])] += 1
        seen[key] += 1
        names[key] += r['type'] == 'proper'
    verses.setdefault(ref, []).append([r['text'], key, ''])

for k, forms in greek_forms.items():
    lemma.setdefault(k, forms.most_common(1)[0][0])
for n in NOT:  # the Septuagint column has them too
    seen.pop('G' + n, None)

numbers = {k: i for i, (k, _) in enumerate(seen.most_common())}
count = 0
with gzip.GzipFile(sys.argv[3], 'wb', compresslevel=9, mtime=0) as out:
    def line(*parts):
        out.write(('\t'.join(parts) + '\n').encode('utf-8'))
    line('# Words of the Bible for the echoes. Built from MACULA Hebrew and Greek (Clear Bible, CC BY 4.0) by tools/Echoes/build_echo_words.py')
    for k in numbers:
        best = next((g for g, _ in glosses[k].most_common() if g), '')
        line('L', k, plain(lemma[k]), best, '1' if names[k] * 2 > seen[k] else '')
    for ref, words in verses.items():
        book, place = ref.split(' ')
        cells = []
        for text, key, lxx in words:
            text = plain(text).replace(' ', '')
            if not text:
                continue
            count += 1
            cell = text
            if key in numbers:
                cell += '|' + base36(numbers[key])
            if lxx in numbers:
                cell += '|' + base36(numbers[lxx])
            cells.append(cell)
        line('V', book, *place.split(':'), ' '.join(cells))
print(len(numbers), 'base forms,', len(verses), 'verses,', count, 'words')
