using System.Net.Http;
using BibleStudy.Core;

namespace BibleStudy.Tests;

/// <summary>The program's log: what one entry tells, and that it neither grows without end nor loses what matters.</summary>
public class LogBookTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs-log-" + Guid.NewGuid().ToString("N"));
    public LogBookTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    LogBook Book() => new(Path.Combine(_dir, "errors.log"), "BibleStudy 2.0.1", () => new DateTime(2026, 12, 21, 21, 0, 0));

    static Exception Thrown(string message)
    {
        try { throw new InvalidOperationException(message); } catch (InvalidOperationException ex) { return ex; }
    }

    [Fact]
    public void An_error_names_its_place_the_steps_before_it_and_the_system()
    {
        var log = Book();
        log.Start("Windows 11 · .NET 10");
        log.Step("click SearchGoBtn");
        for (var i = 0; i < 3; i++) log.Step("key Control F");
        log.Write(Thrown("kaputt"));
        var last = log.Last()!;
        Assert.Contains("Windows 11", last);
        Assert.Contains("BibleStudy 2.0.1 in LogBookTests.cs:", last);
        Assert.Contains("InvalidOperationException: kaputt", last);
        Assert.Contains("click SearchGoBtn", last);
        Assert.Contains("3×", last);
    }

    [Fact]
    public void The_same_error_again_is_one_line()
    {
        var log = Book();
        for (var i = 0; i < 500; i++) log.Write(Thrown("Datei " + i));
        var text = File.ReadAllText(log.FilePath);
        Assert.Single(text.Split("[error]").Skip(1));
        Assert.Contains("[again] 100×", text);
        Assert.True(text.Length < 6000);
        Assert.Contains("Datei 0", log.Last()!);
    }

    [Fact]
    public void No_internet_is_one_line_and_no_error_to_report()
    {
        var log = Book();
        for (var i = 0; i < 50; i++) log.Write(new HttpRequestException(HttpRequestError.NameResolutionError, "unknown host"));
        Assert.Single(File.ReadAllLines(log.FilePath));
        Assert.Null(log.Last());
    }

    [Fact]
    public void A_full_log_moves_aside_and_its_last_error_is_still_found()
    {
        var log = Book();
        log.Write(Thrown("der erste"));
        File.AppendAllText(log.FilePath, new string('x', LogBook.MaxBytes));
        log.Start("Linux");
        Assert.True(File.Exists(log.OldPath));
        Assert.True(new FileInfo(log.FilePath).Length < 1000);
        Assert.Contains("der erste", log.Last()!);
    }

    [Fact]
    public void A_run_that_broke_off_is_noted_at_the_next_start()
    {
        Book().Start("a");
        var run = Book();
        run.Start("b");
        run.End();   // a quick update ends the run before it starts the new version ...
        run.End();   // ... and the end of the process says it again: one line only
        Book().Start("c");
        var lines = File.ReadAllLines(Path.Combine(_dir, "errors.log"));
        Assert.DoesNotContain("did not end", lines[0]);
        Assert.Contains("did not end", lines[1]);
        Assert.DoesNotContain("did not end", lines[3]);
    }

    [Fact]
    public void An_entry_of_an_older_version_is_still_read()
    {
        File.WriteAllText(Path.Combine(_dir, "errors.log"), "2026-12-01 10:00:00  BibleStudy 1.9.93\nSystem.Exception: früher\n\n2026-12-02 10:00:00  BibleStudy 1.9.93\nSystem.Exception: später\n\n");
        Assert.Contains("später", Book().Last()!);
        Assert.DoesNotContain("früher", Book().Last()!);
    }

    [Fact]
    public void The_users_folder_is_not_named()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length <= 3) return;
        var log = Book();
        log.Write(Thrown("fehlt: " + Path.Combine(home, "Dokumente", "a.txt")));
        Assert.DoesNotContain(Path.Combine(home, "Dokumente"), File.ReadAllText(log.FilePath));
    }

    [Fact]
    public void A_long_stack_keeps_the_lines_of_the_program()
    {
        var lines = new List<string> { "System.Exception: x" };
        for (var i = 0; i < 60; i++) lines.Add("   at System.Net.Http.Http" + i + ".SendAsync()");
        lines.Add("   at BibleStudy.App.MainWindow.LoadAsync() in MainWindow.cs:line 7");
        var s = LogBook.Shorten(lines);
        Assert.Contains("MainWindow.LoadAsync", s);
        Assert.Contains("58 more", s);
        Assert.True(s.Length < 300);
    }

    [Fact]
    public void Several_threads_can_write_at_once()
    {
        var log = Book();
        Parallel.For(0, 200, i => { log.Step("s" + i); log.Note("n" + i); });
        Assert.Equal(200, File.ReadAllText(log.FilePath).Split("[note]").Length - 1);
    }
}
