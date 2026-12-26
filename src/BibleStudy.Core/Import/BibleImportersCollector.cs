using System.Text;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Import;

/// <summary>What every reader of Bible files hands its verses to: one place that puts them together, cleans them and keeps account of what happened.</summary>
public static partial class BibleImporters
{
    /// <summary>Marks inside the raw text of a verse while it is read (private-use characters, taken out of the source before): a word with its Strong's numbers,
    /// a new line of poetry (a digit follows: how far it is set in), and the place where something was left out.</summary>
    const char WordOpen = '\uE004', WordMid = '\uE005', WordClose = '\uE006', LineMark = '\uE007', Anchor = '\uE008', ChapterMark = '\uE009';

    /// <summary>A short name of whole words: "Luther kaputt" is "Luther".</summary>
    static string ShortOf(string name)
    {
        if (name.Length <= 12) return name;
        var at = name.LastIndexOf(' ', 12) is >= 4 and var word ? word : char.IsHighSurrogate(name[11]) ? 11 : 12;
        return name[..at].TrimEnd(' ', ',', '-', '–', '(');
    }

    /// <summary>
    /// Collects verse text in the order it appears; text of one verse may arrive in pieces. Two ways to use it: <see cref="Add"/> for a piece of a verse whose place is
    /// known (pieces are joined with a space), or <see cref="Begin"/> and then the text as it comes, for formats that mark where a verse starts.
    /// </summary>
    sealed partial class Collector
    {
        readonly record struct Key(string Book, int Chapter, int Verse);

        readonly Dictionary<Key, List<StringBuilder>> _by = [];
        readonly Dictionary<Key, int> _ends = [];
        readonly List<Key> _order = [];
        readonly List<(string Book, int Chapter, int Verse, string Text)> _headings = [];
        readonly Dictionary<string, string> _titles = [];
        readonly List<(string Book, int Chapter, int Verse, string Letter, string Text)> _notes = [];
        Key? _now;
        (string Of, string As)? _again; int _twice;
        StringBuilder? _text;   // of the open verse
        int _word = -1;         // where the open word began in it
        static int NoteNumbers;

        public ImportLog Log { get; } = new();

        /// <summary>True while a verse is open (after <see cref="Begin"/>).</summary>
        public bool IsOpen => _text is not null;
        public int Count => _order.Count;

        /// <summary>The name of a book as the file writes it.</summary>
        public void Title(string book, string? name)
        {
            name = Whitespace().Replace(TextRepair.Clean(name ?? ""), " ").Trim();
            if (name.Length is 0 or > 60 || !name.Any(TextRepair.IsLetter) || name == book || name.Contains('?')) return;
            _titles.TryAdd(book, name);
        }

        /// <summary>A heading of the translation that stands in front of this verse.</summary>
        public void Heading(string book, int chapter, int verse, string text)
        {
            text = Whitespace().Replace(TextRepair.Clean(Unmarked(text)), " ").Trim();
            if (text.Length > 0 && chapter >= 1 && verse >= 1) _headings.Add((book, chapter, verse, text));
        }

        /// <summary>A verse begins; what comes through <see cref="Text"/> belongs to it. <paramref name="end"/>: the last verse when the Bible puts several together ("1-3").</summary>
        /// <param name="row">Each call is a verse of its own (a row of a table): the same place twice is a repetition, not the next piece.</param>
        public void Begin(string book, int chapter, int verse, int end = 0, bool row = false)
        {
            End();
            // the file gives two books the same name ("1 Thessalonians" twice), or a name was taken for the wrong book: the count begins anew
            if (_again is { } again && again.Of == book)
            {
                // … and once more (all three letters of John are called "John")
                if ((chapter, verse) == (1, 1) && _now is { } l && l.Book == again.As && (l.Chapter > 1 || l.Verse > 5)) _again = again = (book, Unknown(book + "\u0001" + ++_twice));
                book = again.As;
            }
            else
            {
                _again = null;
                if ((chapter, verse) == (1, 1) && _now is { } n && _by.ContainsKey(new Key(book, 1, 1)) && (n.Book != book || n.Chapter > 1 && _by.ContainsKey(new Key(book, 2, 1)) || n.Verse > 9 && Array.IndexOf(OneChapter, book) >= 0))
                {
                    var other = Unknown(book + "\u0001" + ++_twice); _again = (book, other); book = other;
                }
            }
            if (verse < 1 || chapter < 1 || !(BookData.IsBook(book) || book.StartsWith('?'))) { if (chapter > 0 && verse != 0) Log.Add(ImportLog.Kind.BadNumber, $"{book} {chapter}:{verse}"); return; }
            var key = new Key(book, chapter, verse);
            if (!_by.TryGetValue(key, out var parts)) { _by[key] = parts = []; _order.Add(key); }
            if (parts.Count == 0 || row || _now != key) parts.Add(new StringBuilder());
            else if (parts[^1].Length > 0) parts[^1].Append(' ');
            _text = parts[^1];
            _now = key;
            if (end > verse && end < verse + 60) _ends[key] = Math.Max(end, _ends.GetValueOrDefault(key));
        }

