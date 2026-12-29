using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

public class ReimportTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_re_" + Guid.NewGuid().ToString("N"));
    public ReimportTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch { } }

    static ParsedBible Bible(string name) => new(name, "TST", "de", [new ParsedVerse("GEN", 1, 1, [new Segment("Im Anfang schuf Gott.")])], []);

    [Fact]
    public void A_database_from_before_gets_the_new_columns_and_its_translations_count_as_old()
    {
        var path = Path.Combine(_dir, "local.db");
        using (var con = new SqliteConnection("Data Source=" + path))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "CREATE TABLE translations(id TEXT PRIMARY KEY, name TEXT, short_name TEXT, language TEXT, imported TEXT); INSERT INTO translations VALUES('local:alt','Alte Bibel','ALT','de','2026-01-01')";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        var store = new LocalBibleStore(path);
        var old = store.GetOutdated();
        Assert.Single(old);
        Assert.Equal("Alte Bibel", old[0].Name);
        Assert.Null(old[0].Source);
    }

    [Fact]
    public void A_new_import_is_current_and_remembers_its_file()
    {
        var store = new LocalBibleStore(Path.Combine(_dir, "new.db"));
        var id = store.Save(Bible("Neue Bibel"), @"C:\Bibeln\neu.pdf");
        Assert.Empty(store.GetOutdated());
        // saved again without a path (the file was given in another way): the remembered one stays
        store.Save(Bible("Neue Bibel"));
        Assert.Empty(store.GetOutdated());
        Assert.Equal(id, store.GetTranslationsAsync().Result.Single().Id);
    }

    [Theory]
    [InlineData("Dies ist wurde gut", 5, "ist", 5, 8)]       // still where it was
    [InlineData("Dies ist wurde gut", 0, "ist", 5, 8)]       // moved: found again
    [InlineData("ist hier und ist dort", 18, "ist", 13, 16)] // two places: the one nearest to the old
    public void MarkedWordsAreFoundAgainInTheNewText(string text, int oldStart, string marked, int start, int end)
    {
        var at = MarkLogic.Realign(marked, oldStart, text);
        Assert.Equal((start, end), at);
    }

    [Fact]
    public void WordsThatAreNoLongerThereLeaveTheMarkAlone() => Assert.Null(MarkLogic.Realign("wurd e", 4, "Und sie wurde schwanger"));

    // ---- read again with what the person had chosen ------------------------------------------------------------------------------

    static string Line(int n) => n % 2 == 0 ? $"Und Boas ging am {n}. Tag hinaus auf das Feld." : $"Da sprach Rut zu ihr am {n}. Abend: Ich will gehen.";
    static ParsedBible Many(string name, int verses = 100, Func<int, string?>? text = null) =>
        new(name, "TST", "de", [.. Enumerable.Range(1, verses).Select(n => (n, t: text is null ? Line(n) : text(n))).Where(x => x.t is not null).Select(x => new ParsedVerse("GEN", 1 + (x.n - 1) / 25, 1 + (x.n - 1) % 25, [new Segment(x.t!)]))], []);
    static string At(ParsedBible b, int n) => string.Concat(b.Verses.First(v => (v.Chapter, v.Verse) == (1 + (n - 1) / 25, 1 + (n - 1) % 25)).Segments.Select(s => s.Text));

    [Fact]
    public void The_name_the_person_gave_stays_and_the_verses_are_the_better_ones()
    {
        var old = Many("Meine Bibel", text: n => n == 1 ? null : n == 2 ? "Und Boas gin g am 2. Tag hinaus." : Line(n));
        var (outcome, bible) = Reimport.Combine(old, Many("datei_v2_final") with { ShortName = "DAT", LanguageCode = "en" }, []);
        Assert.Equal(Reimport.Outcome.Fine, outcome);
        Assert.Equal(("Meine Bibel", "TST", "de"), (bible.Name, bible.ShortName, bible.LanguageCode));
        Assert.Equal(100, bible.Verses.Count);
        Assert.Equal(Line(2), At(bible, 2));
    }

    [Fact]
    public void A_language_that_was_only_guessed_gives_way_to_the_one_in_the_text()
    {
        var fresh = Many("B") with { LanguageCode = "de", DetectedLanguage = "es" };
        Assert.Equal("es", Reimport.Combine(Many("B"), fresh, [], languageWasGuessed: true).Bible.LanguageCode);
        Assert.Equal("de", Reimport.Combine(Many("B"), fresh, []).Bible.LanguageCode);
    }

    [Fact]
    public void Verses_the_person_chose_or_corrected_stay()
    {
        var read = Many("B", text: n => n == 90 ? null : Line(n));
        var wanted = read with { Verses = [.. read.Verses.Where(v => (v.Chapter, v.Verse) != (1, 5)).Select(v => (v.Chapter, v.Verse) == (1, 3) ? v with { Segments = [new Segment("Mein Wortlaut für diesen Vers.")] } : v), new ParsedVerse("GEN", 4, 15, [new Segment("Der alte Vers bleibt.")])] };
        var choices = Reimport.Choices(read, wanted);
        Assert.Equal(3, choices.Count);
        Assert.Empty(Reimport.Choices(read, read));

        var store = new LocalBibleStore(Path.Combine(_dir, "choices.db"));
        var id = store.Save(wanted, "/x/b.usfm", new ImportOptions(["/x/b.usfm"], "windows-1252"), choices);
        var (outcome, bible) = Reimport.Combine(store.Load(id)!, read, store.ChoicesOf(id));
        Assert.Equal(Reimport.Outcome.Fine, outcome);
        Assert.Equal("Mein Wortlaut für diesen Vers.", At(bible, 3));
        Assert.Equal("Der alte Vers bleibt.", At(bible, 90));
        Assert.DoesNotContain(bible.Verses, v => (v.Chapter, v.Verse) == (1, 5));
        // and they are still known the time after
        store.Renew(id, bible, new ImportOptions(["/y/b.usfm"], "windows-1252"));
        Assert.Equal(3, store.ChoicesOf(id).Count);
        store.Remove(id);
        Assert.Empty(store.ChoicesOf(id));
    }

    [Fact]
    public void A_correction_from_before_the_choices_were_kept_is_not_undone()
    {
        string Broken(int n) => n == 4 ? "Und Boas g ing am 4. Tag hinaus auf das Feld ." : Line(n);
        var (_, bible) = Reimport.Combine(Many("B"), Many("B", text: Broken), []);
        Assert.Equal(Line(4), At(bible, 4));
    }

    [Fact]
    public void A_reading_that_loses_verses_or_is_another_Bible_does_not_replace_the_old_one()
    {
        Assert.Equal(Reimport.Outcome.Lost, Reimport.Combine(Many("B"), Many("B", 60), []).Outcome);   // one file of several
        Assert.Equal(Reimport.Outcome.Other, Reimport.Combine(Many("B"), Many("B", text: n => $"In the beginning was {n} the word, xyz quick brown fox."), []).Outcome);
        Assert.Equal(Reimport.Outcome.Worse, Reimport.Combine(Many("B"), Many("B", text: n => Line(n).Replace("a", "\uFFFD")), []).Outcome);
        // verses put together are not lost
        var spans = Many("B") with { Verses = [.. Many("B").Verses.Where(v => v.Verse % 2 == 1).Select(v => v with { EndVerse = Math.Min(25, v.Verse + 1) })] };
        Assert.Equal(Reimport.Outcome.Fine, Reimport.Combine(Many("B"), spans, []).Outcome);
        // an old copy with broken letters is replaced, though hardly a word is alike
        string Garbled(int n) => System.Text.Encoding.Latin1.GetString(System.Text.Encoding.UTF8.GetBytes("Господь сказал ему в день " + n + " и он пошёл."));
        Assert.Equal(Reimport.Outcome.Fine, Reimport.Combine(Many("B", text: Garbled), Many("B", text: n => "Господь сказал ему в день " + n + " и он пошёл."), []).Outcome);
    }

    void MakeOld(string db, string id, int? importer = 3) { using var con = new SqliteConnection("Data Source=" + db); con.Open(); using var c = con.CreateCommand(); c.CommandText = "UPDATE translations SET importer=$v, made=NULL WHERE id=$i"; c.Parameters.AddWithValue("$v", (object?)importer ?? DBNull.Value); c.Parameters.AddWithValue("$i", id); c.ExecuteNonQuery(); }

    [Fact]
    public void All_files_and_the_character_set_are_remembered_and_the_id_stays()
    {
        var db = Path.Combine(_dir, "opt.db");
        var store = new LocalBibleStore(db);
        var id = store.Save(Many("Meine Bibel"), "/x/1.usfm", new ImportOptions(["/x/1.usfm", "/x/2.usfm"], "windows-1251"));
        store.Save(Many("Meine Bibel"));   // corrected by an AI: nothing is said about the files
        MakeOld(db, id);
        var old = Assert.Single(store.GetOutdated());
        Assert.Equal(["/x/1.usfm", "/x/2.usfm"], old.Files);
        Assert.Equal("windows-1251", old.Charset);
        Assert.False(old.Tried);
        store.MarkTried(id);
        Assert.True(Assert.Single(store.GetOutdated()).Tried);

        store.Renew(id, Many("Meine Bibel"), new ImportOptions(["/z/1.usfm"], null));
        Assert.Empty(store.GetOutdated());
        Assert.Equal(id, Assert.Single(store.Renewed()).Id);
        Assert.Equal(id, Assert.Single(store.GetTranslationsAsync().Result).Id);
    }

    [Fact]
    public async Task A_renewed_Bible_takes_the_place_of_the_old_copy_on_the_other_devices()
    {
        LocalBibleStore pc = new(Path.Combine(_dir, "pc.db")), phone = new(Path.Combine(_dir, "phone.db"));
        var renewed = new List<string>();
        BibleStudy.Core.Sync.LocalBibles here = new(pc), there = new(phone, renewed: renewed.Add);
        var id = pc.Save(Many("Meine Bibel", text: n => n == 2 ? "Und Boas gin g am 2. Tag hinaus." : Line(n)), "/x/b.pdf");
        MakeOld(Path.Combine(_dir, "pc.db"), id);
        Assert.True(await there.ImportAsync("Meine Bibel", (await here.ExportAsync("Meine Bibel"))!));
        Assert.Empty(here.Names().Except(there.Names()));

        pc.Renew(id, Many("Meine Bibel"), new ImportOptions(["/x/b.pdf"]));
        var name = Assert.Single(here.Names().Except(there.Names()));
        Assert.Equal("Meine Bibel", BibleStudy.Core.Sync.LocalBibles.PlainName(name));
        var packed = (await here.ExportAsync(name))!;
        Assert.Null(BibleStudy.Core.Sync.LocalBibles.Unpack(packed));   // an older version of the program leaves it
        Assert.True(await there.ImportAsync(name, packed));
        var phoneId = Assert.Single(phone.GetTranslationsAsync().Result).Id;
        Assert.Equal([phoneId], renewed);
        Assert.Equal(Line(2), At(phone.Load(phoneId)!, 2));
        Assert.Empty(here.Names().Except(there.Names()));               // both have it: nothing goes over again
        Assert.False(await there.ImportAsync(name, packed));
        phone.Remove(phoneId);
        Assert.False(await there.ImportAsync(name, packed));            // deleted there: it does not come back
    }

    [Fact]
    public async Task Through_the_mailbox_too()
    {
        var cloud = new BibleStudy.Core.Sync.PathCloudFolder(Path.Combine(_dir, "Cloud"));
        (BibleStudy.Core.Sync.LanSync Sync, LocalBibleStore Bibles) Device(string name)
        {
            var root = Path.Combine(_dir, name); Directory.CreateDirectory(root);
            var bibles = new LocalBibleStore(Path.Combine(root, "local.db"));
            return (new(new BibleStudy.Core.Sync.FolderVaults(root, null, "Abgleich"), new() { DeviceName = name, Key = BibleStudy.Core.Sync.SyncCode.NewKey(), Auto = false }, Path.Combine(root, "sync.json"), Path.Combine(root, "tmp"))
                { Cloud = cloud, Bibles = new BibleStudy.Core.Sync.LocalBibles(bibles) }, bibles);
        }
        var pc = Device("pc"); var phone = Device("phone"); var tablet = Device("tablet");
        var id = pc.Bibles.Save(Many("Meine Bibel", text: n => n == 2 ? "Und Boas gin g am 2. Tag hinaus." : Line(n)), "/x/b.pdf");
        MakeOld(Path.Combine(_dir, "pc", "local.db"), id);
        await pc.Sync.CloudRoundAsync(); await phone.Sync.CloudRoundAsync();
        pc.Bibles.Renew(id, Many("Meine Bibel"), new ImportOptions(["/x/b.pdf"]));
        await pc.Sync.CloudRoundAsync(); await phone.Sync.CloudRoundAsync();
        await tablet.Sync.CloudRoundAsync();   // new: gets the old copy and the better one after it
        foreach (var d in new[] { phone, tablet }) Assert.Equal(Line(2), At(d.Bibles.Load(d.Bibles.GetTranslationsAsync().Result.Single().Id)!, 2));
        Assert.Equal(0, (await phone.Sync.CloudRoundAsync())!.Bibles);
    }
}
