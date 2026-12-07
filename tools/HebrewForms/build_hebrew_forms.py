# Builds src/BibleStudy.Core/Data/hebrew_forms.tsv.gz: every Hebrew word form of the Old Testament with its most frequent analysis.
# Source: STEPBible TAHOT (Translators Amalgamated Hebrew OT), Tyndale House Cambridge, CC BY 4.0,
# https://github.com/STEPBible/STEPBible-Data/tree/master/Translators%20Amalgamated%20OT+NT (the four "TAHOT ... .txt" files).
# Usage: python3 -I build_hebrew_forms.py <out.tsv.gz> <TAHOT files...>
# The normalization must stay the same as HebrewForms.Normalize in the app.
import re, sys, gzip, unicodedata, collections, glob
row = re.compile(r'^([1-3]?[A-Za-z]{2,3})\.\d+\.\d+#\d+=')
def norm(s):
    s = unicodedata.normalize('NFD', s).replace('\u05BA', '\u05B9')
    return ''.join(c for c in s if '\u05D0' <= c <= '\u05EA' or '\u05B0' <= c <= '\u05BC' or c in '\u05BF\u05C1\u05C2\u05C7')
def cons(s): return ''.join(c for c in s if '\u05D0' <= c <= '\u05EA')
stats = collections.defaultdict(collections.Counter)
for path in sys.argv[2:]:
    for line in open(path, encoding='utf-8'):
        if not row.match(line): continue
        c = line.rstrip('\n').split('\t')
        if len(c) < 6: continue
        heb = re.sub(r'\\[^/]*', '', c[1])          # maqaf, sof pasuq, paseq after "\"
        form = norm(heb.replace('/', ''))
        if not form: continue
        tr = c[2].replace('/', '').replace('.', '').replace('-', '').strip().lower()
        parts = [g.strip() for g in c[3].split('/')]
        segs = c[5].strip()[1:].split('/')
        # TAHOT glosses follow the Hebrew ("heart/ his"): for a noun or a participle with a pronoun suffix English puts the pronoun first ("his heart")
        nominal = lambda m: m[:1] == 'N' or (m[:1] == 'V' and m[2:3] in ('r', 's'))
        if len(parts) == len(segs) and len(segs) > 1 and segs[-1].startswith('Sp') and nominal(segs[-2]):
            parts = parts[:-2] + [parts[-1], parts[-2]]
        gl = re.sub(r'\s+', ' ', ' '.join(p for p in parts if p)).strip()
        m = re.search(r'\{H(\d+)', c[4])
        st = 'H%04d' % int(m.group(1)) if m else ''
        mo = c[5].strip()
        stats[form][(tr, gl, st, mo)] += 1
with gzip.open(sys.argv[1], 'wt', encoding='utf-8', compresslevel=9) as out:
    out.write('# Hebrew word forms of the Old Testament with their most frequent analysis. Built from STEPBible TAHOT (Tyndale House Cambridge, CC BY 4.0) by tools/build_hebrew_forms.py\n')
    for form in sorted(stats):
        (tr, gl, st, mo), n = stats[form].most_common(1)[0]
        out.write(f'{form}\t{tr}\t{gl}\t{st}\t{mo}\t{sum(stats[form].values())}\n')
print(len(stats))