        public void End() { _text = null; _word = -1; }

        /// <summary>Text of the open verse exactly as the file has it (spaces count).</summary>
        public void Text(string text) => _text?.Append(Unmarked(text));

        /// <summary>A break that separates words: a new line, a new paragraph.</summary>
        public void Gap() => _text?.Append(' ');

        /// <summary>A new line of poetry (1, or 2 and more for one set further in).</summary>
        public void Line(int level) => _text?.Append(' ').Append(LineMark).Append((char)('0' + Math.Clamp(level, 1, 4)));

        public void Jesus(bool on) => _text?.Append(on ? JesusOpen : JesusClose);

        /// <summary>Something that is no text of the verse stood here (a reference): the spaces around it are put right.</summary>
        public void LeftOut() => _text?.Append(Anchor);

        public void Word(string word, IReadOnlyCollection<string> strongs)
        {
            if (_text is null) return;
            word = Unmarked(word);
            if (strongs.Count == 0 || word.Trim().Length == 0) { _text.Append(word); return; }
            var start = word.Length - word.TrimStart().Length; var end = word.TrimEnd().Length;
            _text.Append(word, 0, start).Append(WordOpen).Append(word, start, end - start).Append(WordMid).AppendJoin(' ', strongs).Append(WordClose).Append(word, end, word.Length - end);
        }

        /// <summary>A word begins whose numbers come with <see cref="CloseWord"/>.</summary>
        public void OpenWord() { if (_text is null) return; if (_word >= 0) _text.Remove(_word, 1); _word = _text.Length; _text.Append(WordOpen); }

        /// <summary>The numbers of the word that <see cref="OpenWord"/> began, or, without one, of the last word written ("beginning&lt;WH7225&gt;").</summary>
        public void CloseWord(IReadOnlyCollection<string> strongs)
        {
            if (_text is null) return;
            if (_word >= 0)
            {
                if (strongs.Count == 0) _text.Remove(_word, 1); else _text.Append(WordMid).AppendJoin(' ', strongs).Append(WordClose);
                _word = -1;
                return;
            }
            if (strongs.Count == 0) return;
            var end = _text.Length;
            while (end > 0 && _text[end - 1] == ' ') end--;
            if (end == 0) return;
            if (_text[end - 1] == WordClose) { _text.Insert(end - 1, " " + string.Join(' ', strongs)); return; }
            while (end > 0 && (char.IsPunctuation(_text[end - 1]) || _text[end - 1] is ' ')) end--;
            var start = end;
            while (start > 0 && !char.IsWhiteSpace(_text[start - 1]) && _text[start - 1] is < '\uE000' or > '\uE00F') start--;
            if (start == end) return;
            _text.Insert(end, WordMid + string.Join(' ', strongs) + WordClose).Insert(start, WordOpen);
        }

        /// <summary>The books and chapters found so far.</summary>
        public HashSet<(string Book, int Chapter)> Chapters() => [.. _order.Select(k => (k.Book, k.Chapter))];

        /// <summary>Takes over what another reader found in another file of the same Bible.</summary>
        public void Take(Collector o)
        {
            foreach (var k in o._order) { if (_by.TryGetValue(k, out var parts)) parts.AddRange(o._by[k]); else { _by[k] = o._by[k]; _order.Add(k); } }
            foreach (var (k, e) in o._ends) _ends.TryAdd(k, e);
            // the letters of the notes count on, so that two files never use the same one in a verse
            _headings.AddRange(o._headings); _notes.AddRange(o._notes);
            foreach (var (k, t) in o._titles) _titles.TryAdd(k, t);
            Log.Take(o.Log);
        }

