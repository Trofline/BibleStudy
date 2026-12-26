"""Makes src/BibleStudy.Core/Data/bible_names.tsv.gz (book names of all languages) and bible_words.tsv.gz (the most frequent words of each language).

Only lists are kept (names of books, frequent words), no Bible text. Sources, all fetched by hand into the folder given as BIBLES:
  av.json, books/<id>.json, full/<id>.json   https://bible.helloao.org/api/ (available_translations, books, complete)
  bcv/                                       npm bible-passage-reference-parser (MIT): ways to write book names
  stopwords-iso.json                         npm stopwords-iso (MIT)
  zefxml/                                    Zefania XML modules, for languages the others do not have
  names_curated.txt (here)                   names as they are shown, for languages whose names above are missing or in capitals
Run: BIBLES=/path/to/bibles python3 tools/BibleNames/generate.py
"""
import json,glob,collections,re,unicodedata,gzip,os,concurrent.futures as cf
HERE=os.path.dirname(os.path.abspath(__file__)); B=os.environ['BIBLES']
ts={x['id']:x for x in json.load(open(B+'/av.json'))['translations']}
OUT=HERE+'/../../src/BibleStudy.Core/Data/'
IDS='GEN EXO LEV NUM DEU JOS JDG RUT 1SA 2SA 1KI 2KI 1CH 2CH EZR NEH EST JOB PSA PRO ECC SNG ISA JER LAM EZK DAN HOS JOL AMO OBA JON MIC NAM HAB ZEP HAG ZEC MAL MAT MRK LUK JHN ACT ROM 1CO 2CO GAL EPH PHP COL 1TH 2TH 1TI 2TI TIT PHM HEB JAS 1PE 2PE 1JN 2JN 3JN JUD REV'.split()
OSIS=dict(zip('Gen Exod Lev Num Deut Josh Judg Ruth 1Sam 2Sam 1Kgs 2Kgs 1Chr 2Chr Ezra Neh Esth Job Ps Prov Eccl Song Isa Jer Lam Ezek Dan Hos Joel Amos Obad Jonah Mic Nah Hab Zeph Hag Zech Mal Matt Mark Luke John Acts Rom 1Cor 2Cor Gal Eph Phil Col 1Thess 2Thess 1Tim 2Tim Titus Phlm Heb Jas 1Pet 2Pet 1John 2John 3John Jude Rev'.split(),IDS))
OSIS.update(Tob='TOB',Jdt='JDT',GkEsth='ESG',Wis='WIS',Sir='SIR',Bar='BAR',EpJer='LJE',SgThree='S3Y',Sus='SUS',Bel='BEL',PrMan='MAN',**{'1Macc':'1MA','2Macc':'2MA','3Macc':'3MA','4Macc':'4MA','1Esd':'1ES','2Esd':'2ES'})
ISO='afr:af amh:am arb:ar ara:ar asm:as aze:az azj:az bel:be ben:bn bod:bo bos:bs bul:bg cat:ca ces:cs cym:cy cmn:zh zho:zh dan:da deu:de ell:el eng:en epo:eo ekk:et est:et eus:eu ewe:ee fas:fa pes:fa fin:fi fra:fr gle:ga glg:gl gla:gd guj:gu hat:ht hau:ha heb:he hin:hi hrv:hr hun:hu hye:hy ibo:ig ind:id isl:is ita:it jav:jv jpn:ja kan:kn kat:ka kaz:kk khm:km kin:rw kir:ky kor:ko kmr:ku lao:lo lat:la lvs:lv lav:lv lin:ln lit:lt lug:lg mal:ml mar:mr mkd:mk plt:mg mlg:mg mlt:mt khk:mn mon:mn mri:mi msa:ms zsm:ms mya:my nob:nb nor:no nno:nn npi:ne nep:ne nld:nl nya:ny ory:or ori:or pan:pa pol:pl por:pt pbt:ps pus:ps ron:ro run:rn rus:ru san:sa sin:si slk:sk slv:sl smo:sm sna:sn snd:sd som:so sot:st spa:es alb:sq als:sq srp:sr swe:sv swh:sw swa:sw tam:ta tat:tt tel:te tgk:tg tgl:tl tha:th tir:ti ton:to tur:tr tuk:tk twi:tw uig:ug ukr:uk urd:ur uzn:uz uzb:uz vie:vi wol:wo xho:xh ydd:yi yor:yo zul:zu nav:nv orm:om gaz:om'
ISO=dict(p.split(':') for p in ISO.split())
code=lambda l:ISO.get(l,l)
def key(s): return ''.join('σ' if c=='ς' else str(unicodedata.decimal(c)) if unicodedata.decimal(c,None) is not None else c for c in unicodedata.normalize('NFC',unicodedata.normalize('NFKC',s).lower()) if c.isalnum() or unicodedata.category(c) in('Mn','Mc'))
def text(o):
    r=[]
    for ch in o['chapters']:
        for it in ch['chapter']['content']:
            if it.get('type')=='verse': r.append(' '.join(p if isinstance(p,str) else p.get('text','') for p in it['content']))
    return ' '.join(r)
