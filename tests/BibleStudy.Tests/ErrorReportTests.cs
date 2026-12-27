using System.Net;
using System.Text;
using System.Text.Json;
using BibleStudy.Core;
using Xunit;

namespace BibleStudy.Tests;

public sealed class ErrorReportTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs-reports-" + Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(_dir, "error-reports.json");
    static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    sealed class Fake(HttpStatusCode code, bool offline = false) : HttpMessageHandler
    {
        public string Body = "";
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Equal("https://relay.test/errors", request.RequestUri!.ToString());
            Body = await request.Content!.ReadAsStringAsync(ct);
            if (offline) throw new HttpRequestException("no network");
            return new(code) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }
    }

    ErrorReportStore On() { var s = new ErrorReportStore(File_); s.Switch(true); return s; }

    static Exception Thrown(Action what) { try { what(); } catch (Exception ex) { return ex; } throw new InvalidOperationException("nothing was thrown"); }

    static readonly string[] Steps = ["12:00:01 click SearchGoBtn", "         … 3×", "12:00:02 tab 2 of SideTabs", "12:00:03 key Control B", "12:00:04 click Predigt für Oma", "12:00:05 menu MenuItem in ReaderPanel"];

    static ErrorReport Private() => ErrorReport.From(
        Thrown(() => throw new InvalidDataException("Die Notiz „Geheim“ fehlt", new FileNotFoundException("weg", @"C:\Users\Elias\Predigt.docx"))),
        false, "BibleStudy 2.0.4", "ShowStudy", @"D:\a\BibleStudy\MainWindow.Study.cs", 346, Steps);

    [Fact]
    public void Nothing_of_the_user_is_in_a_report()
    {
        var text = ErrorReportClient.Show(Private());
        foreach (var word in new[] { "Geheim", "Notiz", "Elias", "Predigt", "Users", "Oma", "Control", "12:00", Environment.MachineName, "D:" })
            Assert.DoesNotContain(word, text);
        var r = Private();
        Assert.Equal("MainWindow.Study.cs:346 ShowStudy", r.Place);
        Assert.Equal("2.0.4", r.Version);
        Assert.StartsWith("System.IO.InvalidDataException 0x", r.Types[0]);
        Assert.StartsWith("System.IO.FileNotFoundException 0x80070002", r.Types[1]);
        Assert.Contains(r.Stack, s => s.StartsWith("BibleStudy.Tests.ErrorReportTests"));
        Assert.Equal(["click SearchGoBtn", "tab 2 of SideTabs", "menu MenuItem in ReaderPanel"], r.Before);
        Assert.Matches(@"^(Windows|Linux|macOS) \d+(\.\d+)+ \w+$", r.System);
    }

    [Fact]
    public async Task An_async_method_has_its_own_name()
    {
        static async Task Fails() { await Task.Yield(); throw new InvalidOperationException(); }
        Exception? ex = null;
        try { await Fails(); } catch (Exception e) { ex = e; }
        var r = ErrorReport.From(ex!, true, "2.0.4", "X", "A.cs", 1, []);
        Assert.Equal("crash", r.Kind);
        Assert.DoesNotContain(r.Stack, s => s.Contains("MoveNext") || s.Contains("CompilerServices"));
        Assert.Contains(r.Stack, s => s.Contains("Fails"));
    }

    [Fact]
    public void The_same_error_in_another_version_has_the_same_key()
    {
        ErrorReport Make(string version, int line, string closure) => new() { Version = version, Place = $"A.cs:{line} Go", Types = ["System.Exception 0x80131500"], Stack = [$"BibleStudy.App.A+<>c__DisplayClass{closure}.<Go>b__0"] };
        Assert.Equal(Make("2.0.4", 10, "5_0").Key, Make("2.0.5", 99, "7_1").Key);
        var other = Make("2.0.4", 10, "5_0"); other.Place = "A.cs:10 Stop";
        Assert.NotEqual(Make("2.0.4", 10, "5_0").Key, other.Key);
    }

    [Fact]
    public void Without_consent_nothing_is_collected_and_switching_off_forgets_everything()
    {
        var store = new ErrorReportStore(File_);
        store.Add(Private);
        Assert.Empty(store.Waiting);
        Assert.False(File.Exists(File_));
        store.Switch(true);
        store.Add(Private);
        Assert.Single(new ErrorReportStore(File_).Waiting);   // a crash right after it does not lose it
        store.Done([store.Waiting[0]], true, Now);
        store.Switch(false);
        Assert.Empty(store.Sent); Assert.Empty(store.Due(Now));
        Assert.DoesNotContain("Study", File.ReadAllText(File_));
        Assert.False(new ErrorReportStore(File_).On);
    }

    [Fact]
    public async Task A_flood_of_one_error_is_one_report_and_goes_out_once()
    {
        var store = On();
        for (var i = 0; i < 500; i++) store.Add(Private);
        Assert.Equal(500, Assert.Single(store.Waiting).Times);
        var fake = new Fake(HttpStatusCode.OK);
        Assert.Equal(1, await Send(fake, store));
        Assert.Equal(500, JsonDocument.Parse(fake.Body).RootElement.GetProperty("reports")[0].GetProperty("times").GetInt32());
        store.Add(Private);
        Assert.Empty(store.Waiting);
        Assert.Single(new ErrorReportStore(File_).Sent);
        Assert.Equal(0, await Send(fake, store));
        Assert.Equal(1, fake.Calls);
        for (var i = 0; i < 50; i++) { var n = i; store.Add(() => new() { Version = "2.0.4", Place = $"A.cs:1 M{n}" }); }
        Assert.Equal(ErrorReportStore.MaxWaiting, store.Waiting.Count);
        Assert.Equal(ErrorReportStore.MaxBatch, store.Due(Now).Count);
    }

    static Task<int> Send(Fake fake, ErrorReportStore store, DateTimeOffset? at = null) => ErrorReportClient.SendAsync(new HttpClient(fake), store, () => at ?? Now, "https://relay.test/");

    [Fact]
    public async Task What_did_not_arrive_is_sent_later_and_what_is_refused_is_dropped()
    {
        var store = On(); store.Add(Private);
        Assert.Equal(0, await Send(new Fake(HttpStatusCode.OK, offline: true), store));
        Assert.Single(store.Due(Now));
        Assert.Equal(0, await Send(new Fake(HttpStatusCode.NotFound), store));   // a relay that does not know this yet
        Assert.Empty(store.Due(Now)); Assert.Single(store.Due(Now.AddHours(7)));
        Assert.Equal(0, await Send(new Fake(HttpStatusCode.BadRequest), store, Now.AddHours(7)));
        Assert.Empty(store.Waiting); Assert.Empty(store.Sent);
    }

    [Fact]
    public void The_log_hands_over_errors_and_hangs_but_no_missing_internet()
    {
        var store = On();
        var log = new LogBook(Path.Combine(_dir, "errors.log"), "BibleStudy 2.0.4") { Reports = store };
        log.Step("click SearchGoBtn");
        log.Write(new HttpRequestException("no such host"));
        Assert.Empty(store.Waiting);
        log.Write(Thrown(() => throw new InvalidOperationException("x")));
        log.Write(Thrown(() => throw new InvalidOperationException("x")), crash: true);
        log.Freeze("the window has not answered for 6 s");
        Assert.Equal(["error", "crash", "freeze"], store.Waiting.Select(w => w.Kind));
        Assert.All(store.Waiting, w => Assert.Equal(["click SearchGoBtn"], w.Before));
    }

    /// <summary>The rules of the relay and of the program fit together (only with BIBLESTUDY_TEST_RELAY, see relay/README.md).</summary>
    [Fact]
    public async Task The_relay_takes_what_the_program_sends()
    {
        if (Environment.GetEnvironmentVariable("BIBLESTUDY_TEST_RELAY") is not { Length: > 0 } relay) return;
        var store = On();
        var log = new LogBook(Path.Combine(_dir, "errors.log"), "BibleStudy 2.0.4.12-beta") { Reports = store };
        log.Step("click SearchGoBtn");
        log.Write(Thrown(() => new List<string> { "a" }.Select(s => int.Parse(s)).ToDictionary(n => n)));
        log.Write(Thrown(() => { using var c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); c.Open(); var q = c.CreateCommand(); q.CommandText = "SELECT * FROM nichts"; q.ExecuteReader(); }), crash: true);
        log.Freeze("hangs");
        store.Add(Private);
        Assert.Equal(4, await ErrorReportClient.SendAsync(new HttpClient(), store, relay: relay));
    }
}