        /// <summary>A footnote at this place of the open verse.</summary>
        public void Note(string text)
        {
            if (_text is null || _now is not { } at) return;
            var letter = NextLetter();
            var before = _notes.Count;
            Note(at.Book, at.Chapter, at.Verse, letter, text);
            if (_notes.Count > before) _text.Append(PdfBibleLayout.NoteOpen).Append(letter).Append(PdfBibleLayout.NoteClose); else _text.Append(Anchor);
        }

        /// <summary>
        /// The stand-in for a book that could not be told ("?79"): its verses are kept, and at the end the number of verses in its chapters says which book it is
        /// (<see cref="BookShape"/>). A second book under a number that was there before gets one too.
        /// </summary>
        public static string Unknown(string said) => "?" + (said.Trim().Length == 0 ? "?" : said.Trim());

        /// <summary>"John" for the third and fourth time: the letters of John, "Samuel" twice: the second book of Samuel.</summary>
        static string? Sibling(string stand, IReadOnlyList<int> shape, HashSet<string> there)
        {
            if (stand[0] != '?' || stand.IndexOf('\u0001') is not (> 0 and var bar)) return null;
            var said = stand[1..bar]; if (!BookData.IsBook(said)) said = BookFromName(said) ?? BookNames.Find(said) ?? said;
            var family = said == "JHN" ? "JN" : said.Length == 3 && char.IsAsciiDigit(said[0]) ? said[1..] : null;
            return family is null ? null : Enumerable.Range(1, 4).Select(n => n + family).Where(b => BookData.IsBook(b) && !there.Contains(b)).Select(b => (Book: b, Fit: BookShape.Fit(b, shape))).Where(b => b.Fit > 0.35).OrderByDescending(b => b.Fit).Select(b => b.Book).FirstOrDefault();
        }

        /// <summary>
        /// A book whose name was not seen follows another one, and its chapters were counted on (Philippians 5 … 8 are Colossians): they become a book of their own when
        /// no Bible has that many chapters in the first and they have the shape of one that is missing.
        /// </summary>
        void PartRunTogether()
        {
            var there = _order.Select(k => k.Book).ToHashSet();
            foreach (var g in _order.GroupBy(k => k.Book).ToList())
            {
                var most = BookShape.Chapters(g.Key).Most;
                if (most == 0 || g.Max(k => k.Chapter) <= most) continue;
                var rest = g.Where(k => k.Chapter > most).ToList();
                var last = rest.GroupBy(k => k.Chapter - most).ToDictionary(c => c.Key, c => c.Max(k => k.Verse));
                if (last.Keys.Max() > 200 || BookShape.Find([.. Enumerable.Range(1, last.Keys.Max()).Select(c => last.GetValueOrDefault(c))], b => !there.Contains(b)) is not { } id) continue;
                there.Add(id); Log.Add(ImportLog.Kind.BookFound, $"{g.Key} {most + 1}", id, count: 1);
                Key Moved(Key k) => k.Book == g.Key && k.Chapter > most ? new Key(id, k.Chapter - most, k.Verse) : k;
                foreach (var k in rest) { _by[Moved(k)] = _by[k]; _by.Remove(k); if (_ends.Remove(k, out var end)) _ends[Moved(k)] = end; }
                for (var i = 0; i < _order.Count; i++) _order[i] = Moved(_order[i]);
                for (var i = 0; i < _headings.Count; i++) if (_headings[i] is var h && h.Book == g.Key && h.Chapter > most) _headings[i] = h with { Book = id, Chapter = h.Chapter - most };
                for (var i = 0; i < _notes.Count; i++) if (_notes[i] is var n && n.Book == g.Key && n.Chapter > most) _notes[i] = n with { Book = id, Chapter = n.Chapter - most };
            }
        }