NOSP=re.compile('[\u0e00-\u0eff\u1000-\u109f\u1780-\u17ff\u3040-\u30ff\u3400-\u9fff]')
WORD=re.compile(r"[^\W\d_]+(?:[\u0300-\u036f\u0591-\u05c7\u064b-\u0670\u0900-\u0dff\u200c\u200d'’]*[^\W\d_]*)*")
EL='και το του να η ο οι την της τον που με θα τα είναι σε στο από για τους στη στην αυτός δεν μου σου ότι στον αλλά όταν αυτό είπε ένας κάθε όπως ήταν μας σας αν κύριος θεός έχει τότε μέσα όλα πάνω γιατί λέει στους στις τις των ένα μια αυτή αυτοί εσείς εγώ έτσι όλοι τη'
def expand(p,limit=300):
    'All ways a pattern of the reference parser can be written (repeats at most once).'
    import re._parser as rp, re._constants as rc
    def seq(t):
        out=['']
        for op,a in t:
            out=[x+y for x in out for y in one(op,a)][:limit]
        return out
    def one(op,a):
        if op is rc.LITERAL: return [chr(a)]
        if op is rc.IN:
            r=[]
            for o,v in a:
                if o is rc.LITERAL: r.append(chr(v))
                elif o is rc.RANGE: r+=[chr(c) for c in range(v[0],min(v[1],v[0]+9)+1)]
                elif o is rc.CATEGORY: r.append(' ')
            return r[:12] or ['']
        if op is rc.BRANCH: return [y for b in a[1] for y in seq(b)]
        if op is rc.SUBPATTERN: return seq(a[3])
        if op in(rc.MAX_REPEAT,rc.MIN_REPEAT): return ([''] if a[0]==0 else [])+seq(a[2])
        return ['']
    return seq(rp.parse(p))
def bcv():
    'language, book, name'
    for f in sorted(glob.glob(B+'/bcv/package/esm/lang/*.js')):
        l=os.path.basename(f)[:-3]
        if l in('full','ascii'): continue
        s=open(f,encoding='utf8').read(); s=s[s.find('this.all_books'):]
        for m in re.finditer(r'osis: \["(\w+)"\],.{0,120}?regexp: /(.+?)/g?i?u?\n',s,re.S):
            b=OSIS.get(m[1]); p=m[2]
            if not b: continue
            i=p.find('((?:'); j=p.rfind(')(?:(?=')
            if i<0 or j<0: continue
            try: yield from((l,b,n) for n in expand(p[i+1:j]))
            except re.error: pass
def curated():
    for r in open(HERE+'/names_curated.txt',encoding='utf8'):
        l,n=r.rstrip('\n').split('\t'); yield l,dict(zip(IDS,n.split(',')))
def count(s):
    c=collections.Counter(re.findall(r"[^\W\d_](?:[^\W\d_]|[\u0300-\u036f])*",unicodedata.normalize('NFC',s.lower())))
    return [w for w,_ in c.most_common(70)]
def words(i):
    d=json.load(open(f'{B}/full/{i}.json')); s=''
    for b in d['books']:
        if b['id'] in('GEN','PSA','ISA','MAT','LUK','JHN','ACT','ROM','MRK','HEB'): s+=' '+text(b)
    if len(s)<20000: s=' '.join(text(b) for b in d['books'])
    s=unicodedata.normalize('NFC',s.lower())
    if len(NOSP.findall(s))>len(s)*.3:
        cjk=len(re.findall('[\u3040-\u30ff\u3400-\u9fff]',s))>len(s)*.3
        c=collections.Counter(x for x in (s if cjk else [s[k:k+2] for k in range(len(s)-1)]) if NOSP.match(x[0]) and all(NOSP.match(y) for y in x)); n=150
    else: c=collections.Counter(w for w in re.findall(r"[^\W\d_](?:[^\W\d_]|[\u0300-\u036f\u0483-\u0487\u0591-\u05c7\u064b-\u0670\u06d6-\u06ed\u0900-\u0dff\u0730-\u074a\u200c\u200d])*",s)); n=70
    return i,[w for w,_ in c.most_common(n)],len(s)
