using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BibleStudy.Core.Models;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Storage;

/// <summary>What was brought into a vault by <see cref="VaultStore.MergeFrom"/>. Conflicts = places where both sides differ and both were kept.</summary>
public sealed record MergeResult(int Marks, int Notes, int Documents, int Others, int Conflicts, IReadOnlyList<MergeConflict>? Items = null);

/// <summary>One place where both copies differ and both were kept. Kind: mark, note, doc. CopyId = the second document that was added.</summary>
public sealed record MergeConflict(string Kind, long Id, VerseRef? Ref, long CopyId, string Label, string Mine, string Theirs);

/// <summary>Something that was deleted in the other copy and is still here, unchanged. Kind: mark, note, doc.</summary>
public sealed record MergeDeletion(string Kind, long Id, VerseRef? Ref, string Label);

/// <summary>What a vault holds, for the look at a file before it is imported.</summary>
public sealed record VaultSummary(int Marks, int Notes, int Documents, int Todos, IReadOnlyList<string> Translations);

/// <summary>The numbers beside a vault in the settings.</summary>
public sealed record VaultCounts(int Marks, int Notes, int Documents);

public sealed partial class VaultStore
{
    // ---- where a mark lies in another translation, set by hand ----------------------------------------------------------

    public Dictionary<(long Mark, string Translation, int Verse), (int Start, int End)> GetMarkPlaces() =>
        Query("SELECT mark_id,translation,verse,start_off,end_off FROM mark_places", _ => { }, r => (Key: (r.GetInt64(0), r.GetString(1), r.GetInt32(2)), Value: (r.GetInt32(3), r.GetInt32(4))))
            .ToDictionary(x => x.Key, x => x.Value);

    public void SetMarkPlace(long markId, string translation, int verse, int start, int end) =>
        Exec("INSERT OR REPLACE INTO mark_places(mark_id,translation,verse,start_off,end_off) VALUES($m,$t,$v,$s,$e)", c =>
        {
            c.Parameters.AddWithValue("$m", markId); c.Parameters.AddWithValue("$t", translation); c.Parameters.AddWithValue("$v", verse);
            c.Parameters.AddWithValue("$s", start); c.Parameters.AddWithValue("$e", end);
        });