        void NameUnknownBooks()
        {
            static List<int> Shape(IEnumerable<Key> keys)
            {
                var last = keys.GroupBy(k => k.Chapter).ToDictionary(c => c.Key, c => c.Max(k => k.Verse));
                return [.. Enumerable.Range(1, Math.Min(200, last.Keys.Max())).Select(c => last.GetValueOrDefault(c))];
            }
            PartRunTogether();
            var books = _order.GroupBy(k => k.Book).Select(g => (Book: g.Key, Verses: g.Count(), Shape: Shape(g))).ToList();
            // a book under a wrong number: it has nothing of the book it says it is, and everything of another one
            bool Strange(string book, List<int> shape, double least) => book[0] != '?' && BookShape.Fit(book, shape) < least && BookShape.FitOfPart(book, shape) < 0.5;
            var wrong = books.Where(b => b.Shape.Count >= 4 && Strange(b.Book, b.Shape, 0.35) && BookShape.Find(b.Shape, _ => true, 0.9) is { } other && other != b.Book).Select(b => b.Book).ToHashSet();
            // a book without a place has the shape of one that is there and has another shape: that one took its place
            foreach (var u in books.Where(b => b.Book[0] == '?'))
                if (BookShape.Find(u.Shape, _ => true, 0.9) is { } owner && books.FirstOrDefault(b => b.Book == owner) is { Book: not null } taker && Strange(owner, taker.Shape, 0.6)) wrong.Add(owner);
            // when the books are mixed up, short ones are too
            if (wrong.Count > 0) wrong.UnionWith(books.Where(b => Strange(b.Book, b.Shape, b.Shape.Count == 1 ? 0.6 : 0.35)).Select(b => b.Book));
            var strange = books.Where(b => b.Book[0] == '?' || wrong.Contains(b.Book)).ToList();
            if (strange.Count == 0) return;
            var there = books.Select(b => b.Book).Where(b => b[0] != '?' && !wrong.Contains(b)).ToHashSet();
            var names = new Dictionary<string, string?>();
            foreach (var g in strange.OrderByDescending(g => g.Verses))
            {
                var named = wrong.Contains(g.Book);
                var id = Sibling(g.Book, g.Shape, there) ?? BookShape.Find(g.Shape, b => !there.Contains(b) && (!named || BookData.UsfmIds.Contains(b) || !BookData.UsfmIds.Contains(g.Book)), shortToo: named);
                if (id is null && named && there.Add(g.Book)) continue;   // it stays what it says
                // the same book once more after all
                if (id is null && g.Book[0] == '?' && g.Book.IndexOf('\u0001') is > 0 and var bar && BookData.IsBook(g.Book[1..bar])) { names[g.Book] = g.Book[1..bar]; continue; }
                names[g.Book] = id;
                var said = g.Book.TrimStart('?').Split('\u0001')[0];
                if (id is null) Log.Add(ImportLog.Kind.UnknownBook, said, count: g.Verses);
                else { there.Add(id); Log.Add(ImportLog.Kind.BookFound, said, id, count: 1); }
            }
            var old = (By: new Dictionary<Key, List<StringBuilder>>(_by), Ends: new Dictionary<Key, int>(_ends), Order: _order.ToList());
            _by.Clear(); _ends.Clear(); _order.Clear();
            foreach (var k in old.Order)
            {
                var n = k;
                if (names.TryGetValue(k.Book, out var id)) { if (id is null) continue; n = k with { Book = id }; }
                if (_by.TryAdd(n, old.By[k])) _order.Add(n); else _by[n].AddRange(old.By[k]);
                if (old.Ends.TryGetValue(k, out var end)) _ends[n] = end;
            }
            for (var i = _headings.Count - 1; i >= 0; i--) if (names.TryGetValue(_headings[i].Book, out var id)) { if (id is not null) _headings[i] = _headings[i] with { Book = id }; else _headings.RemoveAt(i); }
            for (var i = _notes.Count - 1; i >= 0; i--) if (names.TryGetValue(_notes[i].Book, out var id)) { if (id is not null) _notes[i] = _notes[i] with { Book = id }; else _notes.RemoveAt(i); }
            var titles = names.Where(n => _titles.ContainsKey(n.Key)).Select(n => (n.Key, n.Value, Title: _titles[n.Key])).ToList();
            foreach (var t in titles) _titles.Remove(t.Key);
            foreach (var t in titles) if (t.Value is not null) _titles.TryAdd(t.Value, t.Title);
        }

        /// <summary>A letter for a footnote that no other one has.</summary>
        public string NextLetter() => "#" + Interlocked.Increment(ref NoteNumbers);

