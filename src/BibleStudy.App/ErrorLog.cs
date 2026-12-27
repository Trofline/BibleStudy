using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// A mistake in one button or view must not close the whole program (and lose what is open): unexpected errors are written to
/// errors.log next to the settings, shown in the status bar, and the program goes on. What goes into the log is decided by <see cref="LogBook"/>.
/// </summary>
static class ErrorLog
{
    static readonly LogBook Book = new(System.IO.Path.Combine(AppPaths.Root, "errors.log"), "BibleStudy " + AppPaths.Version);

    public static string Path => Book.FilePath;

    /// <summary>The errors that are sent automatically, when the user agreed (MainWindow.ErrorReports.cs).</summary>
    public static readonly ErrorReportStore Reports = new(System.IO.Path.Combine(AppPaths.Root, "error-reports.json"));

    /// <summary>Shows the message to the user (set by the main window).</summary>
    public static Action<string>? Show;

    public static void Install()
    {
        LogBook.Current = Book;
        Book.Reports = Reports;
        Dispatcher.UIThread.UnhandledException += (_, e) => { Write(e.Exception); e.Handled = true; Tell(e.Exception); };
        TaskScheduler.UnobservedTaskException += (_, e) => { if (!e.Exception.Flatten().InnerExceptions.All(x => x is OperationCanceledException)) Write(e.Exception); e.SetObserved(); };   // a cancelled task (stopped reading aloud …) is no error
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Book.Write(ex, crash: true); MarkCrash(); };
        // a phone ends programs in the background whenever it likes: there a run without an end means nothing
        Book.Start(SystemLine(), endsInOrder: !AppPlatform.IsMobile);
        if (!AppPlatform.IsMobile)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Book.End();
            WatchForFreezes();
        }
        // the last clicks before an error, by the names the controls have in the program (never their text: that can be the user's own)
        Button.ClickEvent.AddClassHandler<Button>((b, _) => Step("click " + NameOf(b)), RoutingStrategies.Bubble, handledEventsToo: true);
        MenuItem.ClickEvent.AddClassHandler<MenuItem>((m, _) => Step("menu " + NameOf(m)), RoutingStrategies.Bubble, handledEventsToo: true);
        SelectingItemsControl.SelectionChangedEvent.AddClassHandler<TabControl>((t, e) => { if (e.Source == t) Step($"tab {t.SelectedIndex} of {NameOf(t)}"); }, RoutingStrategies.Bubble, handledEventsToo: true);
        // shortcuts, never plain typing
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, e) =>
        {
            if (e.Key is >= Key.F1 and <= Key.F24 or Key.Escape || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)) Step($"key {e.KeyModifiers} {e.Key}");
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>Remembers a step for the next error ("view Explorer"). Only words of the program, never text of the user.</summary>
    public static void Step(string what) => Book.Step(what);

    /// <summary>One line written at once, for what may end the program without an error (see <see cref="LogBook.Trace"/>). Only words of the program.</summary>
    public static void Trace(string what) => Book.Trace(what);

    /// <summary>The run is over (once; the end of the process says it too).</summary>
    public static void End() => Book.End();

    static string SystemLine() =>
        $"{RuntimeInformation.OSDescription.Trim()} {RuntimeInformation.ProcessArchitecture} · {RuntimeInformation.FrameworkDescription} · {Environment.ProcessorCount} cores · {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20} MB";

    /// <summary>The name of a control in the program, or the nearest name around it ("Button in SettingsPanel").</summary>
    static string NameOf(StyledElement c)
    {
        if (c.Name is { Length: > 0 } own) return own;
        for (var p = c.Parent; p is not null; p = p.Parent)
            if (p.Name is { Length: > 0 } name && !name.StartsWith("PART_", StringComparison.Ordinal)) return c.GetType().Name + " in " + name;
        return c.GetType().Name;
    }

    /// <summary>
    /// Notes when the window did not answer for more than five seconds: a hang leaves no error behind, and "it froze" is hard to find without a trace.
    /// </summary>
    static void WatchForFreezes()
    {
        if (OperatingSystem.IsBrowser()) return;   // no second thread there
        const int limit = 5000, every = 1000;
        long answered = Environment.TickCount64;
        var waiting = 0;
        var watch = new Thread(() =>
        {
            var reported = false;
            var last = Environment.TickCount64;
            while (true)
            {
                Thread.Sleep(every);
                var now = Environment.TickCount64;
                // the computer slept (or this thread did not run either): that is no hang of the window
                if (now - last > every * 3) Interlocked.Exchange(ref answered, now);
                last = now;
                var silent = now - Interlocked.Read(ref answered);
                if (silent > limit && !reported) { reported = true; Book.Freeze($"the window has not answered for {silent / 1000} s"); }
                if (Interlocked.CompareExchange(ref waiting, 1, 0) != 0) continue;   // still waiting for the last question
                if (reported) { reported = false; Book.Note("the window answers again"); }
                try { Dispatcher.UIThread.Post(() => { Interlocked.Exchange(ref answered, Environment.TickCount64); Interlocked.Exchange(ref waiting, 0); }, DispatcherPriority.Background); }
                catch { return; }   // the window thread is gone, the program is ending: nothing is left to watch, and an error here would count as a crash
            }
        }) { IsBackground = true, Name = "freeze watch", Priority = ThreadPriority.BelowNormal };
        watch.Start();
    }

    /// <summary>Lies next to the log when the program was ended by an error: the next start offers to report it.</summary>
    static string CrashFlag => System.IO.Path.Combine(AppPaths.Root, "crashed.flag");

    static void MarkCrash() { try { File.WriteAllText(CrashFlag, DateTime.Now.ToString("O")); } catch { /* nothing more to do while going down */ } }

    /// <summary>True once after the program was ended by an error (the mark is removed).</summary>
    public static bool TakeCrashFlag()
    {
        try { if (!File.Exists(CrashFlag)) return false; File.Delete(CrashFlag); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static void Write(Exception ex, [CallerMemberName] string member = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        Book.Write(ex, false, member, file, line);

    /// <summary>The newest error of the log (shortened), for a bug report; null when there was no error.</summary>
    public static string? Last() => Book.Last();

    static void Tell(Exception ex)
    {
        try { Show?.Invoke(Loc.L("Etwas ist schiefgegangen, das Programm läuft weiter: {0}", NetError.Describe(ex.GetBaseException()))); } catch { /* nothing to show it in */ }
    }
}