    /// <summary>
    /// How much a vault holds, read from its file without opening it as a vault (nothing is brought up to date in it, no connection stays open).
    /// Null when the file is not there or cannot be read.
    /// </summary>
    public static VaultCounts? Count(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            con.Open();
            int Rows(string table) { using var c = con.CreateCommand(); c.CommandText = $"SELECT COUNT(*) FROM {table}"; return Convert.ToInt32(c.ExecuteScalar()); }
            return new VaultCounts(Rows("marks"), Rows("notes"), Rows("documents"));
        }
        catch (SqliteException) { return null; }
    }

    // ---- a look at a vault ------------------------------------------------------------------------------------------------

    public VaultSummary Summary()
    {
        var marks = GetMarks();
        return new VaultSummary(marks.Count, GetNotes().Count, GetDocuments().Count, GetTodos().Count,
            marks.Where(m => !m.WholeVerse && m.TranslationId != Mark.AnyTranslation).Select(m => m.TranslationId).Distinct().Order().ToList());
    }

    static readonly string[] ContentTables = ["notes", "read_chapters", "folders", "marks", "mark_tags", "mark_places", "queue", "documents", "doc_tags", "todos", "my_xrefs", "hidden_xrefs", "bookmarks", "prayers", "headings", "studies", "reading_paths", "material_marks", "material_gone", "voice_notes", "canvases", "canvas_cards", "canvas_arrows", "thoughts", "thought_lines", "keywords"];

    /// <summary>A fingerprint of what the user wrote in this vault. Reading (the last position) and the time stamps of a save without a change do not count.</summary>
    public string Fingerprint()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var con = Open();
        foreach (var table in ContentTables)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = $"SELECT * FROM {table} ORDER BY rowid";
            using var r = cmd.ExecuteReader();
            hash.AppendData(Encoding.UTF8.GetBytes("#" + table));
            while (r.Read())
                for (var i = 0; i < r.FieldCount; i++)
                    if (r.GetName(i) is not ("updated" or "created" or "read_at" or "changed") && !(table == "material_marks" && r.GetName(i) is "path" or "id"))   // a file lies at another place on every device
                        hash.AppendData(Encoding.UTF8.GetBytes(r.GetValue(i) + "\u0001"));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // ---- bringing the work of another copy into this vault ----------------------------------------------------------------

    /// <summary>
    /// Two texts of the same place: the longer one when one contains the other, else both, one after the other. Nothing that was written is lost.
    /// </summary>
    public static string MergeText(string mine, string theirs, out bool conflict)
    {
        conflict = false;
        var a = mine.Trim(); var b = theirs.Trim();
        if (b.Length == 0 || a == b || a.Contains(b, StringComparison.Ordinal)) return mine;
        if (a.Length == 0 || b.Contains(a, StringComparison.Ordinal)) return theirs;
        // paragraphs both have stand there once: two devices that joined the same texts each on its own would double them at every comparison
        var have = Paragraphs(a).ToHashSet();
        var more = Paragraphs(b).Where(p => !have.Contains(p)).ToList();
        if (more.Count == 0) return mine;
        conflict = true;
        return a + "\n\n" + string.Join("\n\n", more);
    }

    static IEnumerable<string> Lines(string text) => text.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);
    static List<string> Paragraphs(string text) => [.. text.ReplaceLineEndings("\n").Split("\n\n").Select(p => p.Trim()).Where(p => p.Length > 0)];

    /// <summary>
    /// <see cref="MergeText"/> for the synchronizing: the result does not depend on which text is "mine", so both devices get the same one even when each
    /// takes the other's copy at the same time.
    /// </summary>
    static string JoinText(string mine, string theirs, out bool conflict)
    {
        var joined = MergeText(mine, theirs, out conflict);
        // both went on from the same text: its lines stay once, what each side wrote stands where it was written
        if (conflict && Lines(mine).Intersect(Lines(theirs)).Any() && MergeLines(mine, theirs, out _) is { } lines) return lines;
        if (string.CompareOrdinal(mine.Trim(), theirs.Trim()) <= 0) return joined;
        if (conflict) return MergeText(theirs, mine, out _);
        // the same paragraphs in another order
        return joined == mine && Paragraphs(mine).ToHashSet().SetEquals(Paragraphs(theirs)) ? theirs : joined;
    }

    /// <summary>
    /// Two versions of a document, line by line: what both have stays once, what only one has is added where it stands. Both devices get the same
    /// result (the order does not depend on which one is "mine"), so the next round finds them equal. Null when the texts are too big for that.
    /// </summary>
    public static string? MergeLines(string mine, string theirs, out bool conflict)
    {
        var plain = MergeText(mine, theirs, out conflict);
        if (!conflict) return plain;
        if (string.CompareOrdinal(mine, theirs) > 0) (mine, theirs) = (theirs, mine);
        var a = mine.ReplaceLineEndings("\n").Split('\n'); var b = theirs.ReplaceLineEndings("\n").Split('\n');
        int p = 0; while (p < a.Length && p < b.Length && a[p] == b[p]) p++;
        int s = 0; while (s < a.Length - p && s < b.Length - p && a[a.Length - 1 - s] == b[b.Length - 1 - s]) s++;
        int n = a.Length - p - s, m = b.Length - p - s;
        if ((long)(n + 1) * (m + 1) > 4_000_000) return null;
        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                lcs[i, j] = a[p + i] == b[p + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        var o = new List<string>(a.Length + m);
        o.AddRange(a.Take(p));
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (a[p + x] == b[p + y]) { o.Add(a[p + x]); x++; y++; }
            else if (lcs[x + 1, y] >= lcs[x, y + 1]) o.Add(a[p + x++]);
            else o.Add(b[p + y++]);
        }
        while (x < n) o.Add(a[p + x++]);
        while (y < m) o.Add(b[p + y++]);
        o.AddRange(a.Skip(a.Length - s));
        return string.Join("\n", o);
    }

    // links carry the number of a document of the other copy: without it they find the document by its title, and get their number here
    static string Unnumbered(string text) => Regex.Replace(text, @"\[\[#\d+:", "[[");

    /// <summary>
    /// Adds what another copy of a vault holds and this one does not. Nothing is deleted or overwritten here: where both differ, both are kept
    /// (a note gets both texts, a document the lines of both; only a sermon, or a document too big for that, gets a second copy with <paramref name="copySuffix"/> in its title). What was deleted in the other copy stays here.
    /// </summary>
    public MergeResult MergeFrom(string otherDbPath, string copySuffix)
    {
        using var quiet = QuietPaths();   // what comes over does not make the paths grow here: they come over grown
        var other = new VaultStore(otherDbPath, "merge");
        int marks = 0, notes = 0, documents = 0, others = 0, conflicts = 0;
        var items = new List<MergeConflict>();

        // folders: the same name at the same place of the tree is the same folder
        var mineFolders = GetFolders();
        var theirFolders = other.GetFolders().ToDictionary(f => f.Id);
        var folderMap = new Dictionary<long, long>();
        long MapFolder(Folder f)
        {
            if (folderMap.TryGetValue(f.Id, out var known)) return known;
            long? parent = f.ParentId is long p && theirFolders.TryGetValue(p, out var pf) ? MapFolder(pf) : null;
            var hit = mineFolders.FirstOrDefault(m => m.ParentId == parent && string.Equals(m.Name, f.Name, StringComparison.OrdinalIgnoreCase));
            long id;
            if (hit is not null) id = hit.Id;
            else
            {
                id = AddFolder(f.Name);
                if (parent is not null) SetFolderParent(id, parent);
                mineFolders.Add(new Folder(id, f.Name.Trim(), parent));
            }
            return folderMap[f.Id] = id;
        }
        foreach (var f in theirFolders.Values) MapFolder(f);
        long? MappedFolder(long? id) => id is long x && folderMap.TryGetValue(x, out var m) ? m : null;

        // marks: the same words of the same verses are the same mark (a whole verse is the same in every translation)
        var mineMarks = new Dictionary<string, Mark>();
        foreach (var m in GetMarks()) mineMarks.TryAdd(MarkKey(m), m);
        var markMap = new Dictionary<long, long>();
        foreach (var o in other.GetMarks())
        {
            if (mineMarks.TryGetValue(MarkKey(o), out var hit))
            {
                var note = JoinText(hit.Note, o.Note, out var c); if (c) { conflicts++; items.Add(new MergeConflict("mark", hit.Id, hit.Ref, 0, hit.Text, hit.Note, o.Note)); }
                var tags = hit.Tags.Union(o.Tags).ToList();
                var folder = hit.FolderId ?? MappedFolder(o.FolderId);
                if (note != hit.Note || tags.Count != hit.Tags.Count || folder != hit.FolderId) UpdateMark(hit.Id, hit.Color, note, folder, tags);
                markMap[o.Id] = hit.Id;
            }
            else
            {
                markMap[o.Id] = AddMark(o.TranslationId, o.Ref, o.Start, o.End, o.Text, o.Color, o.Note, MappedFolder(o.FolderId), o.Tags, o.EndVerse);
                marks++;
            }
        }
        var places = GetMarkPlaces();
        foreach (var ((mark, translation, verse), at) in other.GetMarkPlaces())
            if (markMap.TryGetValue(mark, out var id) && !places.ContainsKey((id, translation, verse))) SetMarkPlace(id, translation, verse, at.Start, at.End);

        // marks in the materials (PDF, Word …): by file name and place, with notes of what was deleted (see VaultMaterialSync)
        others += MergeMaterialMarks(other);

        // notes
        var mineNotes = GetNotes().ToDictionary(n => n.Ref);
        foreach (var o in other.GetNotes())
        {
            var theirs = Unnumbered(o.Text);
            if (!mineNotes.TryGetValue(o.Ref, out var hit)) { SetNote(o.Ref, theirs); if (MappedFolder(o.FolderId) is { } f) SetNoteFolder(o.Ref, f); notes++; continue; }
            var mine = Unnumbered(hit.Text);
            var merged = JoinText(mine, theirs, out var c); if (c) { conflicts++; items.Add(new MergeConflict("note", 0, o.Ref, 0, "", mine, theirs)); }
            if (merged != mine) { SetNote(o.Ref, merged); notes++; }
        }

        // documents
        var mineDocs = GetDocuments();
        var copyEnd = $" ({copySuffix})";
        string Stem(string t) { while (t.EndsWith(copyEnd, StringComparison.OrdinalIgnoreCase)) t = t[..^copyEnd.Length]; return t; }
        var theirDocs = other.GetDocuments();
        foreach (var o in theirDocs)
        {
            var body = Unnumbered(o.Body);
            bool Same(Document d) => Unnumbered(d.Body).Trim() == body.Trim();
            bool Titled(Document d) => string.Equals(d.Title, o.Title, StringComparison.OrdinalIgnoreCase);
            var hit = mineDocs.FirstOrDefault(d => Titled(d) && Same(d));
            if (hit is not null && Same(hit))
            {
                // the same text: its tags are joined like those of a mark
                var allTags = hit.Tags.Union(o.Tags, StringComparer.OrdinalIgnoreCase).ToList();
                if (allTags.Count != hit.Tags.Count) { SetDocumentTags(hit.Id, allTags, hit.IsTemplate); documents++; }
                continue;
            }
            // a copy made by an earlier round (or a copy of a copy) that is here already: nothing new; this made copies pile up before
            var stem = Stem(o.Title);
            if (mineDocs.Any(d => string.Equals(Stem(d.Title), stem, StringComparison.OrdinalIgnoreCase) && Same(d))) continue;
            if (hit is null && mineDocs.Any(Titled))
            {
                // several documents may carry one title: one that lies over there as it is here is not the one that differs
                hit = mineDocs.FirstOrDefault(d => Titled(d) && !theirDocs.Any(t => Titled(t) && Unnumbered(t.Body).Trim() == Unnumbered(d.Body).Trim()));
                if (hit is null)
                {
                    mineDocs.Add(o with { Id = AddDocument(o.Title, body, o.Path, o.IsTemplate, o.Tags, MappedFolder(o.FolderId)), Body = body });
                    documents++;
                    continue;
                }
            }
            // the same document changed on both devices: one document with the lines of both, no second copy
            // (a sermon is written anew from its own data: with the lines of both in one text one of the two would go at the next save)
            static bool IsSermon(string text) => text.Contains("<!--sermon:", StringComparison.Ordinal);
            if (hit is not null && !IsSermon(hit.Body) && !IsSermon(body) && MergeLines(Unnumbered(hit.Body), body, out var both) is { } joined)
            {
                if (joined.Trim() != Unnumbered(hit.Body).Trim())
                {
                    UpdateDocument(hit.Id, hit.Title, joined, hit.Path, hit.IsTemplate, hit.Tags.Union(o.Tags, StringComparer.OrdinalIgnoreCase), hit.FolderId);
                    mineDocs[mineDocs.IndexOf(hit)] = hit with { Body = joined };
                    documents++;
                }
                if (both) { conflicts++; items.Add(new MergeConflict("doc", hit.Id, null, 0, hit.Title, hit.Body, body)); }
                continue;
            }
            var title = o.Title;
            if (hit is not null)
            {
                title = $"{o.Title} ({copySuffix})";
                if (mineDocs.Any(d => string.Equals(d.Title, title, StringComparison.OrdinalIgnoreCase) && Same(d))) continue;   // brought in earlier
            }
            var second = body;
            if (hit is not null && (o.Updated, body).CompareTo((hit.Updated, Unnumbered(hit.Body))) > 0)
            {
                // the one written last keeps the title, on both devices the same one
                second = Unnumbered(hit.Body);
                UpdateDocument(hit.Id, hit.Title, body, hit.Path, hit.IsTemplate, hit.Tags, hit.FolderId);
            }
            var added = AddDocument(title, second, o.Path, o.IsTemplate, o.Tags, MappedFolder(o.FolderId));
            if (hit is not null) { conflicts++; items.Add(new MergeConflict("doc", hit.Id, null, added, hit.Title, hit.Body, body)); }
            documents++;
        }

        // the plain lists: entries both have and that differ get what was written on both sides; then what is not here yet
        others += JoinLists(other);
        LiftOrphanTodos();
        var theirTodos = other.GetTodos();
        var mineTodos = GetTodos();
        var byId = theirTodos.ToDictionary(t => t.Id);
        using (var con = Open())
        {
            using (var attach = con.CreateCommand()) { attach.CommandText = "ATTACH DATABASE $p AS g"; attach.Parameters.AddWithValue("$p", otherDbPath); attach.ExecuteNonQuery(); }
            using (var tx = con.BeginTransaction())
            {
                foreach (var sql in new[]
                {
                    "INSERT OR IGNORE INTO main.bookmarks(book,chapter,verse,text,created,end_verse) SELECT book,chapter,verse,text,created,end_verse FROM g.bookmarks",   // the other copy was opened as a vault: it has end_verse
                    "INSERT INTO main.queue(book,chapter,verse,label) SELECT book,chapter,verse,label FROM g.queue o WHERE NOT EXISTS(SELECT 1 FROM main.queue m WHERE m.book IS o.book AND m.chapter IS o.chapter AND m.verse IS o.verse)",
                    "INSERT INTO main.headings(book,chapter,verse,text,level,created) SELECT book,chapter,verse,text,level,created FROM g.headings o WHERE NOT EXISTS(SELECT 1 FROM main.headings m WHERE m.book IS o.book AND m.chapter IS o.chapter AND m.verse IS o.verse AND m.text IS o.text)",
                    "INSERT INTO main.my_xrefs(fbook,fchapter,fverse,tbook,tchapter,tverse,tend,note,created) SELECT fbook,fchapter,fverse,tbook,tchapter,tverse,tend,note,created FROM g.my_xrefs o WHERE NOT EXISTS(SELECT 1 FROM main.my_xrefs m WHERE m.fbook IS o.fbook AND m.fchapter IS o.fchapter AND m.fverse IS o.fverse AND m.tbook IS o.tbook AND m.tchapter IS o.tchapter AND m.tverse IS o.tverse)",
                    "INSERT INTO main.hidden_xrefs(fbook,fchapter,fverse,tbook,tchapter,tverse,hidden) SELECT fbook,fchapter,fverse,tbook,tchapter,tverse,hidden FROM g.hidden_xrefs o WHERE NOT EXISTS(SELECT 1 FROM main.hidden_xrefs m WHERE m.fbook IS o.fbook AND m.fchapter IS o.fchapter AND m.fverse IS o.fverse AND m.tbook IS o.tbook AND m.tchapter IS o.tchapter AND m.tverse IS o.tverse)",
                    "INSERT INTO main.prayers(text,book,chapter,verse,created,answered,note) SELECT text,book,chapter,verse,created,answered,note FROM g.prayers o WHERE NOT EXISTS(SELECT 1 FROM main.prayers m WHERE m.text IS o.text AND m.created IS o.created)",
                })
                {
                    using var cmd = con.CreateCommand(); cmd.CommandText = sql; others += cmd.ExecuteNonQuery();
                }
                // the pictures of the documents (the id is made from the picture: the same id is the same picture)
                using (var has = con.CreateCommand())
                {
                    has.CommandText = "SELECT 1 FROM g.sqlite_master WHERE type='table' AND name='images'";
                    if (has.ExecuteScalar() is not null)
                    {
                        using var cmd = con.CreateCommand();
                        cmd.CommandText = "INSERT OR IGNORE INTO main.images(id,mime,data) SELECT id,mime,data FROM g.images";
                        others += cmd.ExecuteNonQuery();
                    }
                }
                // the spoken notes (the uid is made from the sound: the same uid is the same note; vaults from before 1.9.21 have none)
                using (var has = con.CreateCommand())
                {
                    has.CommandText = "SELECT 1 FROM g.sqlite_master WHERE type='table' AND name='voice_notes'";
                    if (has.ExecuteScalar() is not null)
                    {
                        using var cmd = con.CreateCommand();
                        cmd.CommandText = "INSERT OR IGNORE INTO main.voice_notes(uid,book,chapter,verse,secs,title,created,data) SELECT uid,book,chapter,verse,secs,title,created,data FROM g.voice_notes";
                        others += cmd.ExecuteNonQuery();
                    }
                }
                // the archive of the Bible studies (vaults from before 1.9 have none)
                using (var has = con.CreateCommand())
                {
                    has.CommandText = "SELECT 1 FROM g.sqlite_master WHERE type='table' AND name='studies'";
                    if (has.ExecuteScalar() is not null)
                    {
                        using var cmd = con.CreateCommand();
                        cmd.CommandText = "INSERT INTO main.studies(day,title,passages,notes,questions,created) SELECT day,title,passages,notes,questions,created FROM g.studies o WHERE NOT EXISTS(SELECT 1 FROM main.studies m WHERE m.day IS o.day AND m.title IS o.title)";
                        others += cmd.ExecuteNonQuery();
                    }
                }
                // the reading paths (vaults from before 1.9.25 have none); a path of the same name is the same path
                using (var has = con.CreateCommand())
                {
                    has.CommandText = "SELECT 1 FROM g.sqlite_master WHERE type='table' AND name='reading_paths'";
                    if (has.ExecuteScalar() is not null)
                    {
                        using var cmd = con.CreateCommand();
                        using var col = con.CreateCommand();
                        col.CommandText = "SELECT 1 FROM pragma_table_info('reading_paths','g') WHERE name='folder'";
                        var folder = col.ExecuteScalar() is not null ? "folder" : "''";   // the folder of the explorer came with 1.9.26
                        col.CommandText = "SELECT 1 FROM pragma_table_info('reading_paths','g') WHERE name='grow'";
                        var grow = col.ExecuteScalar() is not null ? "grow" : "NULL";       // growing with the folder came with 1.9.95
                        cmd.CommandText = $"INSERT INTO main.reading_paths(name,color,steps,folder,grow,created,updated) SELECT name,color,steps,{folder},{grow},created,updated FROM g.reading_paths o WHERE NOT EXISTS(SELECT 1 FROM main.reading_paths m WHERE m.name IS o.name)";
                        others += cmd.ExecuteNonQuery();
                    }
                }

                // the canvases, card by card, and the structures of passages, line by line (the other copy was opened as a vault: it has the tables)
                foreach (var (table, columns) in new[] { ("canvases", "uid,title,gone,created,changed"), ("canvas_cards", "uid,canvas,kind,x,y,w,h,z,text,ref,color,gone,changed"), ("canvas_arrows", "uid,canvas,a,b,text,color,ends,gone,changed"), ("thoughts", "uid,title,ref,translation,language,words,gone,created,changed"), ("thought_lines", "uid,thought,at,level,kind,text,gone,changed") })
                {
                    using var cmd = con.CreateCommand();
                    cmd.CommandText = $"INSERT OR IGNORE INTO main.{table}({columns}) SELECT {columns} FROM g.{table}";
                    others += cmd.ExecuteNonQuery();
                }

                // the key words; the same word for the same book is the same entry
                using (var cmd = con.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO main.keywords(word,forms,strongs,book,symbol,color,created) SELECT word,forms,strongs,book,symbol,color,created FROM g.keywords o WHERE NOT EXISTS(SELECT 1 FROM main.keywords m WHERE m.word=o.word COLLATE NOCASE AND m.book=o.book)";
                    others += cmd.ExecuteNonQuery();
                }

                // to-dos: a sub-task goes under the same task here; ticking off counts, an open one does not untick
                var todoMap = new Dictionary<long, long>();
                long MapTodo(TodoItem t)
                {
                    if (todoMap.TryGetValue(t.Id, out var known)) return known;
                    long? parent = t.ParentId is long p && byId.TryGetValue(p, out var pt) ? MapTodo(pt) : null;
                    long id;
                    if (mineTodos.FirstOrDefault(m => m.ParentId == parent && m.Text == t.Text) is { } hit)
                    {
                        id = hit.Id;
                        if (t.Done && !hit.Done) { using var up = con.CreateCommand(); up.CommandText = "UPDATE main.todos SET done=1 WHERE id=$i"; up.Parameters.AddWithValue("$i", id); up.ExecuteNonQuery(); others++; }
                    }
                    else
                    {
                        using var ins = con.CreateCommand();
                        ins.CommandText = "INSERT INTO main.todos(text,done,book,chapter,verse,created,parent_id,due,pos) SELECT text,done,book,chapter,verse,created,$p,due,pos FROM g.todos WHERE id=$i; SELECT last_insert_rowid()";
                        ins.Parameters.AddWithValue("$p", (object?)parent ?? DBNull.Value); ins.Parameters.AddWithValue("$i", t.Id);
                        id = (long)ins.ExecuteScalar()!;
                        others++;
                    }
                    return todoMap[t.Id] = id;
                }
                foreach (var t in theirTodos) MapTodo(t);
                tx.Commit();
            }
            using var detach = con.CreateCommand(); detach.CommandText = "DETACH DATABASE g"; detach.ExecuteNonQuery();   // let go of the file
        }
        return new MergeResult(marks, notes, documents, others, conflicts, items);
    }

    static string MarkKey(Mark m) => $"{(m.WholeVerse ? "" : m.TranslationId)}|{m.Ref.Book}|{m.Ref.Chapter}|{m.Ref.Verse}|{m.LastVerse}|{m.Start}|{m.End}";

    /// <summary>Settles a place where both differ. 0 = mine, 1 = theirs, 2 = both (as the merge left it).</summary>
    public void ResolveConflict(MergeConflict c, int choice)
    {
        if (choice == 2) return;
        var text = choice == 0 ? c.Mine : c.Theirs;
        switch (c.Kind)
        {
            case "mark":
                if (GetMarks().FirstOrDefault(m => m.Id == c.Id) is { } mark) UpdateMark(mark.Id, mark.Color, text, mark.FolderId, mark.Tags);
                break;
            case "note":
                SetNote(c.Ref!.Value, text);
                break;
            case "doc":
                // without a copy both versions were joined in the document itself: "Meins" / "Deins" puts that version back
                if (GetDocuments().FirstOrDefault(d => d.Id == c.Id) is { } doc && Unnumbered(doc.Body) != Unnumbered(text)) UpdateDocument(doc.Id, doc.Title, text, doc.Path, doc.IsTemplate, doc.Tags, doc.FolderId);
                if (c.CopyId != 0) DeleteDocument(c.CopyId);
                break;
        }
    }

    /// <summary>What was deleted between the copy that was taken along (basePath) and the copy that came back, and is unchanged here.</summary>
    public List<MergeDeletion> FindDeletions(string basePath, string otherDbPath)
    {
        var before = new VaultStore(basePath, "base"); var after = new VaultStore(otherDbPath, "after");
        var list = new List<MergeDeletion>();
        var left = after.GetMarks().Select(MarkKey).ToHashSet();
        var mine = new Dictionary<string, Mark>();
        foreach (var m in GetMarks()) mine.TryAdd(MarkKey(m), m);
        foreach (var b in before.GetMarks())
            if (!left.Contains(MarkKey(b)) && mine.TryGetValue(MarkKey(b), out var hit) && hit.Note == b.Note) list.Add(new MergeDeletion("mark", hit.Id, hit.Ref, hit.Text));
        var notesLeft = after.GetNotes().Select(n => n.Ref).ToHashSet();
        var myNotes = GetNotes().ToDictionary(n => n.Ref);
        foreach (var b in before.GetNotes())
            if (!notesLeft.Contains(b.Ref) && myNotes.TryGetValue(b.Ref, out var hit) && Unnumbered(hit.Text).Trim() == Unnumbered(b.Text).Trim()) list.Add(new MergeDeletion("note", 0, b.Ref, hit.Text));
        var docsLeft = after.GetDocuments().Select(d => d.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var myDocs = GetDocuments();
        foreach (var b in before.GetDocuments())
            if (!docsLeft.Contains(b.Title) && myDocs.FirstOrDefault(d => string.Equals(d.Title, b.Title, StringComparison.OrdinalIgnoreCase)) is { } hit && Unnumbered(hit.Body).Trim() == Unnumbered(b.Body).Trim()) list.Add(new MergeDeletion("doc", hit.Id, null, hit.Title));
        return list;
    }

    /// <summary>Deletes one of them; it stays in the trash for a while, like anything else that is deleted.</summary>
    public void ApplyDeletion(MergeDeletion d)
    {
        switch (d.Kind)
        {
            case "mark": TrashMark(d.Id); break;
            case "note": TrashNote(d.Ref!.Value); break;
            case "doc": TrashDocument(d.Id); break;
        }
    }
}