        static string Unmarked(string s) => s.AsSpan().IndexOfAnyInRange('\uE000', '\uE00F') < 0 ? s : MarkChars().Replace(s, "");

        /// <summary>A piece of a verse (it may hold the marks of the words of Jesus and of footnotes); a further piece of the same verse follows with a space.</summary>
        public void Add(string book, int chapter, int verse, string text, bool row = false, int end = 0)
        {
            text = Whitespace().Replace(text, " ").Trim();
            if (text.Length == 0 && !row) return;
            Begin(book, chapter, verse, end, row);
            if (_text is null) return;
            // a text without spaces between its words goes on without one in the next line
            if (_text.Length > 1 && _text[^1] == ' ' && text.Length > 0 && LanguageGuess.IsUnspaced(_text[^2]) && LanguageGuess.IsUnspaced(text[0])) _text.Length--;
            _text.Append(text);
            End();
        }

        /// <summary>A footnote of the print; its letter marks the place in the verse (see <see cref="PdfBibleLayout.NoteOpen"/>).</summary>
        public void Note(string book, int chapter, int verse, string letter, string text)
        {
            text = Whitespace().Replace(TextRepair.Clean(Unmarked(text)), " ").Trim();
            text = Regex.Replace(text, @"\b([HG]) (ERR|OTT)", "$1$2");   // "H ERR" in small capitals
            // a word of the note hyphenated at the end of its line ("Gefangen- schaft") is one word again; "Brand- oder Sündopfer" keeps its dash
            text = Regex.Replace(text, @"(\p{L})- (\p{Ll}+)", m => m.Groups[2].Value is "und" or "oder" or "bzw" or "sowie" ? m.Value : m.Groups[1].Value + m.Groups[2].Value);
            if (text.Length > 0 && chapter >= 1 && verse >= 1) _notes.Add((book, chapter, verse, letter, text));
        }

        /// <summary>
        /// Codes of USFM left over in a file of another format, because the program that wrote it did not know them: the beginning of the next book ("\id MRK …") and
        /// headings go, a verse that became text ("\v 19 …") is one again.
        /// </summary>
        void WithoutUsfm(Dictionary<Key, string> raw)
        {
            foreach (var k in _order.ToList())
            {
                var text = raw[k];
                if (!text.Contains('\\') || !UsfmLeftover().IsMatch(text)) continue;
                if (UsfmId().Match(text) is { Success: true } id) text = text[..id.Index];
                text = UsfmHeading().Replace(text, " ");
                var at = k; var pieces = new List<(Key Key, string Text)>(); var from = 0;
                foreach (Match v in UsfmLeftVerse().Matches(text))
                {
                    var n = k with { Verse = Num(v.Groups[1].Value) };
                    if (n.Verse <= at.Verse || n.Verse > at.Verse + 3 || raw.TryGetValue(n, out var there) && there.Trim().Length > 0) continue;
                    pieces.Add((at, text[from..v.Index])); at = n; from = v.Index + v.Length;
                }
                pieces.Add((at, text[from..]));
                foreach (var (key, piece) in pieces)
                {
                    raw[key] = UsfmLeftover().Replace(piece, m => m.Value[^1] == '*' ? "" : " ");
                    if (key != k && !_order.Contains(key)) _order.Insert(_order.IndexOf(k) + key.Verse - k.Verse, key);
                }
                Log.Add(ImportLog.Kind.CodesRemoved, "", k.Book, k.Chapter, k.Verse);
            }
        }

