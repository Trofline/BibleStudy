using BibleStudy.Core.Models;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Core.Storage;

public sealed record Note(VerseRef Ref, string Text, long? FolderId = null);
/// <summary>A folder for marks, notes and documents; ParentId makes it a sub-folder (null = at the top).</summary>
public sealed record Folder(long Id, string Name, long? ParentId = null)
{
    /// <summary>How deep the folder lies in the tree (set when folders are listed as a tree; 0 = at the top).</summary>
    public int Depth { get; init; }
    public override string ToString() => new string(' ', Depth * 4) + Name;
}
public sealed record QueueItem(long Id, VerseRef Ref, string Label);
/// <summary>A note or linked file of the knowledge base. Notes have text; linked files have a path (and their text, if it could be read).</summary>
public sealed record Document(long Id, string Title, string Body, string? Path, bool IsTemplate, DateTime Updated, IReadOnlyList<string> Tags, long? FolderId = null);
public sealed record MyXref(long Id, VerseRef From, VerseRef To, int EndVerse, string Note);
/// <summary>A printed cross reference the user has judged wrong and hidden for good (it is hidden in both directions).</summary>
public sealed record HiddenXref(long Id, VerseRef From, VerseRef To);
/// <summary>One line of the checklist. A sub-task has the id of its task in ParentId; Pos is the place among its siblings.</summary>
public sealed record TodoItem(long Id, string Text, bool Done, VerseRef? Ref, long? ParentId = null, DateOnly? Due = null, long Pos = 0);
public sealed record Prayer(long Id, string Text, VerseRef? Ref, DateTime Created, DateTime? Answered, string Note);

/// <summary>A verse in the plain "Merkliste" (bookmark list): the place and the text as it was when saved.</summary>
/// <summary>
/// An entry of the Merkliste. <paramref name="End"/> is the last verse when several verses were remembered as one (9–15), otherwise 0.
/// The range lives in its own column, so older versions still see the entry: as its first verse, with the text of all its verses.
/// </summary>
public sealed record Bookmark(long Id, VerseRef Ref, string Text, string Created, int End = 0)
{
    /// <summary>The last verse of the entry (the first one if it is a single verse).</summary>
    public int Last => End > Ref.Verse ? End : Ref.Verse;
    /// <summary>A whole chapter to read later: kept on "verse 0", like the note on a whole chapter.</summary>
    public bool IsChapter => Ref.IsChapter;
    public bool Covers(string book, int chapter, int verse) => Ref.Book == book && Ref.Chapter == chapter && verse >= Ref.Verse && verse <= Last;
}

/// <summary>
/// A highlighted word range or a whole verse (Start = -1). Start is an offset into the text of the first verse, End into the text of the
/// <see cref="LastVerse"/>; one mark can run over several verses (4–6) and then stays one entry in every list.
/// </summary>
public sealed record Mark(long Id, string TranslationId, VerseRef Ref, int Start, int End, string Text, string Color, string Note,
    long? FolderId, IReadOnlyList<string> Tags, int EndVerse = 0)
{
    public const string AnyTranslation = "*";
    public bool WholeVerse => Start < 0;
    /// <summary>The last verse of the mark (the same as the first for a single verse).</summary>
    public int LastVerse => EndVerse > Ref.Verse ? EndVerse : Ref.Verse;
    public bool Covers(int verse) => verse >= Ref.Verse && verse <= LastVerse;
    public bool MultiVerse => LastVerse > Ref.Verse;
}

/// <summary>A heading of the user's own between verses: it stands in front of the verse (a theme of its own, not a note).</summary>
public sealed record Heading(long Id, VerseRef Ref, string Text, int Level);

/// <summary>
/// A mark or note in a file of the materials. The file itself is never changed: the mark is kept here, with the marked words, so it is found
/// again when the file changes (Path is where the file was; files that were moved are found by their name).
/// </summary>
public sealed record MaterialMark(long Id, string Path, int Block, int Start, string Text, string Color, string Note, DateTime Created)
{
    public string FileName => AnyPath.FileName(Path);   // the mark may have been made on another device
}

/// <summary>
/// Personal data of one vault: reading progress, notes, highlights (with colors, tags, folders), queue and to-dos.
/// Every vault is one SQLite file, so a vault can be copied, backed up or shared as a single file.
/// </summary>
public sealed partial class VaultStore : SqliteDb
{
    public string Name { get; }

    public VaultStore(string dbPath, string name) : base(dbPath)
    {
        Name = name;
        KeepCopyBeforeMigration(dbPath);
        Exec("""
            CREATE TABLE IF NOT EXISTS notes(book TEXT, chapter INT, verse INT, text TEXT, updated TEXT, PRIMARY KEY(book,chapter,verse));
            CREATE TABLE IF NOT EXISTS read_chapters(book TEXT, chapter INT, read_at TEXT, PRIMARY KEY(book,chapter));
            CREATE TABLE IF NOT EXISTS folders(id INTEGER PRIMARY KEY, name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS marks(id INTEGER PRIMARY KEY, translation TEXT, book TEXT, chapter INT, verse INT,
                start_off INT, end_off INT, text TEXT, color TEXT, note TEXT, folder_id INT, created TEXT);
            CREATE INDEX IF NOT EXISTS marks_pos ON marks(book, chapter);
            CREATE TABLE IF NOT EXISTS mark_tags(mark_id INT, tag TEXT, PRIMARY KEY(mark_id, tag));
            CREATE TABLE IF NOT EXISTS queue(id INTEGER PRIMARY KEY, book TEXT, chapter INT, verse INT, label TEXT);
            CREATE TABLE IF NOT EXISTS documents(id INTEGER PRIMARY KEY, title TEXT NOT NULL, body TEXT, path TEXT, template INT, created TEXT, updated TEXT);
            CREATE TABLE IF NOT EXISTS doc_tags(doc_id INT, tag TEXT, PRIMARY KEY(doc_id, tag));
            CREATE TABLE IF NOT EXISTS todos(id INTEGER PRIMARY KEY, text TEXT, done INT, book TEXT, chapter INT, verse INT, created TEXT);
            CREATE TABLE IF NOT EXISTS my_xrefs(id INTEGER PRIMARY KEY, fbook TEXT, fchapter INT, fverse INT, tbook TEXT, tchapter INT, tverse INT, tend INT, note TEXT, created TEXT);
            CREATE TABLE IF NOT EXISTS hidden_xrefs(id INTEGER PRIMARY KEY, fbook TEXT, fchapter INT, fverse INT, tbook TEXT, tchapter INT, tverse INT, hidden TEXT);
            CREATE TABLE IF NOT EXISTS bookmarks(id INTEGER PRIMARY KEY, book TEXT, chapter INT, verse INT, text TEXT, created TEXT, UNIQUE(book, chapter, verse));
            CREATE TABLE IF NOT EXISTS last_position(id INTEGER PRIMARY KEY CHECK(id=1), book TEXT, chapter INT);
            CREATE TABLE IF NOT EXISTS prayers(id INTEGER PRIMARY KEY, text TEXT, book TEXT, chapter INT, verse INT, created TEXT, answered TEXT, note TEXT);
            CREATE TABLE IF NOT EXISTS headings(id INTEGER PRIMARY KEY, book TEXT, chapter INT, verse INT, text TEXT NOT NULL, level INT, created TEXT);
            CREATE INDEX IF NOT EXISTS headings_pos ON headings(book, chapter);
            """);
        // a mark can run over several verses (older vaults are migrated here; nothing is rewritten, the new column is empty for the old marks)
        if (Query("SELECT 1 FROM pragma_table_info('marks') WHERE name='end_verse'", _ => { }, _ => 1).Count == 0)
            Exec("ALTER TABLE marks ADD COLUMN end_verse INT");
        // an entry of the Merkliste can be several verses (9–15); older vaults and older versions keep the first verse only
        if (Query("SELECT 1 FROM pragma_table_info('bookmarks') WHERE name='end_verse'", _ => { }, _ => 1).Count == 0)
            Exec("ALTER TABLE bookmarks ADD COLUMN end_verse INT");
        // documents can live in the same folders as marks (added later; older vaults are migrated here)
        // notes can be put into folders as well (older vaults are migrated here)
        if (Query("SELECT 1 FROM pragma_table_info('notes') WHERE name='folder_id'", _ => { }, _ => 1).Count == 0)
            Exec("ALTER TABLE notes ADD COLUMN folder_id INT");
        if (Query("SELECT 1 FROM pragma_table_info('documents') WHERE name='folder_id'", _ => { }, _ => 1).Count == 0)
            Exec("ALTER TABLE documents ADD COLUMN folder_id INT");
        // folders can lie in folders (the explorer of the marks; older vaults keep all folders at the top)
        if (Query("SELECT 1 FROM pragma_table_info('folders') WHERE name='parent_id'", _ => { }, _ => 1).Count == 0)
            Exec("ALTER TABLE folders ADD COLUMN parent_id INT");
        // the checklist got sub-tasks, a due date and an order of its own
        foreach (var (column, type) in new[] { ("parent_id", "INT"), ("due", "TEXT"), ("pos", "INT") })
            if (Query($"SELECT 1 FROM pragma_table_info('todos') WHERE name='{column}'", _ => { }, _ => 1).Count == 0)
                Exec($"ALTER TABLE todos ADD COLUMN {column} {type}");
        InitTrash();
        InitMoves();
        InitVersions();   // after the trash: versions of documents that left the trash go too
        Exec("CREATE TABLE IF NOT EXISTS mark_places(mark_id INT, translation TEXT, verse INT, start_off INT, end_off INT, PRIMARY KEY(mark_id, translation, verse))");   // a place corrected by hand
        Exec("CREATE TABLE IF NOT EXISTS doc_seq(high INTEGER NOT NULL)");
        InitImages();
        InitVoice();
        Exec("CREATE TABLE IF NOT EXISTS studies(id INTEGER PRIMARY KEY, day TEXT NOT NULL, title TEXT NOT NULL, passages TEXT, notes TEXT, questions TEXT, created TEXT)");
        InitReadingPaths();
        InitCanvas();
        InitKeywords();
        InitThoughts();
        Exec("CREATE TABLE IF NOT EXISTS material_marks(id INTEGER PRIMARY KEY, path TEXT NOT NULL, name TEXT NOT NULL, block INT, start_off INT, text TEXT NOT NULL, color TEXT, note TEXT, created TEXT)");
        InitMaterialSync();
        // links from older versions lead by title: they get the number of their document
        try
        {
            using var con = Open();
            using var tx = con.BeginTransaction();
            NumberAllLinks(con);
            tx.Commit();
        }
        catch (SqliteException) { /* the links still work by their titles; tried again next time */ }
    }

