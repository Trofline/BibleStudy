using System.Text.Json;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.Core.Providers;

/// <summary>
/// Free Use Bible API (https://bible.helloao.org). Delivers license metadata per translation.
/// Responses are cached on disk so texts stay available offline.
/// Every await here leaves the caller's thread (ConfigureAwait(false)): reading and parsing the answers (a chapter, its cross references,
/// the list of translations) ran on the UI thread before, a good part of the start and of every chapter change. Nothing here touches the UI.
/// </summary>
public sealed class HelloAoProvider(HttpClient http, string cacheDir) : IBibleProvider
{
    const string Base = "https://bible.helloao.org";
    public string Name => "HelloAO Free Use Bible API";

    public async Task<IReadOnlyList<TranslationInfo>> GetTranslationsAsync(CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync(TranslationListPath, ct).ConfigureAwait(false);
        // The server does not give every translation a "license" block (a missing one used to break the whole list), and an
        // odd entry must not take the others down: everything optional, entries without an id are skipped.
        return doc.RootElement.GetProperty("translations").EnumerateArray().Where(t => t.ValueKind == JsonValueKind.Object && Str(t, "id") != "").Select(t =>
        {
            var hasLicense = t.TryGetProperty("license", out var l) && l.ValueKind == JsonValueKind.Object;
            var notice = Str(t, "licenseNotice");
            var lic = hasLicense
                ? new LicenseInfo(Str(l, "attribution"), Str(l, "commercialUse"), Str(l, "derivatives"),
                    l.TryGetProperty("copyleft", out var c) && c.ValueKind == JsonValueKind.True,
                    l.TryGetProperty("publicDomain", out var p) && p.ValueKind == JsonValueKind.True)
                : new LicenseInfo(notice != "" ? notice : "-", "-", "-", false, false);
            return new TranslationInfo(Str(t, "id"), Str(t, "name"), Str(t, "englishName"), Str(t, "shortName"),
                Str(t, "language"), Str(t, "languageEnglishName"), Str(t, "textDirection"),
                Str(t, "licenseUrl"), Str(t, "website"), lic, t.TryGetProperty("numberOfBooks", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0);
        }).ToList();
    }

    public async Task<IReadOnlyList<BookInfo>> GetBooksAsync(string translationId, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/{translationId}/books.json", ct).ConfigureAwait(false);
        return doc.RootElement.GetProperty("books").EnumerateArray().Select(b =>
            new BookInfo(Str(b, "id"), Str(b, "name"), Str(b, "commonName"), b.GetProperty("order").GetInt32(),
                b.GetProperty("numberOfChapters").GetInt32())).ToList();
    }

    public async Task<Chapter> GetChapterAsync(string translationId, string bookId, int chapter, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/{translationId}/{bookId}/{chapter}.json", ct).ConfigureAwait(false);
        var node = doc.RootElement.GetProperty("chapter");
        return new Chapter(translationId, bookId, chapter, ParseVerses(node, await TryGetWordsAsync(translationId, bookId, chapter, ct).ConfigureAwait(false)), ParseFootnotes(node));
    }

    static List<Footnote> ParseFootnotes(JsonElement chapter)
    {
        if (!chapter.TryGetProperty("footnotes", out var list) || list.ValueKind != JsonValueKind.Array) return [];
        return list.EnumerateArray().Select(f => new Footnote(
            f.GetProperty("noteId").GetInt32(),
            f.TryGetProperty("reference", out var r) && r.TryGetProperty("verse", out var v) ? v.GetInt32() : 0,
            BibleStudy.Core.Import.TextLeftovers.CleanNote(Str(f, "text"), editionMarkers: false))).ToList();
    }

    public static string CrossRefAttribution => L("Querverweise © OpenBible.info, CC BY 4.0 (openbible.info/labs/cross-references)");

    /// <summary>Cross references of one verse, best first (dataset "open-cross-ref").</summary>
    public async Task<IReadOnlyList<CrossRef>> GetCrossReferencesAsync(string book, int chapter, int verse, CancellationToken ct = default) =>
        (await GetChapterCrossRefsAsync(book, chapter, ct).ConfigureAwait(false)).GetValueOrDefault(verse) ?? [];

    /// <summary>Cross references of all verses of a chapter, by verse number, best first.</summary>
    public async Task<Dictionary<int, List<CrossRef>>> GetChapterCrossRefsAsync(string book, int chapter, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/open-cross-ref/{book}/{chapter}.json", ct).ConfigureAwait(false);
        var result = new Dictionary<int, List<CrossRef>>();
        foreach (var item in doc.RootElement.GetProperty("chapter").GetProperty("content").EnumerateArray())
            result[item.GetProperty("verse").GetInt32()] = item.GetProperty("references").EnumerateArray().Select(r =>
            {
                var v = r.GetProperty("verse").GetInt32();
                return new CrossRef(new VerseRef(Str(r, "book"), r.GetProperty("chapter").GetInt32(), v),
                    r.TryGetProperty("endVerse", out var e) ? e.GetInt32() : v, r.TryGetProperty("score", out var s) ? s.GetInt32() : 0);
            }).OrderByDescending(r => r.Score).ToList();
        return result;
    }

    /// <summary>
    /// Original-language words of a chapter by verse (dataset "bsb-interlinear"): Greek for the New Testament, Hebrew/Aramaic for the Old.
    /// </summary>
    public async Task<Dictionary<int, List<InterlinearWord>>> GetInterlinearAsync(string book, int chapter, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/bsb-interlinear/{book}/{chapter}.json", ct).ConfigureAwait(false);
        var result = new Dictionary<int, List<InterlinearWord>>();
        foreach (var verse in doc.RootElement.GetProperty("chapter").GetProperty("content").EnumerateArray())
        {
            if (!verse.TryGetProperty("words", out var words)) continue;
            result[verse.GetProperty("verse").GetInt32()] = words.EnumerateArray().Select(w => new InterlinearWord(
                w.TryGetProperty("pos", out var p) ? p.GetInt32() : 0, Str(w, "language"), Str(w, "text"), Str(w, "transliteration"),
                Str(w, "parsing"), Str(w, "parsingFull"), Str(w, "strongs"), Str(w, "gloss"))).OrderBy(w => w.Position).ToList();
        }
        return result;
    }

    public static string InterlinearAttribution => L("Interlinear: Berean Standard Bible Interlinear (bereanbible.com), gemeinfrei");

    public static string PlacesAttribution => L("Orte: Theographic Bible Metadata (CC BY-SA 4.0)");

    /// <summary>Places with coordinates mentioned in a chapter, in order of their first verse.</summary>
    public async Task<IReadOnlyList<MapPlace>> GetChapterPlacesAsync(string book, int chapter, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/theographic/{book}/{chapter}.json", ct).ConfigureAwait(false);
        if (!doc.RootElement.GetProperty("chapter").TryGetProperty("places", out var places)) return [];
        return places.EnumerateArray()
            .Where(p => p.TryGetProperty("latitude", out var lat) && lat.ValueKind == JsonValueKind.Number && p.TryGetProperty("longitude", out var lon) && lon.ValueKind == JsonValueKind.Number)
            .Select(p => new MapPlace(Str(p, "id"), Str(p, "name"), Str(p, "featureType"), p.GetProperty("latitude").GetDouble(), p.GetProperty("longitude").GetDouble(),
                p.TryGetProperty("verses", out var v) ? v.EnumerateArray().Select(x => x.GetInt32()).ToList() : []))
            .OrderBy(p => p.Verses.DefaultIfEmpty(int.MaxValue).Min()).ToList();
    }

    /// <summary>Books of the cross-reference dataset with their chapter counts, in Bible order.</summary>
    public async Task<IReadOnlyList<(string Book, int Chapters)>> GetCrossRefBooksAsync(CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync("/api/d/open-cross-ref/books.json", ct).ConfigureAwait(false);
        return doc.RootElement.GetProperty("books").EnumerateArray().OrderBy(b => b.GetProperty("order").GetInt32())
            .Select(b => (Str(b, "id"), b.GetProperty("numberOfChapters").GetInt32())).ToList();
    }

    /// <summary>
    /// Puts all chapters of a data set ("bsb-interlinear", "theographic") into the cache, so that none has to be waited for later. What is there
    /// already is not fetched again, so a download that was broken off goes on where it stopped. Throws when more than a handful is missing.
    /// </summary>
    public async Task DownloadDatasetAsync(string dataset, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var jobs = (await GetCrossRefBooksAsync(ct).ConfigureAwait(false)).SelectMany(b => Enumerable.Range(1, b.Chapters).Select(c => $"/api/d/{dataset}/{b.Book}/{c}.json")).ToList();
        int done = 0, failed = 0;
        await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = ct }, async (path, c) =>
        {
            try
            {
                if (!File.Exists(Path.Combine(cacheDir, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)))) (await GetJsonAsync(path, c).ConfigureAwait(false)).Dispose();
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { }   // a chapter without data (no places in it)
            catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException || ex is TaskCanceledException && !c.IsCancellationRequested)
            {
                // without a connection every further one would fail too
                if (Interlocked.Increment(ref failed) > 8) throw;
            }
            progress?.Report((Interlocked.Increment(ref done), jobs.Count));
        }).ConfigureAwait(false);
        if (failed > 0) throw new IOException(L("{0} von {1} Kapiteln konnten nicht geladen werden. Bitte versuche es noch einmal, wenn die Verbindung steht.", failed, jobs.Count));
    }

    /// <summary>Per-word Strong's tags; only some translations have them, so a miss is remembered per session.</summary>
    async Task<JsonDocument?> TryGetWordsAsync(string translationId, string bookId, int chapter, CancellationToken ct)
    {
        lock (_noWords) if (_noWords.Contains(translationId)) return null;
        try { return await GetJsonAsync($"/api/{translationId}/{bookId}/{chapter}.words.json", ct).ConfigureAwait(false); }
        // only "not there" means the translation has no tags; a server or network hiccup must not switch word study off until the next start
        catch (HttpRequestException ex) { if (ex.StatusCode == System.Net.HttpStatusCode.NotFound) lock (_noWords) _noWords.Add(translationId); return null; }
        // the word tags are extra: a slow or broken answer must not stop the chapter text from showing
        catch (Exception e) when (e is TaskCanceledException or JsonException && !ct.IsCancellationRequested) { return null; }
    }

    readonly HashSet<string> _noWords = [];

    /// <summary>False once a chapter of the translation was loaded and had no Strong's tags (so word study cannot work there).</summary>
    public bool MayHaveStrongs(string translationId) { lock (_noWords) return !_noWords.Contains(translationId); }

    public async Task<IReadOnlyList<VerseText>> GetAllVersesAsync(string translationId, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/{translationId}/complete.json", ct).ConfigureAwait(false);
        var result = new List<VerseText>();
        foreach (var book in doc.RootElement.GetProperty("books").EnumerateArray())
            foreach (var ch in book.GetProperty("chapters").EnumerateArray())
            {
                var chapter = ch.GetProperty("chapter");
                foreach (var v in ParseVerses(chapter))
                    result.Add(new VerseText(Str(book, "id"), chapter.GetProperty("number").GetInt32(), v.Number, v.Text));
            }
        return result;
    }

    static List<Verse> ParseVerses(JsonElement chapter, JsonDocument? words = null)
    {
        using var _ = words;
        var tagged = words?.RootElement.TryGetProperty("verses", out var wv) == true ? wv : (JsonElement?)null;
        var verses = new List<Verse>();
        foreach (var item in chapter.GetProperty("content").EnumerateArray())
        {
            if (Str(item, "type") != "verse") continue;
            var number = item.GetProperty("number").GetInt32();
            var tags = Tags(tagged, number);
            var segs = new List<Segment>();
            var index = 0;
            var lineEnded = false;
            // lines of poetry (BSB and others) come as parts of their own without a space between them: "righteousness" + "for …"
            void Gap(string next)
            {
                var last = segs.LastOrDefault(x => x.Text.Length > 0)?.Text;
                if (last is not null && !char.IsWhiteSpace(last[^1]) && next.Length > 0 && !char.IsWhiteSpace(next[0])) segs.Add(new Segment(" ", false));
            }
            foreach (var part in item.GetProperty("content").EnumerateArray())
            {
                var partIndex = index++;
                var partTags = tags.Where(t => t.Index == partIndex).ToList();
                if (part.ValueKind == JsonValueKind.String)
                {
                    var str = part.GetString()!;
                    if (lineEnded) Gap(str);
                    segs.AddRange(Split(str, false, partTags));
                    lineEnded = false;
                }
                else if (part.TryGetProperty("noteId", out var note)) segs.Add(new Segment("", false, null, note.GetInt32()));
                else if (part.TryGetProperty("lineBreak", out var _lb)) lineEnded = true;
                else if (part.TryGetProperty("text", out var tx))
                {
                    var str = tx.GetString()!;
                    if (lineEnded || part.TryGetProperty("poem", out var _p1)) Gap(str);
                    var pieces = Split(str, part.TryGetProperty("wordsOfJesus", out var w) && w.ValueKind == JsonValueKind.True, partTags).ToList();
                    if (pieces.Count > 0 && part.TryGetProperty("poem", out var indent) && indent.ValueKind == JsonValueKind.Number) pieces[0] = pieces[0] with { Line = Math.Max(1, indent.GetInt32()) };
                    segs.AddRange(pieces);
                    lineEnded = part.TryGetProperty("poem", out var _p2);
                }
            }
            verses.Add(new Verse(number, segs));
        }
        return verses;
    }

    record Tag(int Index, int Start, int End, string[] Strongs);

    static List<Tag> Tags(JsonElement? verses, int number)
    {
        if (verses is not { } v || !v.TryGetProperty(number.ToString(), out var list)) return [];
        return list.EnumerateArray()
            .Select(t => new Tag(t.GetProperty("contentIndex").GetInt32(), t.GetProperty("start").GetInt32(), t.GetProperty("end").GetInt32(),
                t.GetProperty("strongs").EnumerateArray().Select(s => s.GetString()!).ToArray()))
            .GroupBy(t => (t.Index, t.Start, t.End))
            .Select(g => new Tag(g.Key.Index, g.Key.Start, g.Key.End, g.SelectMany(t => t.Strongs).Distinct().ToArray()))
            .ToList();
    }

    /// <summary>Cuts a text into plain and Strong's-tagged segments (offsets are relative to the text).</summary>
    static IEnumerable<Segment> Split(string text, bool jesus, List<Tag> tags)
    {
        var pos = 0;
        foreach (var t in tags.OrderBy(t => t.Start))
        {
            if (t.Start < pos || t.End > text.Length || t.End <= t.Start) continue;
            if (t.Start > pos) yield return new Segment(text[pos..t.Start], jesus);
            yield return new Segment(text[t.Start..t.End], jesus, t.Strongs);
            pos = t.End;
        }
        if (pos < text.Length) yield return new Segment(text[pos..], jesus);
    }

    // ---- library: the Bible dictionary (Theographic, based on Easton's Bible Dictionary) ------------------

    public static string LexiconAttribution => L("Lexikon: Theographic Bible Metadata (CC BY-SA 4.0), Texte aus Easton's Bible Dictionary (1897, gemeinfrei)");

    /// <summary>All people and places of the dictionary (names only; details are loaded per entry).</summary>
    public async Task<IReadOnlyList<LexiconItem>> GetLexiconIndexAsync(CancellationToken ct = default)
    {
        var list = new List<LexiconItem>();
        using (var people = await GetJsonAsync("/api/d/theographic/people.json", ct).ConfigureAwait(false))
            list.AddRange(people.RootElement.GetProperty("people").EnumerateArray().Select(p => new LexiconItem("people", Str(p, "id"), Str(p, "name"), p.TryGetProperty("numberOfReferences", out var r) ? r.GetInt32() : 0)));
        using (var places = await GetJsonAsync("/api/d/theographic/places.json", ct).ConfigureAwait(false))
            list.AddRange(places.RootElement.GetProperty("places").EnumerateArray().Select(p => new LexiconItem("places", Str(p, "id"), Str(p, "name"), p.TryGetProperty("numberOfReferences", out var r) ? r.GetInt32() : 0)));
        return list;
    }

    public async Task<LexiconEntry?> GetLexiconEntryAsync(string kind, string id, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/theographic/{kind}/{id}.json", ct).ConfigureAwait(false);
        var e = doc.RootElement.GetProperty(kind == "people" ? "person" : "place");
        static List<string> Strings(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList() : [];
        var refs = e.TryGetProperty("references", out var r) && r.ValueKind == JsonValueKind.Array
            ? r.EnumerateArray().Select(x => new VerseRef(Str(x, "book"), x.GetProperty("chapter").GetInt32(), x.GetProperty("verse").GetInt32())).ToList() : [];
        var related = new List<LexiconItem>();
        foreach (var rel in new[] { "father", "mother", "children", "siblings", "partners", "parents" })
            if (e.TryGetProperty(rel, out var arr) && arr.ValueKind == JsonValueKind.Array)
                related.AddRange(arr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(x => new LexiconItem(Str(x, "type") is { Length: > 0 } t ? t : "people", Str(x, "id"), Str(x, "name"), 0)));
        return new LexiconEntry(kind, id, Str(e, "name"), Strings(e, "alsoCalled"), Strings(e, "description"), refs, related, Str(e, "featureType"));
    }

    /// <summary>People and places mentioned in a chapter.</summary>
    public async Task<IReadOnlyList<(LexiconItem Item, IReadOnlyList<int> Verses)>> GetChapterLexiconAsync(string book, int chapter, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/theographic/{book}/{chapter}.json", ct).ConfigureAwait(false);
        var ch = doc.RootElement.GetProperty("chapter");
        var result = new List<(LexiconItem, IReadOnlyList<int>)>();
        foreach (var kind in new[] { "people", "places" })
            if (ch.TryGetProperty(kind, out var arr))
                foreach (var p in arr.EnumerateArray())
                    result.Add((new LexiconItem(kind, Str(p, "id"), Str(p, "name"), 0), p.TryGetProperty("verses", out var v) ? v.EnumerateArray().Select(x => x.GetInt32()).ToList() : []));
        return result;
    }


    // ---- timeline (Theographic: events with dates, people, places and passages) --------------------------------------------

    public static string TimelineAttribution => L("Zeitleiste: Theographic Bible Metadata (CC BY-SA 4.0); Datierungen sind Näherungswerte");

    public async Task<IReadOnlyList<TimelineEvent>> GetTimelineAsync(CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync("/api/d/theographic/events.json", ct).ConfigureAwait(false);
        return doc.RootElement.GetProperty("events").EnumerateArray()
            .Where(e => int.TryParse(Str(e, "startDate"), out _))
            .Select(e => new TimelineEvent(Str(e, "id"), Str(e, "name"), int.Parse(Str(e, "startDate")), e.TryGetProperty("numberOfReferences", out var r) ? r.GetInt32() : 0))
            .OrderBy(e => e.Year).ThenBy(e => e.Name).ToList();
    }

    public async Task<EventDetail> GetEventAsync(string id, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/theographic/events/{id}.json", ct).ConfigureAwait(false);
        var e = doc.RootElement.GetProperty("event");
        static List<(string, string)> Named(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => (Str(x, "id"), Str(x, "name"))).ToList() : [];
        var refs = e.TryGetProperty("references", out var r) && r.ValueKind == JsonValueKind.Array
            ? r.EnumerateArray().Select(x => (new VerseRef(Str(x, "book"), x.GetProperty("chapter").GetInt32(), x.TryGetProperty("verse", out var v) ? v.GetInt32() : 1), x.TryGetProperty("endVerse", out var ev) ? ev.GetInt32() : 0)).ToList() : [];
        int.TryParse(Str(e, "startDate"), out var year);
        return new EventDetail(Str(e, "id"), Str(e, "name"), year, Str(e, "duration"), Named(e, "participants"), Named(e, "locations"), refs);
    }

    public async Task<MapPlace?> GetPlaceAsync(string id, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/theographic/places/{id}.json", ct).ConfigureAwait(false);
        var p = doc.RootElement.GetProperty("place");
        if (!(p.TryGetProperty("latitude", out var lat) && lat.ValueKind == JsonValueKind.Number && p.TryGetProperty("longitude", out var lon) && lon.ValueKind == JsonValueKind.Number)) return null;
        return new MapPlace(Str(p, "id"), Str(p, "name"), Str(p, "featureType"), lat.GetDouble(), lon.GetDouble(), []);
    }


    // ---- family tree ---------------------------------------------------------------------------------------------------------

    public async Task<PersonNode> GetPersonAsync(string id, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"/api/d/theographic/people/{id}.json", ct).ConfigureAwait(false);
        var p = doc.RootElement.GetProperty("person");
        static List<(string, string)> Named(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(x => (Str(x, "id"), Str(x, "name"))).ToList() : [];
        static int? Year(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        var parents = Named(p, "father").Concat(Named(p, "mother")).ToList();
        return new PersonNode(Str(p, "id"), Str(p, "name"), Str(p, "gender"), Year(p, "birthYear"), Year(p, "deathYear"), parents, Named(p, "children"), Named(p, "partners"))
        {
            References = p.TryGetProperty("references", out var refs) && refs.ValueKind == JsonValueKind.Array
                ? refs.EnumerateArray().Select(x => new VerseRef(Str(x, "book"), x.GetProperty("chapter").GetInt32(), x.GetProperty("verse").GetInt32()))
                    .OrderBy(r => Array.IndexOf(BookData.UsfmIds, r.Book)).ThenBy(r => r.Chapter).ThenBy(r => r.Verse).ToList() : [],
        };
    }

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    const string TranslationListPath = "/api/available_translations.json";
    const string MirrorUrl = "https://raw.githubusercontent.com/Trofline/BibleStudy/main/src/BibleStudy.Core/Data/available_translations.json";

    async Task<JsonDocument?> FallbackTranslationListAsync(CancellationToken ct)
    {
        try { return JsonDocument.Parse(await http.GetByteArrayAsync(MirrorUrl, ct).ConfigureAwait(false)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { /* next: the built-in copy */ }
        await using var s = typeof(HelloAoProvider).Assembly.GetManifestResourceStream("data/available_translations.json");
        return s is null ? null : await JsonDocument.ParseAsync(s, cancellationToken: ct).ConfigureAwait(false);
    }

    /// <summary>The list of translations (with their licences) is asked for again after this time, so new translations and changed licences arrive.</summary>
    static readonly TimeSpan ListMaxAge = TimeSpan.FromDays(7);

    async Task<JsonDocument> GetJsonAsync(string path, CancellationToken ct)
    {
        var root = Path.GetFullPath(cacheDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var file = Path.GetFullPath(Path.Combine(cacheDir, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        // the parts of the path can come from outside (a translation id the AI passes on): ".." must never lead out of the cache folder
        if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase) || path.Contains("..")) throw new ArgumentException("path", nameof(path));
        var isList = path == TranslationListPath;
        var stale = isList && File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > ListMaxAge;
        if (File.Exists(file) && !stale)
        {
            // a damaged cache file (e.g. the program ended while writing) is fetched again instead of breaking this page for good
            try { return JsonDocument.Parse(await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false)); }
            catch (JsonException) { try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        byte[] bytes;
        try { bytes = await http.GetByteArrayAsync(Base + path, ct).ConfigureAwait(false); JsonDocument.Parse(bytes).Dispose(); }
        catch (Exception ex) when (isList && ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // an old copy of the list is better than none (it is asked for again next time)
            if (stale) { try { return JsonDocument.Parse(await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false)); } catch (JsonException) { } }
            // the server fails now and then: the list of translations (with licenses) then comes from our copy (newer one in the
            // repository, otherwise the one built into the program). It is not stored in the cache, so the next start asks the server again.
            return await FallbackTranslationListAsync(ct).ConfigureAwait(false) ?? throw ex;
        }
        var doc = JsonDocument.Parse(bytes);   // only a complete, readable answer is kept
        var tmp = $"{file}.{Guid.NewGuid():N}.tmp";   // two loads of the same chapter at once must not write into the same file
        try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); await File.WriteAllBytesAsync(tmp, bytes, CancellationToken.None).ConfigureAwait(false); File.Move(tmp, file, overwrite: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } /* not cached this time; the text is shown anyway */ }
        return doc;
    }
}