        public ParsedBible Done(string name, string languageCode, string? shortName = null, string? declared = null, int least = 10)
        {
            NameUnknownBooks();
            if (_order.Count < least) throw new InvalidDataException(L("In der Datei wurden kaum Verse gefunden. Ist es wirklich eine Bibelübersetzung in diesem Format?"));
            var raw = new Dictionary<Key, string>(_order.Count);
            foreach (var k in _order) raw[k] = Joined(k);
            WithoutUsfm(raw);
            RestoreWords(raw);
            WithoutOwnNumbers(raw);
            var spaced = TextRepair.SpacedSigns(raw.Values);
            var footnotes = new List<(string Book, int Chapter, Footnote Note)>();
            var counter = new Dictionary<(string, int), int>();
            var open = _notes.GroupBy(n => new Key(n.Book, n.Chapter, n.Verse)).ToDictionary(g => g.Key, g => g.ToList());
            int AddNote(Key k, string text)
            {
                var id = counter.GetValueOrDefault((k.Book, k.Chapter)); counter[(k.Book, k.Chapter)] = id + 1;
                footnotes.Add((k.Book, k.Chapter, new Footnote(id, k.Verse, text)));
                return id;
            }
            // red-letter text may go on over several verses (a speech in OSIS, a red span over a paragraph), but not into the next chapter
            var jesus = false;
            (string, int)? chapterOf = null;
            var verses = new List<ParsedVerse>(_order.Count);
            var fixedSpaces = 0;
            foreach (var k in _order)
            {
                if (chapterOf != (k.Book, k.Chapter)) { jesus = false; chapterOf = (k.Book, k.Chapter); }
                var text = raw[k];
                // a note between a word and its comma: the space before it belonged to the note
                if (text.IndexOfAny([PdfBibleLayout.NoteOpen, Anchor]) >= 0)
                    text = SpaceAtNote().Replace(text, m => spaced.Contains(m.Groups[2].Value[0]) ? m.Value : m.Groups[1].Value + m.Groups[2].Value).Replace(Anchor.ToString(), "");
                text = TextRepair.JoinSigns(Whitespace().Replace(text, " "), spaced, ref fixedSpaces).Trim();
                open.TryGetValue(k, out var mine);
                List<Segment> segments;
                if (mine is null && !jesus && text.AsSpan().IndexOfAnyInRange('\uE000', '\uE00F') < 0) segments = text.Length > 0 ? [new Segment(text)] : [];
                else
                {
                    // the text with a footnote where its letter stands; a letter without its note (none printed at the page foot) is left out
                    segments = MarkedSegments(text, ref jesus, letter =>
                    {
                        var at = mine?.FindIndex(n => n.Letter == letter) ?? -1;
                        if (at < 0) return null;
                        var found = mine![at]; mine.RemoveAt(at);
                        return AddNote(k, found.Text);
                    });
                    // a note whose letter is not in the verse comes at its end
                    if (mine is not null) foreach (var n in mine) segments.Add(new Segment("", NoteId: AddNote(k, n.Text)));
                }
                // a verse the file names but leaves empty is no verse: the check afterwards says that it is missing
                if (segments.Count > 0) verses.Add(new ParsedVerse(k.Book, k.Chapter, k.Verse, segments, _ends.GetValueOrDefault(k)));
            }
            Log.Add(ImportLog.Kind.SpacesFixed, count: fixedSpaces);
            if (verses.Count < least) throw new InvalidDataException(L("In der Datei wurden kaum Verse gefunden. Ist es wirklich eine Bibelübersetzung in diesem Format?"));
            name = Regex.Replace(Whitespace().Replace(TextRepair.Clean(name), " ").Trim(), @"^\w+=\s*", "");
            var language = Language(verses, declared);
            ForeignTitles(language);
            shortName = Whitespace().Replace(TextRepair.Clean(shortName ?? ""), " ").Trim();
            if (name.Length == 0) name = L("Bibel");
            if (shortName.Length is 0 or > 16) shortName = ShortOf(name);
            return new ParsedBible(name, shortName, languageCode, verses, footnotes, _headings.Count > 0 ? _headings : null)
            {
                Log = Log, DetectedLanguage = language, BookNames = _titles.Count > 0 ? new Dictionary<string, string>(_titles) : null,
            };
        }

        /// <summary>The pieces of a verse that stands in the file more than once: the same text counts once, different texts are kept both.</summary>
        string Joined(Key k)
        {
            var parts = _by[k];
            string Clean(StringBuilder sb) => TextRepair.Clean(sb.ToString(), Log, true, k.Book, k.Chapter, k.Verse);
            if (parts.Count == 1) return Clean(parts[0]);
            var texts = new List<string>(); var seen = new List<string>();
            foreach (var p in parts)
            {
                var t = Clean(p); var bare = Whitespace().Replace(NoteOrMark().Replace(t, ""), " ").Trim();
                if (bare.Length == 0 || seen.Contains(bare)) continue;
                texts.Add(t); seen.Add(bare);
            }
            if (texts.Count > 1) Log.Add(ImportLog.Kind.RepeatedVerse, string.Join("  |  ", seen.Select(s => s.Length > 60 ? s[..60] + "…" : s)), k.Book, k.Chapter, k.Verse);
            return string.Join(" ", texts);
        }

