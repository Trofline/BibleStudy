using BibleStudy.Core.Import;
using BibleStudy.Core.Models;
using BibleStudy.Core.Sync;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>Everything the program keeps goes to the other devices: settings (the one changed last wins), own translations and commentaries also through the mailbox.</summary>
public class SyncEverythingTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_everything_" + Guid.NewGuid().ToString("N"));
    public SyncEverythingTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public void A_setting_changed_on_both_devices_goes_to_the_one_changed_last_on_both()
    {
        Dictionary<string, string> bas = new() { ["Theme"] = "\"Default\"", ["FavoriteTranslations"] = "[\"a\"]" };
        Dictionary<string, string> pc = new() { ["Theme"] = "\"Dark\"", ["FavoriteTranslations"] = "[\"a\",\"b\"]" };
        Dictionary<string, string> phone = new() { ["Theme"] = "\"Light\"", ["FavoriteTranslations"] = "[\"a\",\"c\"]" };
        Dictionary<string, long> pcTimes = new() { ["Theme"] = 100 }, phoneTimes = new() { ["Theme"] = 200 };   // the phone changed it later

        var onPc = AppData.Merge(pc, phone, bas, pcTimes, phoneTimes);
        var onPhone = AppData.Merge(phone, pc, bas, phoneTimes, pcTimes);

        Assert.Equal("\"Light\"", onPc["Theme"]);
        Assert.Equal("\"Light\"", onPhone["Theme"]);
        // favourites added on both sides are all kept
        Assert.Equal(onPc["FavoriteTranslations"], onPhone["FavoriteTranslations"]);
        Assert.Equal(["a", "b", "c"], System.Text.Json.JsonSerializer.Deserialize<string[]>(onPc["FavoriteTranslations"])!.Order());
    }

    [Fact]
    public void Settings_that_differ_without_a_known_change_take_the_PC_value_even_when_each_side_saw_the_other_before()
    {
        // 1.9.91: the phone kept yellow, the PC grey (the default); each had the other's value in its base already
        Dictionary<string, string> phone = new() { ["Accent"] = "\"Messing\"", ["FontSize"] = "22" };
        Dictionary<string, string> pc = new() { ["Accent"] = "\"Schiefer\"", ["FontSize"] = "22" };
        Dictionary<string, long> none = [];

        var onPhone = AppData.MergeLatest(phone, pc, none, none, theirsWinUnknown: true);
        var onPc = AppData.MergeLatest(pc, phone, none, none, theirsWinUnknown: false);
        Assert.Equal("\"Schiefer\"", onPhone["Accent"]);
        Assert.Equal("\"Schiefer\"", onPc["Accent"]);

        // then yellow is chosen on the phone: from now on it is known as the newer one and goes to the PC
        var later = new Dictionary<string, long> { ["Accent"] = 500 };
        Assert.Equal("\"Messing\"", AppData.MergeLatest(pc, phone, none, later, theirsWinUnknown: false)["Accent"]);
        Assert.Equal("\"Messing\"", AppData.MergeLatest(phone, pc, later, none, theirsWinUnknown: true)["Accent"]);
        // a setting changed back on the PC later still wins
        Assert.Equal("\"Schiefer\"", AppData.MergeLatest(phone, pc, later, new Dictionary<string, long> { ["Accent"] = 900 }, true)["Accent"]);
    }

    [Fact]
    public void Two_devices_of_the_same_kind_end_with_the_same_value_and_done_days_are_joined()
    {
        Dictionary<string, string> a = new() { ["Theme"] = "\"Dark\"", ["PlanDoneDays"] = "[\"1\",\"2\"]" };
        Dictionary<string, string> b = new() { ["Theme"] = "\"Light\"", ["PlanDoneDays"] = "[\"1\",\"3\"]" };
        Dictionary<string, long> none = [];
        var joined = new HashSet<string> { "PlanDoneDays" };
        var onA = AppData.MergeLatest(a, b, none, none, null, joined);
        var onB = AppData.MergeLatest(b, a, none, none, null, joined);
        Assert.Equal(onA["Theme"], onB["Theme"]);
        Assert.Equal("[\"1\",\"2\",\"3\"]", onA["PlanDoneDays"]);
        Assert.Equal(onA["PlanDoneDays"], onB["PlanDoneDays"]);
    }

    [Fact]
    public void A_setting_changed_on_one_side_only_comes_over_whatever_the_times_say()
    {
        Dictionary<string, string> bas = new() { ["FontSize"] = "22" };
        var merged = AppData.Merge(new Dictionary<string, string> { ["FontSize"] = "22" }, new Dictionary<string, string> { ["FontSize"] = "26" }, bas,
            new Dictionary<string, long> { ["FontSize"] = 999 }, new Dictionary<string, long> { ["FontSize"] = 1 });
        Assert.Equal("26", merged["FontSize"]);
    }

    [Fact]
    public void The_device_notes_when_it_changed_a_value_and_keeps_the_time_of_one_that_came_from_elsewhere()
    {
        var times = new AppDataTimes(Path.Combine(_dir, "times.json"));
        Dictionary<string, Dictionary<string, string>> Sets(string theme) => new() { ["settings"] = new() { ["Theme"] = theme, ["Accent"] = "\"Saphir\"" } };
        var t0 = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

        var first = times.Touch(Sets("\"Dark\""), (set, key, value) => key == "Accent" ? 0 : 42, t0);
        Assert.Equal("42", first["settings\u001fTheme"]);   // seen for the first time: the time the caller knows
        Assert.Equal("0", first["settings\u001fAccent"]);

        var same = times.Touch(Sets("\"Dark\""), null, t0.AddHours(1));
        Assert.Equal("42", same["settings\u001fTheme"]);    // unchanged: the time stays

        var changed = times.Touch(Sets("\"Light\""), null, t0.AddHours(2));
        Assert.Equal(t0.AddHours(2).Ticks.ToString(), changed["settings\u001fTheme"]);

        times.Adopt("settings", "Theme", "\"Default\"", 7);
        var adopted = new AppDataTimes(Path.Combine(_dir, "times.json")).Touch(Sets("\"Default\""), null, t0.AddHours(3));   // read again from the file
        Assert.Equal("7", adopted["settings\u001fTheme"]);
        Assert.Equal(7, AppDataTimes.Of(new Dictionary<string, Dictionary<string, string>> { [AppDataTimes.SetName] = adopted }, "settings")!["Theme"]);
        Assert.Null(AppDataTimes.Of(new Dictionary<string, Dictionary<string, string>> { ["settings"] = [] }, "settings"));
    }

    static ParsedCommentary Commentary(string name, string text) =>
        new(name, [new CommentaryEntry("JHN", 3, 0, 0, "Einleitung"), new CommentaryEntry("JHN", 3, 16, 17, text)]);

    [Fact]
    public async Task A_commentary_travels_whole_and_beside_the_translations()
    {
        var a = new LocalCommentaryStore(Path.Combine(_dir, "a.db"));
        var b = new LocalCommentaryStore(Path.Combine(_dir, "b.db"));
        a.Save(Commentary("Calvin", "Gottes Liebe"));
        var la = new SyncLibrary(new LocalBibles(new LocalBibleStore(Path.Combine(_dir, "la.db"))), new LocalCommentaries(a));
        var lb = new SyncLibrary(new LocalBibles(new LocalBibleStore(Path.Combine(_dir, "lb.db"))), new LocalCommentaries(b));

        var name = Assert.Single(la.Names());
        Assert.Equal(LocalCommentaries.Prefix + "Calvin", name);
        Assert.True(await lb.ImportAsync(name, (await la.ExportAsync(name))!));
        Assert.False(await lb.ImportAsync(name, (await la.ExportAsync(name))!));   // there by now: left as it is
        var chapter = b.GetChapter(b.List().Single().Id, "JHN", 3)!;
        Assert.Equal("Einleitung", chapter.Introduction);
        Assert.Equal((16, 17), chapter.Ranges!.Single());
        Assert.Null(LocalCommentaries.Unpack([1, 2, 3]));
        Assert.Null(LocalCommentaries.Unpack(LocalBibles.Pack(new ParsedBible("X", "X", "de", [new ParsedVerse("JHN", 1, 1, [new Segment("Wort", false, [])])], []))));
    }

    [Fact]
    public async Task Own_translations_and_commentaries_go_through_the_mailbox_once()
    {
        var cloud = new PathCloudFolder(Path.Combine(_dir, "Cloud"));
        (LanSync Sync, LocalBibleStore Bibles, LocalCommentaryStore Comments) Device(string name)
        {
            var root = Path.Combine(_dir, name);
            Directory.CreateDirectory(root);
            var cfg = new SyncConfig { DeviceName = name, Key = SyncCode.NewKey(), Auto = false };
            var bibles = new LocalBibleStore(Path.Combine(root, "local.db"));
            var comments = new LocalCommentaryStore(Path.Combine(root, "commentaries.db"));
            var sync = new LanSync(new FolderVaults(root, null, "Abgleich"), cfg, Path.Combine(root, "sync.json"), Path.Combine(root, "tmp"))
            {
                Cloud = cloud,
                Bibles = new SyncLibrary(new LocalBibles(bibles), new LocalCommentaries(comments)),
            };
            return (sync, bibles, comments);
        }
        var pc = Device("pc");
        var phone = Device("phone");
        pc.Bibles.Save(new ParsedBible("Schlachter 2000", "SCH", "de", [new ParsedVerse("JHN", 3, 16, [new Segment("Denn also hat Gott", false, ["G3779"])])], []));
        pc.Comments.Save(Commentary("Calvin", "Gottes Liebe"));
        var received = new List<string>();
        phone.Sync.BiblesReceived += names => received.AddRange(names);

        Assert.Equal(2, (await pc.Sync.CloudRoundAsync())!.Bibles);   // put there
        var r = await phone.Sync.CloudRoundAsync();
        Assert.Null(r!.Error);
        Assert.Equal(2, r.Bibles);                                     // taken over, nothing sent back
        Assert.Equal(["Schlachter 2000"], phone.Bibles.GetTranslationsAsync().Result.Select(t => t.Name));
        Assert.Equal("Calvin", phone.Comments.List().Single().Name);
        Assert.Equal(2, received.Count);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_dir, "Cloud", CloudSync.FolderName), "bible-*", SearchOption.AllDirectories).Length);

        // deleted on the phone: it does not come back
        phone.Comments.Remove(phone.Comments.List().Single().Id);
        Assert.Equal(0, (await phone.Sync.CloudRoundAsync())!.Bibles);
        Assert.Empty(phone.Comments.List());
    }
}