    /// <summary>
    /// A vault from before the marks over several verses is copied once (through SQLite, so the copy is consistent) before it is changed: whoever
    /// tries a new version on real data can always go back. The copy stays next to the vault as <c>vault.db.vor-Mehrvers.bak</c>.
    /// </summary>
    void KeepCopyBeforeMigration(string dbPath)
    {
        try
        {
            var copy = dbPath + ".vor-Mehrvers.bak";
            if (!File.Exists(dbPath) || File.Exists(copy)) return;
            var hasMarks = Query("SELECT 1 FROM sqlite_master WHERE type='table' AND name='marks'", _ => { }, _ => 1).Count > 0;
            if (!hasMarks || Query("SELECT 1 FROM pragma_table_info('marks') WHERE name='end_verse'", _ => { }, _ => 1).Count > 0) return;
            using var source = Open();
            using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy }.ToString());
            target.Open();
            source.BackupDatabase(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException) { /* the copy is a precaution; the vault opens either way */ }
    }

    // ---- reading progress -------------------------------------------------------------------------------------------

    /// <summary>Where the user last read in this vault (shown as "continue" on the start page); null in a vault never read in.</summary>
    public (string Book, int Chapter)? GetLastPosition() =>
        Query("SELECT book,chapter FROM last_position WHERE id=1", _ => { }, r => (r.GetString(0), r.GetInt32(1))).Cast<(string, int)?>().FirstOrDefault();

    public void SetLastPosition(string book, int chapter) =>
        Exec("INSERT OR REPLACE INTO last_position(id,book,chapter) VALUES(1,$b,$c)", c => { c.Parameters.AddWithValue("$b", book); c.Parameters.AddWithValue("$c", chapter); });

    /// <summary>
    /// The list of read chapters shared by all vaults. When set, "read" is not stored in this vault but there; null (a guest vault, the phone app)
    /// keeps it in the vault itself.
    /// </summary>
    public ReadStore? SharedRead { get; init; }

    public HashSet<(string Book, int Chapter)> GetReadChapters() => SharedRead is { } s ? s.Chapters() :
        Query("SELECT book,chapter FROM read_chapters", _ => { }, r => (r.GetString(0), r.GetInt32(1))).ToHashSet();

    /// <summary>When each chapter was marked as read (local time); chapters from older vaults without a date are left out.</summary>
    public List<(string Book, int Chapter, DateTime At)> GetReadDates() => SharedRead is { } s ? s.Dates() :
        Query("SELECT book,chapter,read_at FROM read_chapters WHERE read_at IS NOT NULL", _ => { },
            r => (r.GetString(0), r.GetInt32(1), DateTime.TryParse(r.GetString(2), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime() : DateTime.MinValue))
        .Where(x => x.Item3 != DateTime.MinValue).ToList();

    /// <summary>Marks chapters of one book as read (or unread) in one transaction.</summary>
    public void SetRead(string book, IEnumerable<int> chapters, bool read)
    {
        if (SharedRead is { } shared) { shared.Set(book, chapters, read); return; }
        using var con = Open();
        using var tx = con.BeginTransaction();
        using var cmd = con.CreateCommand();
        cmd.CommandText = read ? "INSERT OR IGNORE INTO read_chapters VALUES($b,$c,$t)" : "DELETE FROM read_chapters WHERE book=$b AND chapter=$c";
        cmd.Parameters.AddWithValue("$b", book);
        var pc = cmd.Parameters.Add("$c", SqliteType.Integer);
        if (read) cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        foreach (var c in chapters) { pc.Value = c; cmd.ExecuteNonQuery(); }
        tx.Commit();
    }

    // ---- notes ------------------------------------------------------------------------------------------------------

    public List<Note> GetNotes() =>
        Query("SELECT book,chapter,verse,text,folder_id FROM notes ORDER BY book,chapter,verse", _ => { },
            r => new Note(new VerseRef(r.GetString(0), r.GetInt32(1), r.GetInt32(2)), r.GetString(3), r.IsDBNull(4) ? null : r.GetInt64(4)));

    /// <summary>The note on one verse, or null: one row instead of all notes (it is read on every click on a verse).</summary>
    public Note? GetNote(VerseRef v) =>
        Query("SELECT book,chapter,verse,text,folder_id FROM notes WHERE book=$b AND chapter=$c AND verse=$v", c => { c.Parameters.AddWithValue("$b", v.Book); c.Parameters.AddWithValue("$c", v.Chapter); c.Parameters.AddWithValue("$v", v.Verse); },
            r => new Note(new VerseRef(r.GetString(0), r.GetInt32(1), r.GetInt32(2)), r.GetString(3), r.IsDBNull(4) ? null : r.GetInt64(4))).FirstOrDefault();

    /// <summary>Saves the note; empty text deletes it. The folder of an existing note stays as it is.</summary>
    public void SetNote(VerseRef v, string text)
    {
        void P(SqliteCommand c) { c.Parameters.AddWithValue("$b", v.Book); c.Parameters.AddWithValue("$c", v.Chapter); c.Parameters.AddWithValue("$v", v.Verse); }
        KeepNoteVersion(v, text);   // the note as it was, before it is overwritten or deleted
        if (string.IsNullOrWhiteSpace(text)) { Exec("DELETE FROM notes WHERE book=$b AND chapter=$c AND verse=$v", P); return; }
        Exec("INSERT INTO notes(book,chapter,verse,text,updated) VALUES($b,$c,$v,$x,$t) ON CONFLICT(book,chapter,verse) DO UPDATE SET text=excluded.text, updated=excluded.updated",
            c => { P(c); c.Parameters.AddWithValue("$x", text); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o")); });
    }

    /// <summary>Puts a note into a folder (null = out of every folder).</summary>
    public void SetNoteFolder(VerseRef v, long? folderId)
    {
        var note = GetNote(v);
        Exec("UPDATE notes SET folder_id=$f WHERE book=$b AND chapter=$c AND verse=$v", c =>
        {
            c.Parameters.AddWithValue("$f", (object?)folderId ?? DBNull.Value);
            c.Parameters.AddWithValue("$b", v.Book); c.Parameters.AddWithValue("$c", v.Chapter); c.Parameters.AddWithValue("$v", v.Verse);
        });
        if (note is not null) GrowPaths(note.FolderId, folderId, v.Book, v.Chapter, v.Verse, v.Verse);
    }

    // ---- folders ----------------------------------------------------------------------------------------------------

    public List<Folder> GetFolders() => Query("SELECT id,name,parent_id FROM folders ORDER BY name COLLATE NOCASE", _ => { }, r => new Folder(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt64(2)));

    /// <summary>Puts a folder into another one (null = to the top). A folder can not go into itself or into one of its own sub-folders.</summary>
    public bool SetFolderParent(long id, long? parentId)
    {
        if (parentId is long p)
        {
            var parents = GetFolders().ToDictionary(f => f.Id, f => f.ParentId);
            for (long? at = p; at is long a; at = parents.GetValueOrDefault(a)) if (a == id) return false;
        }
        KeepPathFolders(() => Exec("UPDATE folders SET parent_id=$p WHERE id=$i", c => { c.Parameters.AddWithValue("$p", (object?)parentId ?? DBNull.Value); c.Parameters.AddWithValue("$i", id); }));
        return true;
    }

    /// <summary>Moves a mark into a folder (null = out of every folder) without touching anything else.</summary>
    public void SetMarkFolder(long markId, long? folderId)
    {
        var before = MarkFolder(markId);
        Exec("UPDATE marks SET folder_id=$f WHERE id=$i", c => { c.Parameters.AddWithValue("$f", (object?)folderId ?? DBNull.Value); c.Parameters.AddWithValue("$i", markId); });
        GrowPathsWithMark(markId, before);
    }

    public long AddFolder(string name)
    {
        using var con = Open(); using var cmd = con.CreateCommand();
        cmd.CommandText = "INSERT INTO folders(name) VALUES($n); SELECT last_insert_rowid()";
        cmd.Parameters.AddWithValue("$n", name.Trim());
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>Brings a deleted folder back, with its old id when that is still free (else with a new one); returns the id it got.</summary>
    public long RestoreFolder(long id, string name, long? parentId)
    {
        var taken = Query("SELECT 1 FROM folders WHERE id=$i", c => c.Parameters.AddWithValue("$i", id), _ => 1).Count > 0;
        if (taken) { var made = AddFolder(name); SetFolderParent(made, parentId); return made; }
        Exec("INSERT INTO folders(id,name,parent_id) VALUES($i,$n,$p)", c =>
        {
            c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$n", name.Trim()); c.Parameters.AddWithValue("$p", (object?)parentId ?? DBNull.Value);
        });
        return id;
    }

    public void RenameFolder(long id, string name) => KeepPathFolders(() =>
        Exec("UPDATE folders SET name=$n WHERE id=$i", c => { c.Parameters.AddWithValue("$n", name.Trim()); c.Parameters.AddWithValue("$i", id); }));

    /// <summary>Moves a document into a folder (null = out of every folder) without touching anything else.</summary>
    public void SetDocumentFolder(long documentId, long? folderId) =>
        Exec("UPDATE documents SET folder_id=$f WHERE id=$i", c => { c.Parameters.AddWithValue("$f", (object?)folderId ?? DBNull.Value); c.Parameters.AddWithValue("$i", documentId); });

    /// <summary>Deletes the folder; its marks and documents are kept (without folder), its sub-folders move up one level.</summary>
    public void DeleteFolder(long id) => KeepPathFolders(() => InTransaction(id,
        "UPDATE folders SET parent_id=(SELECT parent_id FROM folders WHERE id=$i) WHERE parent_id=$i",
        "UPDATE marks SET folder_id=NULL WHERE folder_id=$i", "UPDATE documents SET folder_id=NULL WHERE folder_id=$i",
        "UPDATE notes SET folder_id=NULL WHERE folder_id=$i", "DELETE FROM folders WHERE id=$i"));

    /// <summary>Several statements about one id, all or none (a crash in between must not leave half of a change).</summary>
    void InTransaction(long id, params string[] statements)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var sql in statements)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$i", id);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    // ---- marks ------------------------------------------------------------------------------------------------------

    public long AddMark(string translationId, VerseRef r, int start, int end, string text, string color, string note, long? folderId, IEnumerable<string> tags, int endVerse = 0)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            INSERT INTO marks(translation,book,chapter,verse,start_off,end_off,text,color,note,folder_id,created,end_verse)
            VALUES($tr,$b,$c,$v,$s,$e,$x,$col,$n,$f,$t,$ev); SELECT last_insert_rowid()
            """;
        cmd.Parameters.AddWithValue("$ev", endVerse > r.Verse ? endVerse : DBNull.Value);
        cmd.Parameters.AddWithValue("$tr", translationId); cmd.Parameters.AddWithValue("$b", r.Book);
        cmd.Parameters.AddWithValue("$c", r.Chapter); cmd.Parameters.AddWithValue("$v", r.Verse);
        cmd.Parameters.AddWithValue("$s", start); cmd.Parameters.AddWithValue("$e", end);
        cmd.Parameters.AddWithValue("$x", text); cmd.Parameters.AddWithValue("$col", color); cmd.Parameters.AddWithValue("$n", note);
        cmd.Parameters.AddWithValue("$f", (object?)folderId ?? DBNull.Value); cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        var id = (long)cmd.ExecuteScalar()!;
        SetTags(con, id, tags);
        tx.Commit();
        GrowPaths(null, folderId, r.Book, r.Chapter, r.Verse, endVerse);
        return id;
    }

    /// <summary>Moves a mark to other offsets in the verse text (after the text of its translation was imported again).</summary>
    public void SetMarkRange(long id, int start, int end) =>
        Exec("UPDATE marks SET start_off=$s, end_off=$e WHERE id=$i", c => { c.Parameters.AddWithValue("$s", start); c.Parameters.AddWithValue("$e", end); c.Parameters.AddWithValue("$i", id); });

    public void UpdateMark(long id, string color, string note, long? folderId, IEnumerable<string> tags)
    {
        var before = MarkFolder(id);
        UpdateMarkRow(id, color, note, folderId, tags);
        GrowPathsWithMark(id, before);
    }

    void UpdateMarkRow(long id, string color, string note, long? folderId, IEnumerable<string> tags)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "UPDATE marks SET color=$c, note=$n, folder_id=$f WHERE id=$i";
            cmd.Parameters.AddWithValue("$c", color); cmd.Parameters.AddWithValue("$n", note);
            cmd.Parameters.AddWithValue("$f", (object?)folderId ?? DBNull.Value); cmd.Parameters.AddWithValue("$i", id);
            cmd.ExecuteNonQuery();
        }
        SetTags(con, id, tags);
        tx.Commit();
    }

    /// <summary>Brings a deleted mark back as it was, with its old id when that is still free; returns the id it got.</summary>
    public long RestoreMark(Mark m)
    {
        var made = AddMark(m.TranslationId, m.Ref, m.Start, m.End, m.Text, m.Color, m.Note, m.FolderId, m.Tags, m.EndVerse);
        var taken = Query("SELECT 1 FROM marks WHERE id=$i", c => c.Parameters.AddWithValue("$i", m.Id), _ => 1).Count > 0;
        if (taken) return made;
        Exec("UPDATE marks SET id=$o WHERE id=$n; UPDATE mark_tags SET mark_id=$o WHERE mark_id=$n", c => { c.Parameters.AddWithValue("$o", m.Id); c.Parameters.AddWithValue("$n", made); });
        return m.Id;
    }

    public void DeleteMark(long id) => InTransaction(id, "DELETE FROM mark_tags WHERE mark_id=$i", "DELETE FROM mark_places WHERE mark_id=$i", "DELETE FROM marks WHERE id=$i");

    /// <summary>Marks filtered by chapter, folder (<paramref name="noFolder"/> = only unfiled) and/or tag; in Bible order.</summary>
    public List<Mark> GetMarks(string? book = null, int? chapter = null, long? folderId = null, bool noFolder = false, string? tag = null)
    {
        var where = new List<string>();
        if (book is not null) where.Add("book=$b");
        if (chapter is not null) where.Add("chapter=$c");
        if (folderId is not null) where.Add("folder_id=$f");
        if (noFolder) where.Add("folder_id IS NULL");
        if (tag is not null) where.Add("id IN (SELECT mark_id FROM mark_tags WHERE tag=$t)");
        var tags = Query("SELECT mark_id,tag FROM mark_tags ORDER BY tag", _ => { }, r => (Id: r.GetInt64(0), Tag: r.GetString(1)))
            .ToLookup(x => x.Id, x => x.Tag);
        return Query($"SELECT id,translation,book,chapter,verse,start_off,end_off,text,color,note,folder_id,end_verse FROM marks {(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")} ORDER BY rowid",
            c =>
            {
                if (book is not null) c.Parameters.AddWithValue("$b", book);
                if (chapter is not null) c.Parameters.AddWithValue("$c", chapter);
                if (folderId is not null) c.Parameters.AddWithValue("$f", folderId);
                if (tag is not null) c.Parameters.AddWithValue("$t", tag);
            },
            r => new Mark(r.GetInt64(0), r.GetString(1), new VerseRef(r.GetString(2), r.GetInt32(3), r.GetInt32(4)), r.GetInt32(5), r.GetInt32(6),
                r.GetString(7), r.GetString(8), r.GetString(9), r.IsDBNull(10) ? null : r.GetInt64(10), tags[r.GetInt64(0)].ToList(), r.IsDBNull(11) ? 0 : r.GetInt32(11)));
    }

    /// <summary>Recolors several marks in one step (all or none).</summary>
    public void RecolorMarks(IEnumerable<long> ids, string color)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var id in ids)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = "UPDATE marks SET color=$c WHERE id=$i";
            cmd.Parameters.AddWithValue("$c", color); cmd.Parameters.AddWithValue("$i", id);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    /// <summary>Deletes several marks in one step (all or none).</summary>
    public void DeleteMarks(IEnumerable<long> ids)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var id in ids)
            foreach (var sql in new[] { "DELETE FROM mark_tags WHERE mark_id=$i", "DELETE FROM mark_places WHERE mark_id=$i", "DELETE FROM marks WHERE id=$i" })
            {
                using var cmd = con.CreateCommand();
                cmd.CommandText = sql; cmd.Parameters.AddWithValue("$i", id);
                cmd.ExecuteNonQuery();
            }
        tx.Commit();
    }

    // ---- own headings ------------------------------------------------------------------------------------------------

    public List<Heading> GetHeadings(string? book = null, int? chapter = null) =>
        Query("SELECT id,book,chapter,verse,text,level FROM headings WHERE ($b IS NULL OR book=$b) AND ($c IS NULL OR chapter=$c) ORDER BY book,chapter,verse,id",
            c => { c.Parameters.AddWithValue("$b", (object?)book ?? DBNull.Value); c.Parameters.AddWithValue("$c", (object?)chapter ?? DBNull.Value); },
            r => new Heading(r.GetInt64(0), new VerseRef(r.GetString(1), r.GetInt32(2), r.GetInt32(3)), r.GetString(4), r.IsDBNull(5) ? 1 : r.GetInt32(5)));

    public long AddHeading(VerseRef before, string text, int level = 1)
    {
        using var con = Open(); using var cmd = con.CreateCommand();
        cmd.CommandText = "INSERT INTO headings(book,chapter,verse,text,level,created) VALUES($b,$c,$v,$x,$l,$t); SELECT last_insert_rowid()";
        cmd.Parameters.AddWithValue("$b", before.Book); cmd.Parameters.AddWithValue("$c", before.Chapter); cmd.Parameters.AddWithValue("$v", before.Verse);
        cmd.Parameters.AddWithValue("$x", text.Trim()); cmd.Parameters.AddWithValue("$l", Math.Clamp(level, 1, 3)); cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        return (long)cmd.ExecuteScalar()!;
    }

    public void UpdateHeading(long id, string text, int level) =>
        Exec("UPDATE headings SET text=$x, level=$l WHERE id=$i", c => { c.Parameters.AddWithValue("$x", text.Trim()); c.Parameters.AddWithValue("$l", Math.Clamp(level, 1, 3)); c.Parameters.AddWithValue("$i", id); });

    public void DeleteHeading(long id) => Exec("DELETE FROM headings WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));

    // ---- marks and notes in the materials ------------------------------------------------------------------------------

    /// <summary>
    /// The marks of a file: those made at this path, and those of a file with the same name that is not there (it was moved, or the mark was made
    /// on another device, where the file lies elsewhere).
    /// </summary>
    public List<MaterialMark> GetMaterialMarks(string path)
    {
        var all = Query("SELECT id,path,block,start_off,text,color,note,created FROM material_marks WHERE name=$n COLLATE NOCASE ORDER BY block,start_off",
            c => c.Parameters.AddWithValue("$n", AnyPath.FileName(path)), ReadMaterialMark);
        return all.Where(m => string.Equals(m.Path, path, StringComparison.OrdinalIgnoreCase) || !File.Exists(m.Path)).ToList();
    }

    public List<MaterialMark> GetAllMaterialMarks() =>
        Query("SELECT id,path,block,start_off,text,color,note,created FROM material_marks ORDER BY path,block,start_off", _ => { }, ReadMaterialMark);

    static MaterialMark ReadMaterialMark(Microsoft.Data.Sqlite.SqliteDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? 0 : r.GetInt32(2), r.IsDBNull(3) ? 0 : r.GetInt32(3), r.GetString(4),
            r.IsDBNull(5) ? "" : r.GetString(5), r.IsDBNull(6) ? "" : r.GetString(6), DateTime.TryParse(r.IsDBNull(7) ? "" : r.GetString(7), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t : DateTime.MinValue);

    public long AddMaterialMark(string path, int block, int start, string text, string color, string note = "")
    {
        // the same words marked again: the mark there takes the new color (two of them would never be the same on the other devices)
        var name = AnyPath.FileName(path);
        if (GetAllMaterialMarks().FirstOrDefault(m => m.Block == block && m.Start == start && m.Text == text && string.Equals(m.FileName, name, StringComparison.OrdinalIgnoreCase)) is { } same)
        {
            UpdateMaterialMark(same.Id, color, note.Length > 0 ? note : same.Note);
            return same.Id;
        }
        var now = DateTime.UtcNow.ToString("o");
        return InsertMaterialMark(path, block, start, text, color, note, now, now);
    }

    long InsertMaterialMark(string path, int block, int start, string text, string color, string note, string created, string changed)
    {
        using var con = Open(); using var cmd = con.CreateCommand();
        cmd.CommandText = "INSERT INTO material_marks(path,name,block,start_off,text,color,note,created,changed) VALUES($p,$n,$b,$s,$x,$c,$o,$t,$g); SELECT last_insert_rowid()";
        cmd.Parameters.AddWithValue("$p", path); cmd.Parameters.AddWithValue("$n", AnyPath.FileName(path));
        cmd.Parameters.AddWithValue("$b", block); cmd.Parameters.AddWithValue("$s", start); cmd.Parameters.AddWithValue("$x", text);
        cmd.Parameters.AddWithValue("$c", color); cmd.Parameters.AddWithValue("$o", note); cmd.Parameters.AddWithValue("$t", created); cmd.Parameters.AddWithValue("$g", changed);
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>
    /// A mark was found at another place (the file changed or moved): it is kept there from now on. When its place in the text changed, the old place
    /// is noted as gone, so the other devices do not keep a second copy of it there.
    /// </summary>
    public void MoveMaterialMark(long id, string path, int block, int start)
    {
        // only a new place in the text makes it a new mark for the other devices (a file found at another path is the same mark: a deletion elsewhere still counts)
        var moved = GetAllMaterialMarks().FirstOrDefault(m => m.Id == id) is { } old && (old.Block != block || old.Start != start || !string.Equals(old.FileName, AnyPath.FileName(path), StringComparison.OrdinalIgnoreCase));
        if (moved) NoteMaterialGone(GetAllMaterialMarks().First(m => m.Id == id));
        Exec($"UPDATE material_marks SET path=$p, name=$n, block=$b, start_off=$s{(moved ? ", created=$t" : "")} WHERE id=$i", c =>
        {
            c.Parameters.AddWithValue("$p", path); c.Parameters.AddWithValue("$n", AnyPath.FileName(path));
            c.Parameters.AddWithValue("$b", block); c.Parameters.AddWithValue("$s", start); c.Parameters.AddWithValue("$i", id);
            c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        });
    }

    public void UpdateMaterialMark(long id, string color, string note) =>
        Exec("UPDATE material_marks SET color=$c, note=$o, changed=$g WHERE id=$i", c =>
        {
            c.Parameters.AddWithValue("$c", color); c.Parameters.AddWithValue("$o", note); c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$g", DateTime.UtcNow.ToString("o"));
        });

    /// <summary>Deletes the mark; a note that it is gone stays behind, so it goes on the other devices too and does not come back from them.</summary>
    public void DeleteMaterialMark(long id)
    {
        if (GetAllMaterialMarks().FirstOrDefault(m => m.Id == id) is { } old) NoteMaterialGone(old);
        Exec("DELETE FROM material_marks WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));
    }

    public List<(string Tag, int Count)> GetTags() =>
        Query("SELECT tag, COUNT(*) FROM mark_tags GROUP BY tag ORDER BY tag COLLATE NOCASE", _ => { }, r => (r.GetString(0), r.GetInt32(1)));

    static void SetTags(SqliteConnection con, long markId, IEnumerable<string> tags)
    {
        using (var del = con.CreateCommand())
        {
            del.CommandText = "DELETE FROM mark_tags WHERE mark_id=$i";
            del.Parameters.AddWithValue("$i", markId);
            del.ExecuteNonQuery();
        }
        foreach (var tag in tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var ins = con.CreateCommand();
            ins.CommandText = "INSERT OR IGNORE INTO mark_tags VALUES($i,$t)";
            ins.Parameters.AddWithValue("$i", markId); ins.Parameters.AddWithValue("$t", tag);
            ins.ExecuteNonQuery();
        }
    }

    // ---- own cross references ---------------------------------------------------------------------------------------

    /// <summary>A cross reference the user wrote: from a verse to a verse or passage (To … EndVerse), with an optional note.</summary>
    public List<MyXref> GetMyXrefs(string? book = null, int? chapter = null) =>
        Query("SELECT id,fbook,fchapter,fverse,tbook,tchapter,tverse,tend,note FROM my_xrefs WHERE ($b IS NULL OR (fbook=$b AND fchapter=$c) OR (tbook=$b AND tchapter=$c)) ORDER BY id",
            c => { c.Parameters.AddWithValue("$b", (object?)book ?? DBNull.Value); c.Parameters.AddWithValue("$c", (object?)chapter ?? DBNull.Value); },
            r => new MyXref(r.GetInt64(0), new VerseRef(r.GetString(1), r.GetInt32(2), r.GetInt32(3)), new VerseRef(r.GetString(4), r.GetInt32(5), r.GetInt32(6)), r.GetInt32(7), r.IsDBNull(8) ? "" : r.GetString(8)));

    public void AddMyXref(VerseRef from, VerseRef to, int endVerse, string note)
    {
        if (GetMyXrefs(from.Book, from.Chapter).Any(x => x.From == from && x.To == to && x.EndVerse == endVerse)) return;
        Exec("INSERT INTO my_xrefs(fbook,fchapter,fverse,tbook,tchapter,tverse,tend,note,created) VALUES($fb,$fc,$fv,$tb,$tc,$tv,$te,$n,$t)", c =>
        {
            c.Parameters.AddWithValue("$fb", from.Book); c.Parameters.AddWithValue("$fc", from.Chapter); c.Parameters.AddWithValue("$fv", from.Verse);
            c.Parameters.AddWithValue("$tb", to.Book); c.Parameters.AddWithValue("$tc", to.Chapter); c.Parameters.AddWithValue("$tv", to.Verse);
            c.Parameters.AddWithValue("$te", Math.Max(to.Verse, endVerse)); c.Parameters.AddWithValue("$n", note); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        });
    }

    public void DeleteMyXref(long id) => Exec("DELETE FROM my_xrefs WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));

    // ---- hidden cross references ------------------------------------------------------------------------------------

    public List<HiddenXref> GetHiddenXrefs() =>
        Query("SELECT id,fbook,fchapter,fverse,tbook,tchapter,tverse FROM hidden_xrefs ORDER BY id", _ => { },
            r => new HiddenXref(r.GetInt64(0), new VerseRef(r.GetString(1), r.GetInt32(2), r.GetInt32(3)), new VerseRef(r.GetString(4), r.GetInt32(5), r.GetInt32(6))));

    /// <summary>Hides the pair for good (once; the other direction counts as the same pair).</summary>
    public void HideXref(VerseRef from, VerseRef to)
    {
        if (GetHiddenXrefs().Any(h => (h.From == from && h.To == to) || (h.From == to && h.To == from))) return;
        Exec("INSERT INTO hidden_xrefs(fbook,fchapter,fverse,tbook,tchapter,tverse,hidden) VALUES($fb,$fc,$fv,$tb,$tc,$tv,$t)", c =>
        {
            c.Parameters.AddWithValue("$fb", from.Book); c.Parameters.AddWithValue("$fc", from.Chapter); c.Parameters.AddWithValue("$fv", from.Verse);
            c.Parameters.AddWithValue("$tb", to.Book); c.Parameters.AddWithValue("$tc", to.Chapter); c.Parameters.AddWithValue("$tv", to.Verse);
            c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        });
    }

    public void UnhideXref(long id) => Exec("DELETE FROM hidden_xrefs WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));

    // ---- bookmarks: a plain list of verses to jump back to (no notes, colors or folders) -----------------------------------

    public List<Bookmark> GetBookmarks() =>
        Query("SELECT id,book,chapter,verse,text,created,end_verse FROM bookmarks ORDER BY id DESC", _ => { },
            r => new Bookmark(r.GetInt64(0), new VerseRef(r.GetString(1), r.GetInt32(2), r.GetInt32(3)), r.IsDBNull(4) ? "" : r.GetString(4), r.IsDBNull(5) ? "" : r.GetString(5),
                r.IsDBNull(6) ? 0 : r.GetInt32(6)));

    List<Bookmark> ChapterBookmarks(string book, int chapter) => GetBookmarks().Where(b => b.Ref.Book == book && b.Ref.Chapter == chapter).ToList();

    /// <summary>Every verse of the chapter that is on the Merkliste, also the verses inside a remembered range.</summary>
    public HashSet<int> GetBookmarkedVerses(string book, int chapter) =>
        ChapterBookmarks(book, chapter).Where(b => !b.IsChapter).SelectMany(b => Enumerable.Range(b.Ref.Verse, b.Last - b.Ref.Verse + 1)).ToHashSet();

    /// <summary>
    /// Bookmarks the verse, or removes the entry it belongs to if it is on the Merkliste already (also a range like 9–15 that holds it).
    /// Returns true if it is bookmarked now.
    /// </summary>
    public bool ToggleBookmark(VerseRef v, string text) => ToggleBookmarks(v.Book, v.Chapter, [(v.Verse, v.Verse, text)]);

    /// <summary>
    /// Remembers verses as whole passages: each (first, last) is ONE entry, so 9–15 is one entry and not seven. If all of them are remembered
    /// exactly like this already, they are removed instead (a second press takes them off again). An entry that lies completely inside a new passage
    /// goes, because the passage holds it now (verse 12 alone, then 9–15). Returns true if the passages are remembered now.
    /// </summary>
    public bool ToggleBookmarks(string book, int chapter, IReadOnlyList<(int First, int Last, string Text)> passages)
    {
        if (passages.Count == 0) return false;
        var have = ChapterBookmarks(book, chapter);
        if (passages.Count == 1 && passages[0].First == passages[0].Last)
        {
            // one verse: the entry that holds it goes, whether it is the verse alone or a range around it
            if (have.FirstOrDefault(b => b.Covers(book, chapter, passages[0].First)) is { } hit) { RemoveBookmark(hit.Id); return false; }
        }
        else if (passages.All(p => have.Any(b => b.Ref.Verse == p.First && b.Last == p.Last)))
        {
            foreach (var p in passages) foreach (var b in have.Where(b => b.Ref.Verse == p.First && b.Last == p.Last)) RemoveBookmark(b.Id);
            return false;
        }
        var now = DateTime.UtcNow.ToString("o");
        foreach (var p in passages)
        {
            foreach (var b in have.Where(b => (b.Ref.Verse >= p.First && b.Last <= p.Last) || b.Ref.Verse == p.First)) RemoveBookmark(b.Id);   // one entry per first verse
            Exec("INSERT INTO bookmarks(book,chapter,verse,text,created,end_verse) VALUES($b,$c,$v,$t,$d,$e)", c =>
            {
                Bind(c, new VerseRef(book, chapter, p.First)); c.Parameters.AddWithValue("$t", p.Text); c.Parameters.AddWithValue("$d", now);
                c.Parameters.AddWithValue("$e", p.Last > p.First ? p.Last : DBNull.Value);
            });
        }
        return true;
    }

    static void Bind(SqliteCommand c, VerseRef v) { c.Parameters.AddWithValue("$b", v.Book); c.Parameters.AddWithValue("$c", v.Chapter); c.Parameters.AddWithValue("$v", v.Verse); }

    /// <summary>Whether the whole chapter is on the Merkliste (to read it later).</summary>
    public bool IsChapterBookmarked(string book, int chapter) =>
        Query("SELECT 1 FROM bookmarks WHERE book=$b AND chapter=$c AND verse=0", c => Bind(c, VerseRef.WholeChapter(book, chapter)), _ => 1).Count > 0;

    /// <summary>
    /// Remembers the whole chapter as one entry, or takes it off again. It lives on "verse 0" of the chapter (like the note on a whole chapter),
    /// so the sync, the backup and older versions need nothing new; the remembered verses of the chapter stay as they are.
    /// Returns true if the chapter is remembered now.
    /// </summary>
    public bool ToggleChapterBookmark(string book, int chapter, string text)
    {
        var r = VerseRef.WholeChapter(book, chapter);
        if (IsChapterBookmarked(book, chapter)) { Exec("DELETE FROM bookmarks WHERE book=$b AND chapter=$c AND verse=0", c => Bind(c, r)); return false; }
        Exec("INSERT INTO bookmarks(book,chapter,verse,text,created) VALUES($b,$c,$v,$t,$d)", c =>
        {
            Bind(c, r); c.Parameters.AddWithValue("$t", text); c.Parameters.AddWithValue("$d", DateTime.UtcNow.ToString("o"));
        });
        return true;
    }

    public void RemoveBookmark(long id) => Exec("DELETE FROM bookmarks WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));

    // ---- delete everything in this vault ---------------------------------------------------------------------------------------

    /// <summary>
    /// Empties the vault completely (notes, highlights, own headings, folders, documents and their pictures, marks in the materials, lists, prayers,
    /// reading progress (the shared list too), and what waits in the trash). Cannot be undone.
    /// </summary>
    public void Wipe()
    {
        InTransaction(0, [.. new[] { "notes", "read_chapters", "folders", "marks", "mark_tags", "queue", "documents", "doc_tags", "todos", "my_xrefs", "hidden_xrefs", "prayers", "bookmarks", "last_position", "headings", "mark_places", "studies", "reading_paths", "trash", "material_marks", "material_gone", "images", "voice_notes", "canvases", "canvas_cards", "canvas_arrows", "thoughts", "thought_lines", "keywords", "versions", "moved_out" }
            .Select(table => $"DELETE FROM {table}")]);
        SharedRead?.Clear();
    }

    // ---- queue ------------------------------------------------------------------------------------------------------

    public List<QueueItem> GetQueue() =>
        Query("SELECT id,book,chapter,verse,label FROM queue ORDER BY id", _ => { },
            r => new QueueItem(r.GetInt64(0), new VerseRef(r.GetString(1), r.GetInt32(2), r.GetInt32(3)), r.GetString(4)));

    public void AddToQueue(IEnumerable<(VerseRef Ref, string Label)> items)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var (r, label) in items)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = "INSERT INTO queue(book,chapter,verse,label) VALUES($b,$c,$v,$l)";
            cmd.Parameters.AddWithValue("$b", r.Book); cmd.Parameters.AddWithValue("$c", r.Chapter);
            cmd.Parameters.AddWithValue("$v", r.Verse); cmd.Parameters.AddWithValue("$l", label ?? "");
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void RemoveFromQueue(long id) => Exec("DELETE FROM queue WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));

    public void ClearQueue() => Exec("DELETE FROM queue");

    // ---- to-dos -----------------------------------------------------------------------------------------------------

    /// <summary>All lines in the order the user put them (older vaults have no order yet: then the order of creation counts).</summary>
    public List<TodoItem> GetTodos() =>
        Query("SELECT id,text,done,book,chapter,verse,parent_id,due,COALESCE(pos,id) FROM todos ORDER BY COALESCE(pos,id), id", _ => { },
            r => new TodoItem(r.GetInt64(0), r.GetString(1), r.GetInt32(2) != 0, r.IsDBNull(3) ? null : new VerseRef(r.GetString(3), r.GetInt32(4), r.GetInt32(5)),
                r.IsDBNull(6) ? null : r.GetInt64(6), !r.IsDBNull(7) && DateOnly.TryParseExact(r.GetString(7), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var due) ? due : null, r.GetInt64(8)));

    /// <summary>Adds a line at the end of its list (or of the sub-tasks of <paramref name="parentId"/>).</summary>
    public void AddTodo(string text, VerseRef? r, long? parentId = null, DateOnly? due = null) =>
        Exec("INSERT INTO todos(text,done,book,chapter,verse,created,parent_id,due,pos) VALUES($x,0,$b,$c,$v,$t,$p,$u,(SELECT COALESCE(MAX(COALESCE(pos,id)),0)+1 FROM todos))", c =>
        {
            c.Parameters.AddWithValue("$x", text.Trim());
            c.Parameters.AddWithValue("$b", r is { } v ? v.Book : DBNull.Value); c.Parameters.AddWithValue("$c", r is { } v2 ? v2.Chapter : DBNull.Value);
            c.Parameters.AddWithValue("$v", r is { } v3 ? v3.Verse : DBNull.Value); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
            c.Parameters.AddWithValue("$p", (object?)parentId ?? DBNull.Value);
            c.Parameters.AddWithValue("$u", due is { } d ? d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value);
        });

    /// <summary>Ticking a task ticks its sub-tasks too; taking the tick away leaves them as they are.</summary>
    public void SetTodoDone(long id, bool done) =>
        Exec("UPDATE todos SET done=$d WHERE id=$i OR (parent_id=$i AND $d=1)", c => { c.Parameters.AddWithValue("$d", done ? 1 : 0); c.Parameters.AddWithValue("$i", id); });

    public void SetTodoText(long id, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Exec("UPDATE todos SET text=$x WHERE id=$i", c => { c.Parameters.AddWithValue("$x", text.Trim()); c.Parameters.AddWithValue("$i", id); });
    }

    public void SetTodoDue(long id, DateOnly? due) =>
        Exec("UPDATE todos SET due=$u WHERE id=$i", c => { c.Parameters.AddWithValue("$u", due is { } d ? d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value); c.Parameters.AddWithValue("$i", id); });

    public void SetTodoRef(long id, VerseRef r) =>
        Exec("UPDATE todos SET book=$b,chapter=$c,verse=$v WHERE id=$i", c =>
        {
            c.Parameters.AddWithValue("$b", r.Book); c.Parameters.AddWithValue("$c", r.Chapter); c.Parameters.AddWithValue("$v", r.Verse); c.Parameters.AddWithValue("$i", id);
        });

    /// <summary>Moves a line one place up (-1) or down (+1) among the lines that are shown together with it (same parent, same state).</summary>
    public void MoveTodo(long id, int direction)
    {
        var all = GetTodos();
        if (all.FirstOrDefault(t => t.Id == id) is not { } me) return;
        var siblings = all.Where(t => t.ParentId == me.ParentId && t.Done == me.Done).ToList();
        var i = siblings.FindIndex(t => t.Id == id); var j = i + Math.Sign(direction);
        if (i < 0 || j < 0 || j >= siblings.Count) return;
        var places = siblings.Select(t => t.Pos).Order().ToList();   // the same set of places, handed out in the new order
        (siblings[i], siblings[j]) = (siblings[j], siblings[i]);
        using var con = Open(); using var tx = con.BeginTransaction(); using var cmd = con.CreateCommand();
        cmd.CommandText = "UPDATE todos SET pos=$p WHERE id=$i";
        var pp = cmd.Parameters.Add("$p", SqliteType.Integer); var pi = cmd.Parameters.Add("$i", SqliteType.Integer);
        for (var k = 0; k < siblings.Count; k++) { pp.Value = places[k]; pi.Value = siblings[k].Id; cmd.ExecuteNonQuery(); }
        tx.Commit();
    }

    /// <summary>Deletes a line together with its sub-tasks.</summary>
    public void DeleteTodo(long id) => Exec("DELETE FROM todos WHERE id=$i OR parent_id=$i", c => c.Parameters.AddWithValue("$i", id));

    /// <summary>
    /// Moves a to-do with its sub-tasks into another vault: text, tick, verse and date go along, it lands at the end of the list there and
    /// leaves this vault. A sub-task moves on its own as a task of its own. Returns false when the to-do is not here (or the target is this vault).
    /// </summary>
    public bool MoveTodoTo(VaultStore target, long id)
    {
        if (ReferenceEquals(target, this)) return false;
        var all = GetTodos();
        if (all.FirstOrDefault(t => t.Id == id) is not { } me) return false;
        var made = target.InsertTodo(me, null);
        foreach (var kid in all.Where(t => t.ParentId == id)) target.InsertTodo(kid, made);
        DeleteTodo(id);
        return true;
    }

    long InsertTodo(TodoItem t, long? parentId)
    {
        using var con = Open(); using var cmd = con.CreateCommand();
        cmd.CommandText = "INSERT INTO todos(text,done,book,chapter,verse,created,parent_id,due,pos) VALUES($x,$d,$b,$c,$v,$t,$p,$u,(SELECT COALESCE(MAX(COALESCE(pos,id)),0)+1 FROM todos)); SELECT last_insert_rowid()";
        cmd.Parameters.AddWithValue("$x", t.Text); cmd.Parameters.AddWithValue("$d", t.Done ? 1 : 0);
        cmd.Parameters.AddWithValue("$b", t.Ref is { } r ? r.Book : DBNull.Value); cmd.Parameters.AddWithValue("$c", t.Ref is { } r2 ? r2.Chapter : DBNull.Value);
        cmd.Parameters.AddWithValue("$v", t.Ref is { } r3 ? r3.Verse : DBNull.Value); cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("$p", (object?)parentId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$u", t.Due is { } d ? d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value);
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>Removes everything that is ticked (and the sub-tasks of ticked tasks).</summary>
    public void ClearDoneTodos() => Exec("DELETE FROM todos WHERE done=1 OR parent_id IN (SELECT id FROM todos WHERE done=1)");


    // ---- prayer list --------------------------------------------------------------------------------------------------

    public List<Prayer> GetPrayers() =>
        Query("SELECT id,text,book,chapter,verse,created,answered,note FROM prayers ORDER BY (answered IS NOT NULL), id DESC", _ => { },
            r => new Prayer(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? null : new VerseRef(r.GetString(2), r.GetInt32(3), r.GetInt32(4)),
                DateTime.TryParse(r.GetString(5), null, System.Globalization.DateTimeStyles.RoundtripKind, out var c) ? c.ToLocalTime() : DateTime.Now,
                r.IsDBNull(6) || !DateTime.TryParse(r.GetString(6), null, System.Globalization.DateTimeStyles.RoundtripKind, out var a) ? null : a.ToLocalTime(),
                r.IsDBNull(7) ? "" : r.GetString(7)));

    public void AddPrayer(string text, VerseRef? r) =>
        Exec("INSERT INTO prayers(text,book,chapter,verse,created) VALUES($x,$b,$c,$v,$t)", c =>
        {
            c.Parameters.AddWithValue("$x", text.Trim());
            c.Parameters.AddWithValue("$b", r is { } v ? v.Book : DBNull.Value); c.Parameters.AddWithValue("$c", r is { } v2 ? v2.Chapter : DBNull.Value);
            c.Parameters.AddWithValue("$v", r is { } v3 ? v3.Verse : DBNull.Value); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
        });

    public void SetPrayerAnswered(long id, bool answered, string note = "") =>
        Exec("UPDATE prayers SET answered=$a, note=$n WHERE id=$i", c =>
        {
            c.Parameters.AddWithValue("$a", answered ? DateTime.UtcNow.ToString("o") : DBNull.Value);
            c.Parameters.AddWithValue("$n", note); c.Parameters.AddWithValue("$i", id);
        });

    public void DeletePrayer(long id) => Exec("DELETE FROM prayers WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));

    /// <summary>Writes a consistent copy of the whole vault to a new file (which must not exist yet).</summary>
    public void BackupTo(string path) => Exec("VACUUM INTO $p", c => c.Parameters.AddWithValue("$p", path));

    // ---- documents (knowledge base) -----------------------------------------------------------------------------------

    public long AddDocument(string title, string body, string? path, bool template, IEnumerable<string> tags, long? folderId = null) =>
        InsertDocument(null, title, body, path, template, tags, folderId);

    /// <summary>
    /// A new document. <paramref name="wanted"/> is the number it had before (it comes back from the trash): it gets it at once, unless it is taken. Given another one
    /// first, the links in the texts took that number, and the next new document got it, so they led there.
    /// </summary>
    long InsertDocument(long? wanted, string title, string body, string? path, bool template, IEnumerable<string> tags, long? folderId)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        using var cmd = con.CreateCommand();
        // a number is never given twice, also not when the last document was deleted: a link to that one must not lead to a new one
        cmd.CommandText = "INSERT INTO documents(id,title,body,path,template,created,updated,folder_id) VALUES((SELECT CASE WHEN $w IS NOT NULL AND NOT EXISTS(SELECT 1 FROM documents WHERE id=$w) THEN $w ELSE MAX(COALESCE((SELECT MAX(high) FROM doc_seq),0),COALESCE((SELECT MAX(id) FROM documents),0))+1 END),$t,$b,$p,$m,$n,$n,$f); SELECT last_insert_rowid()";
        cmd.Parameters.AddWithValue("$w", (object?)wanted ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$f", (object?)folderId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$t", title.Trim()); cmd.Parameters.AddWithValue("$b", body);
        cmd.Parameters.AddWithValue("$p", (object?)path ?? DBNull.Value); cmd.Parameters.AddWithValue("$m", template ? 1 : 0);
        cmd.Parameters.AddWithValue("$n", DateTime.UtcNow.ToString("o"));
        var id = (long)cmd.ExecuteScalar()!;
        SetDocTags(con, id, tags);
        if (!_linksLater) NumberAllLinks(con);   // also links elsewhere that were waiting for a document with this title
        tx.Commit();
        return id;
    }

    bool _linksLater;

    /// <summary>While many documents come in at once: the links find their documents when this ends, not after each one (every time all texts are gone through).</summary>
    public IDisposable LinksAtTheEnd() { _linksLater = true; return new LinksLater(this); }

    sealed class LinksLater(VaultStore store) : IDisposable
    {
        public void Dispose()
        {
            store._linksLater = false;
            using var con = store.Open();
            using var tx = con.BeginTransaction();
            NumberAllLinks(con);
            tx.Commit();
        }
    }

    public void UpdateDocument(long id, string title, string body, string? path, bool template, IEnumerable<string> tags, long? folderId = null)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        // first with the old title, so a link that only has that title gets the number before the title goes
        NumberAllLinks(con);
        KeepDocumentVersion(con, id, title, body);   // the text as it was, before it is overwritten
        RenameOnCanvases(con, id, title);
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "UPDATE documents SET title=$t, body=$b, path=$p, template=$m, updated=$n, folder_id=$f WHERE id=$i";
            cmd.Parameters.AddWithValue("$f", (object?)folderId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$t", title.Trim()); cmd.Parameters.AddWithValue("$b", body);
            cmd.Parameters.AddWithValue("$p", (object?)path ?? DBNull.Value); cmd.Parameters.AddWithValue("$m", template ? 1 : 0);
            cmd.Parameters.AddWithValue("$n", DateTime.UtcNow.ToString("o")); cmd.Parameters.AddWithValue("$i", id);
            cmd.ExecuteNonQuery();
        }
        SetDocTags(con, id, tags);
        NumberAllLinks(con);   // the new title goes into the links, and links waiting for this title find it
        tx.Commit();
    }

    /// <summary>
    /// Brings every [[link]] in the documents and notes to the form [[#number:current title]]. A link leads by its number, so a title can change as often as it likes.
    /// A title that several documents carry gives no number. Sermons keep their text, it is written anew from their own data. "updated" stays: the user did not write here.
    /// </summary>
    static void NumberAllLinks(SqliteConnection con)
    {
        var docs = new List<(long Id, string Title, string Body)>();
        using (var read = con.CreateCommand())
        {
            read.CommandText = "SELECT id,title,body FROM documents";
            using var r = read.ExecuteReader();
            while (r.Read()) docs.Add((r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2)));
        }
        var titleOf = docs.ToDictionary(d => d.Id, d => d.Title);
        var idOf = docs.GroupBy(d => d.Title.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        string Number(string text) => DocumentLinks.NumberLinks(text, id => titleOf.GetValueOrDefault(id), t => idOf.TryGetValue(t, out var id) ? id : null);

        foreach (var d in docs.Where(d => !d.Body.Contains("<!--sermon:", StringComparison.Ordinal)))
        {
            var body = Number(d.Body);
            if (body == d.Body) continue;
            using var up = con.CreateCommand();
            up.CommandText = "UPDATE documents SET body=$b WHERE id=$i";
            up.Parameters.AddWithValue("$b", body); up.Parameters.AddWithValue("$i", d.Id);
            up.ExecuteNonQuery();
        }
        var notes = new List<(long Row, string Text)>();
        using (var read = con.CreateCommand())
        {
            read.CommandText = "SELECT rowid,text FROM notes WHERE text LIKE '%[[%'";
            using var r = read.ExecuteReader();
            while (r.Read()) notes.Add((r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1)));
        }
        foreach (var n in notes)
        {
            var text = Number(n.Text);
            if (text == n.Text) continue;
            using var up = con.CreateCommand();
            up.CommandText = "UPDATE notes SET text=$t WHERE rowid=$r";
            up.Parameters.AddWithValue("$t", text); up.Parameters.AddWithValue("$r", n.Row);
            up.ExecuteNonQuery();
        }
    }

    public void DeleteDocument(long id) => InTransaction(id, "DELETE FROM doc_seq WHERE high < $i", "INSERT INTO doc_seq(high) SELECT $i WHERE NOT EXISTS(SELECT 1 FROM doc_seq)",
        "DELETE FROM doc_tags WHERE doc_id=$i", "DELETE FROM documents WHERE id=$i");

    /// <summary>The document a link leads to: by its number; when that one is gone or the link has none, by its title.</summary>
    public static Document? Resolve(IEnumerable<Document> docs, DocumentLinks.DocLink link)
    {
        var all = docs as IReadOnlyCollection<Document> ?? docs.ToList();
        return (link.Id is long id ? all.FirstOrDefault(d => d.Id == id) : null)
            ?? all.FirstOrDefault(d => string.Equals(d.Title, link.Title, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Documents, newest change first; <paramref name="text"/> searches title, body and tags.</summary>
    public List<Document> GetDocuments(string? text = null, string? tag = null, bool? templates = null)
    {
        var where = new List<string>();
        if (!string.IsNullOrWhiteSpace(text)) where.Add("(title LIKE $q ESCAPE '\\' OR body LIKE $q ESCAPE '\\' OR id IN (SELECT doc_id FROM doc_tags WHERE tag LIKE $q ESCAPE '\\'))");
        if (tag is not null) where.Add("id IN (SELECT doc_id FROM doc_tags WHERE tag=$g)");
        if (templates is not null) where.Add("template=$m");
        var tags = Query("SELECT doc_id,tag FROM doc_tags ORDER BY tag", _ => { }, r => (Id: r.GetInt64(0), Tag: r.GetString(1))).ToLookup(x => x.Id, x => x.Tag);
        return Query($"SELECT id,title,body,path,template,updated,folder_id FROM documents {(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")} ORDER BY updated DESC",
            c =>
            {
                if (!string.IsNullOrWhiteSpace(text)) c.Parameters.AddWithValue("$q", "%" + text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%");
                if (tag is not null) c.Parameters.AddWithValue("$g", tag);
                if (templates is not null) c.Parameters.AddWithValue("$m", templates.Value ? 1 : 0);
            },
            r => new Document(r.GetInt64(0), r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetInt32(4) != 0,
                DateTime.TryParse(r.GetString(5), null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.MinValue, tags[r.GetInt64(0)].ToList(), r.IsDBNull(6) ? null : r.GetInt64(6)));
    }

    public Document? FindDocument(string title) =>
        GetDocuments().FirstOrDefault(d => string.Equals(d.Title, title.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Sets the tags of a document and whether it is a template; its text and the time of its last change stay.</summary>
    public void SetDocumentTags(long id, IEnumerable<string> tags, bool template)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        SetDocTags(con, id, tags);
        using (var cmd = con.CreateCommand())
        {
            cmd.CommandText = "UPDATE documents SET template=$m WHERE id=$i";
            cmd.Parameters.AddWithValue("$m", template ? 1 : 0); cmd.Parameters.AddWithValue("$i", id);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    static void SetDocTags(SqliteConnection con, long id, IEnumerable<string> tags)
    {
        using (var del = con.CreateCommand()) { del.CommandText = "DELETE FROM doc_tags WHERE doc_id=$i"; del.Parameters.AddWithValue("$i", id); del.ExecuteNonQuery(); }
        foreach (var tag in tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var ins = con.CreateCommand();
            ins.CommandText = "INSERT OR IGNORE INTO doc_tags VALUES($i,$t)";
            ins.Parameters.AddWithValue("$i", id); ins.Parameters.AddWithValue("$t", tag);
            ins.ExecuteNonQuery();
        }
    }

    // ---- migration --------------------------------------------------------------------------------------------------

    /// <summary>Takes over bookmarks (as whole-verse marks), notes and reading progress of the pre-vault database.</summary>
    public void ImportLegacy(string legacyDbPath, string bookmarkColor)
    {
        if (!File.Exists(legacyDbPath)) return;
        using var con = Open();
        using (var attach = con.CreateCommand()) { attach.CommandText = "ATTACH DATABASE $p AS old"; attach.Parameters.AddWithValue("$p", legacyDbPath); attach.ExecuteNonQuery(); }
        // the columns are named: the tables of a vault got more columns later (notes.folder_id), and "INSERT … SELECT" without names then failed silently
        foreach (var sql in new[]
        {
            "INSERT OR IGNORE INTO notes(book,chapter,verse,text,updated) SELECT book,chapter,verse,text,updated FROM old.notes",
            "INSERT OR IGNORE INTO read_chapters(book,chapter,read_at) SELECT book,chapter,read_at FROM old.read_chapters",
            "INSERT INTO marks(translation,book,chapter,verse,start_off,end_off,text,color,note,folder_id,created) SELECT $any,book,chapter,verse,-1,-1,'',$color,'',NULL,created FROM old.bookmarks",
        })
        {
            try
            {
                using var cmd = con.CreateCommand(); cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("$any", Mark.AnyTranslation); cmd.Parameters.AddWithValue("$color", bookmarkColor);
                cmd.ExecuteNonQuery();
            }
            catch (SqliteException) { /* table missing in a very old database: nothing to import */ }
        }
    }
}