        /// <summary>
        /// A letter that was already lost in the file stands there as "\uFFFD" ("G\uFFFDtt"). Where the same Bible has exactly that word whole elsewhere, the letter comes back;
        /// what stays is counted, and the check names the verses.
        /// </summary>
        void RestoreWords(Dictionary<Key, string> raw)
        {
            var broken = raw.Where(r => r.Value.Contains('\uFFFD')).Select(r => r.Key).ToList();
            if (broken.Count == 0) return;
            var words = new Dictionary<int, Dictionary<string, int>>();
            foreach (var t in raw.Values)
                foreach (Match m in WordOrBroken().Matches(t))
                {
                    if (m.Value.Contains('\uFFFD')) continue;
                    if (!words.TryGetValue(m.Length, out var d)) words[m.Length] = d = [];
                    d[m.Value] = d.GetValueOrDefault(m.Value) + 1;
                }
            foreach (var k in broken)
            {
                var t = WordOrBroken().Replace(raw[k], m =>
                {
                    var w = m.Value;
                    if (!w.Contains('\uFFFD') || w.Count(c => c != '\uFFFD') < 2 || !words.TryGetValue(w.Length, out var same)) return w;
                    var fit = same.Where(x => { for (var i = 0; i < w.Length; i++) if (w[i] != '\uFFFD' && w[i] != x.Key[i]) return false; else if (w[i] == '\uFFFD' && x.Key[i] < 128) return false; return true; })
                        .OrderByDescending(x => x.Value).Take(2).ToList();
                    if (fit.Count == 0 || fit[0].Value < 2 || fit.Count > 1 && fit[0].Value < fit[1].Value * 8) return w;
                    Log.Add(ImportLog.Kind.WordsRestored, w + " → " + fit[0].Key, k.Book, k.Chapter, k.Verse);
                    return fit[0].Key;
                });
                raw[k] = t;
                var at = t.IndexOf('\uFFFD');
                if (at >= 0) Log.Add(ImportLog.Kind.BadCharacters, t.Substring(Math.Max(0, at - 25), Math.Min(t.Length - Math.Max(0, at - 25), 60)), k.Book, k.Chapter, k.Verse, t.Count(c => c == '\uFFFD'));
            }
        }

        /// <summary>Many programs write German or English book names into every Bible; a Bible in another language is better off with the names of its own.</summary>
        void ForeignTitles(string? language)
        {
            if (language is null or "de" or "en" || _titles.Count == 0) return;
            var foreign = _titles.Count(t => BookNames.Find(t.Value, "de") == t.Key && BookNames.In("de", t.Key) == t.Value || BookNames.Find(t.Value, "en") == t.Key && BookNames.In("en", t.Key) == t.Value
                || BookData.NameOf(t.Key, "de") == t.Value || BookData.NameOf(t.Key, "en") == t.Value);
            if (foreign > _titles.Count / 2) _titles.Clear();
        }

        /// <summary>Some files write the number of each verse into its text as well ("1 In the beginning", "א בראשית"): the app shows it already.</summary>
        void WithoutOwnNumbers(Dictionary<Key, string> raw)
        {
            static int Length(Key k, string t)
            {
                var m = OwnNumber().Match(t);
                if (!m.Success) return 0;
                var said = m.Groups[1].Success ? Num(m.Groups[1].Value) : HebrewNumber(m.Groups[2].Value);
                return said == k.Verse ? m.Length : 0;
            }
            var numbered = raw.Count(r => Length(r.Key, r.Value) > 0);
            if (raw.Count < 20 || numbered < raw.Count * 0.8) return;
            foreach (var k in _order) if (Length(k, raw[k]) is > 0 and var n) raw[k] = raw[k][n..];
            Log.Add(ImportLog.Kind.CodesRemoved, count: numbered);
        }

        /// <summary>The value of Hebrew letters used as a number ("יא" = 11, "קיט" = 119).</summary>
        static int HebrewNumber(string s)
        {
            const string Letters = "אבגדהוזחטיכלמנסעפצקרשת";
            var sum = 0;
            foreach (var c in s)
            {
                var i = Letters.IndexOf(c);
                if (i < 0) return 0;
                sum += i < 9 ? i + 1 : i < 18 ? (i - 8) * 10 : (i - 17) * 100;
            }
            return sum;
        }