if __name__=='__main__':
    names=collections.defaultdict(lambda:collections.defaultdict(collections.Counter)); disp=collections.defaultdict(dict)
    for f in sorted(glob.glob(B+'/books/*.json')):
        i=f.split('/')[-1][:-5]; l=code(ts[i]['language'])
        for b in json.load(open(f))['books']:
            for k in('name','commonName','shortName','title'):
                q=key(b.get(k) or '')
                if 1<len(q)<=60 and not q.isdigit(): names[q][b['id']][l]+=1
            n=(b.get('commonName') or b.get('name') or '').strip()
            if 0<len(n)<50 and b['id'] not in disp[l] : disp[l][b['id']]=n
    for l,b,n in bcv():
        q=key(n)
        if 1<len(q)<=60 and not q.isdigit() and not(len(q)==2 and q.isascii()): names[q][b][l]+=2
    for l,d in curated():
        disp[l]={**disp.get(l,{}),**d}
        for b,n in d.items(): names[key(n)][b][l]+=4
    lines=[]; by=collections.defaultdict(list); amb=[]
    for q,v in names.items():
        # a language has a name for one book only: the one most of its Bibles call so (some count the books of Kings from Samuel on)
        for l in {l for c in v.values() for l in c}:
            best=max(c[l] for c in v.values())
            for c in v.values():
                if l in c and c[l]<best: del c[l]
        v={b:c for b,c in v.items() if c}
        o=sorted(v.items(),key=lambda x:-len(x[1])); top=o[0]
        if len(o)==1: by[top[0]].append(q)
        else: amb.append(q+'\t'+'\t'.join(a+':'+(','.join(sorted(b)) if n else '*') for n,(a,b) in enumerate(o)))
    for b,qs in sorted(by.items()): lines.append('='+b+'\t'+'|'.join(sorted(qs)))
    lines+=['?'+a for a in sorted(amb)]
    major=set(ISO.values())
    for l,d in sorted(disp.items()): lines.append('@'+l+'\t'+'|'.join(k+':'+v.replace('|','/') for k,v in d.items()))
    gz=lambda n,s: open(OUT+n,'wb').write(gzip.compress(s.encode(),9,mtime=0))
    print('names',gz('bible_names.tsv.gz','\n'.join(lines)),len(names),len(amb),len(disp))
    best={}
    for i,t in ts.items():
        l=code(t['language']); s=t.get('script') or ''
        # one text per language and script
        best.setdefault(l,[]).append((min(t['totalNumberOfVerses'],31000),i))
    pick=[]
    for l,v in best.items(): pick+=[(l,i) for _,i in sorted(v,reverse=True)[:3 if l in major else 1]]
    with cf.ProcessPoolExecutor(4) as ex: res=dict((i,w) for i,w,n in ex.map(words,[i for _,i in pick],chunksize=8) if n>3000)
    out=[]; seen=collections.defaultdict(set)
    for l,i in pick:
        w=res.get(i)
        if not w: continue
        sc=lambda w: unicodedata.name(next((c for c in w if c.isalpha()),'a'),'?').split()[0]
        k=collections.Counter(map(sc,w)).most_common(1)[0][0]
        if k in seen[l] and not k.startswith('CJK'): continue
        seen[l].add(k); out.append(l+'\t'+' '.join(w))
    have={o.split('\t')[0] for o in out}
    for l,f in {'bg':'BUL__V','af':'AFR','sq':'ALB__Albanian_V','eu':'BAQ','lv':'LAV','el':None}.items():
        if l in have or not f: continue
        s=open(glob.glob(f'{B}/zefxml/{f}*')[0],encoding='utf8',errors='ignore').read(); out.append(l+'\t'+' '.join(count(re.sub('<[^>]+>',' ',s)))); have.add(l)
    # (the Greek of today: the words of the old one are another language)
    for l,w in json.load(open(B+'/stopwords-iso.json')).items():
        if l=='el': w=EL.split()   # the list mixes in the old language
        w=[x for x in w if len(x)>1 and (x.isalpha() or "'" in x)]
        if l not in have and l!='no' and w: out.append(l+'\t'+' '.join(sorted(w,key=len)[:90]))
    print('words',gz('bible_words.tsv.gz','\n'.join(out)),len(out))
    for o in out:
        if o.split('\t')[0] in('de','he','ru','bg','af','el','sl'): print(o[:160])