        /// <summary>The language the text itself is in; what the file says counts when the text does not clearly speak against it.</summary>
        static string? Language(List<ParsedVerse> verses, string? declared)
        {
            var sb = new StringBuilder();
            var step = Math.Max(1, verses.Count / 700);
            for (var i = 0; i < verses.Count; i += step) { foreach (var s in verses[i].Segments) sb.Append(s.Text); sb.Append('\n'); }
            var ranked = LanguageGuess.Rank(sb.ToString(), 12);
            var said = LanguageGuess.Normalize(declared);
            if (ranked.Count == 0) return said;
            if (said is not null)
            {
                var own = ranked.FirstOrDefault(r => r.Code == said).Score;
                if (own >= ranked[0].Score * 0.75 || ranked[0].Score < 0.25) return said;
                // a language whose words are not known here: only a text that is clearly another language speaks against it
                if (!LanguageGuess.Knows(said) && ranked[0].Score < 0.42) return said;
            }
            return ranked[0].Score >= 0.2 && ranked[0].Score - (ranked.Count > 1 ? ranked[1].Score : 0) >= 0.015 ? ranked[0].Code
                : said ?? (LanguageGuess.OfScript(sb.ToString()) is { } usual && ranked.Take(3).Any(r => r.Code == usual) ? usual : null);
        }

        [GeneratedRegex(@"^\s*(?:[\[(]?(\d{1,3})[\]).:]*(?=\s|\p{L}|$)\s*|([א-ת]{1,4})[.:]?\s+)")] private static partial Regex OwnNumber();
        [GeneratedRegex(@"\\(?:id|ide|h|toc\d|mt\d?|ms\d?|s\d?|is\d?|ie|ip|r|d|sp|p|m|pi\d?|mi|nb|pc|pr|pmo|pm|q\d?|qs|qr|qc|qa|b|li\d?|cls|tr|t[ch]r?\d|v|c|rq|x|f|ft|fr|xo|xt|it|bd|bdit|em|sc|no|add|nd|qt|wj|tl|sls|k|w|pn)(?![a-zA-Z0-9])\*?[ \t]?")] private static partial Regex UsfmLeftover();
        [GeneratedRegex(@"\\id\s+[0-9A-Z]{3}\b")] private static partial Regex UsfmId();
        // up to the next code; "ic\is … \ie" is how one program wrote a heading
        [GeneratedRegex(@"(?:\bic)?\\(?:mt|ms|s|is|h|toc)\d?\s[^\\]*(?:\\ie(?![a-zA-Z]))?")] private static partial Regex UsfmHeading();
        [GeneratedRegex(@"\\v\s+(\d{1,3})\s+")] private static partial Regex UsfmLeftVerse();
        [GeneratedRegex(@"[\uE000-\uE00F]")] private static partial Regex MarkChars();
        [GeneratedRegex(@"\uE000[^\uE001]*\uE001|\uE005[^\uE006]*\uE006|\uE007.|[\uE000-\uE00F]")] private static partial Regex NoteOrMark();
        [GeneratedRegex(@"\s*((?:\uE000[^\uE001]*\uE001|\uE008)+)\s*([,.;:!?)\u201D\u00BB])(?!\2)")] private static partial Regex SpaceAtNote();
        [GeneratedRegex(@"[\p{L}\p{M}\uFFFD]+")] private static partial Regex WordOrBroken();
    }

    /// <summary>"Verse of the file is only one of a pair" helper: the numbers of a verse as files write them ("3", "3-5", "3a", "٣-٥").</summary>
    internal static (int From, int To) VerseNumbers(string? text)
    {
        if (text is null) return (0, 0);
        var m = VerseSpan().Match(text);
        if (!m.Success) return (0, 0);
        var from = Num(m.Groups[1].Value);
        var to = m.Groups[2].Success ? Num(m.Groups[2].Value) : 0;
        return (from, to > from ? to : 0);
    }

    [GeneratedRegex(@"^\s*(\d{1,3})\p{L}?(?:[\u200E\u200F]?\s*[-–—,/+][\u200E\u200F]?\s*(?:\d{1,3}[a-z]?\s*[,]\s*)*(\d{1,3})\p{L}?)?")] private static partial Regex VerseSpan();
}
