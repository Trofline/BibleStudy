using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// Bug reports, ideas and feedback: a small form in the program sends them through the BibleStudy relay, which opens the issue on GitHub,
/// so nobody needs a GitHub account (the relay keeps the token, the program has none). Who has an account can still use the prefilled GitHub page.
/// Also the Start menu entry, so that the Windows search finds a portable or development copy.
/// </summary>
public partial class MainWindow
{
    const string IssuesUrl = "https://github.com/Trofline/BibleStudy/issues";

    void InitFeedback()
    {
        ErrorLog.Show = msg => { StatusText.Text = msg; StatusBar.Opacity = 1; };
        BugBtn.Click += (_, _) => OpenFeedback(FeedbackKind.Bug);
        IdeaBtn.Click += (_, _) => OpenFeedback(FeedbackKind.Idea);
        FeedbackBtn.Click += (_, _) => OpenFeedback(FeedbackKind.Feedback);
        IdeasListBtn.Click += (_, _) => OpenUrl(IssuesUrl);
        ErrorLogBtn.Click += (_, _) => ShowErrorLog();
        InitMyFeedback();
        InitErrorReports();
        // the program was ended by an error last time: a notice offers the report (on a phone nobody looks into the log otherwise)
        if (ErrorLog.TakeCrashFlag())
            DispatcherTimer.RunOnce(() => Notify(L("BibleStudy wurde unerwartet beendet"),
                L("Das tut mir leid. Mit einem Tipp schickst du mir den Fehler. Du siehst vorher alles und kannst es noch ändern."),
                actionLabel: L("Fehler melden"), action: () => OpenFeedback(FeedbackKind.Bug, L("Absturz"))), TimeSpan.FromSeconds(4));
        // the bug symbol in the top bar: the same things as in the settings, one click away
        FeedbackTopBtn.Click += (_, _) =>
        {
            var menu = new MenuFlyout();
            void Item(string header, Action run) { var i = new MenuItem { Header = header }; i.Click += (_, _) => run(); menu.Items.Add(i); }
            Item(L("Fehler melden …"), () => BugBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)));
            Item(L("Idee vorschlagen …"), () => IdeaBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)));
            Item(L("Feedback geben …"), () => FeedbackBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)));
            menu.Items.Add(new Separator());
            Item(MyFeedbackLabel(), () => OpenMyFeedback());
            Item(L("Ideen und Fehler ansehen …"), () => OpenUrl(IssuesUrl));
            Item(L("Letzten Fehler anzeigen"), ShowErrorLog);
            menu.ShowAt(Anchor(FeedbackTopBtn));
        };
        // the installer makes the entry itself; a portable or development copy must not bend it to another program file
        StartMenuBtn.IsVisible = OperatingSystem.IsWindows() && !AppPaths.IsInstalled && !AppPaths.IsStore;
#if !MOBILE
        if (OperatingSystem.IsLinux())
        {
            StartMenuBtn.IsVisible = true;
            StartMenuBtn.Content = L("Ins Programmmenü eintragen");
            ToolTip.SetTip(StartMenuBtn, L("Legt einen Eintrag mit Symbol im Programmmenü an und öffnet Links zu Bibelstellen (biblestudy://) mit BibleStudy"));
            if (DesktopFiles.InMenu) StartMenuInfo.Text = L("BibleStudy steht im Programmmenü.");
        }
#endif
        StartMenuBtn.Click += (_, _) => StartMenuInfo.Text = AddStartMenuEntry();
        if (OperatingSystem.IsWindows())
            StartMenuInfo.Text = AppPaths.IsInstalled ? L("Der Installer hat BibleStudy im Startmenü eingetragen.")
                : StartMenuLinkTarget() is not { } t ? ""
                : SamePath(t, Environment.ProcessPath) ? L("Der Eintrag im Startmenü ist vorhanden.")
                : L("Im Startmenü steht schon ein BibleStudy-Eintrag für ein anderes Programm ({0}). Eintragen ersetzt ihn.", t);
    }

    static bool SamePath(string a, string? b) => b is not null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>The program the Start menu entry points to, or null when there is none.</summary>
    static string? StartMenuLinkTarget()
    {
        if (StartMenuLink() is not { } path || !File.Exists(path)) return null;
        try
        {
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            string target = sh.CreateShortcut(path).TargetPath;
            return target.Length > 0 ? target : null;
        }
        catch { return null; }
    }

    /// <summary>A portable copy that is removed takes its own Start menu entry with it (an entry of another copy stays).</summary>
    static void RemoveOwnStartMenuEntry(string programDir)
    {
        try
        {
            if (StartMenuLinkTarget() is { } t && Path.GetFullPath(t).StartsWith(Path.GetFullPath(programDir), StringComparison.OrdinalIgnoreCase))
                File.Delete(StartMenuLink()!);
        }
        catch { /* a leftover link is harmless */ }
    }

    /// <summary>The form for a report. On a phone it comes up as a sheet, on a computer as a small window.</summary>
    void OpenFeedback(FeedbackKind kind, string title = "")
    {
        var heads = new[] { L("Fehler melden"), L("Idee vorschlagen"), L("Feedback geben") };
        var hints = new[]
        {
            L("Was ist passiert? Was hast du erwartet? Wie kann ich es nachstellen?"),
            L("Was ist deine Idee, und wozu wäre sie gut?"),
            L("Was gefällt dir, und was könnte besser sein?"),
        };
        var kindBox = new ComboBox { ItemsSource = heads, SelectedIndex = (int)kind, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var titleBox = new TextBox { PlaceholderText = L("Kurz in einem Satz"), Text = title, MaxLength = 120 };
        var bodyBox = new TextBox { PlaceholderText = hints[(int)kind], AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 140, MaxHeight = 320, MaxLength = 8000 };
        var lastError = ErrorLog.Last();
        var withLog = new CheckBox { Content = L("Den letzten Fehler aus dem Protokoll mitschicken"), IsChecked = true };
        void KindChanged()
        {
            var k = Math.Max(0, kindBox.SelectedIndex);
            bodyBox.PlaceholderText = hints[k];
            withLog.IsVisible = k == (int)FeedbackKind.Bug && lastError is not null;
        }
        kindBox.SelectionChanged += (_, _) => KindChanged();
        KindChanged();
        var info = new TextBlock
        {
            Text = L("Du brauchst kein Konto. Deine Meldung erscheint öffentlich auf der Seite „Ideen und Fehler“ von BibleStudy, schreib also bitte nichts Persönliches hinein. Mitgeschickt werden nur die Programmversion und das System. Meine Antworten siehst du danach unter „Mein Feedback“."),
            Classes = { "caption" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
        var send = new Button { Content = L("Senden"), Classes = { "primary" }, Margin = new(6, 0, 0, 0) };
        var cancel = new Button { Content = L("Abbrechen"), Margin = new(6, 0, 0, 0) };
        var github = new Button { Content = L("Lieber auf GitHub …"), Classes = { "link" } };
        ToolTip.SetTip(github, L("Öffnet dieselbe Meldung vorausgefüllt auf GitHub (dafür brauchst du ein GitHub-Konto)."));
        var buttons = new DockPanel { LastChildFill = false, Margin = new(0, 4, 0, 0) };
        DockPanel.SetDock(github, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(send, Avalonia.Controls.Dock.Right); DockPanel.SetDock(cancel, Avalonia.Controls.Dock.Right);
        buttons.Children.Add(github); buttons.Children.Add(send); buttons.Children.Add(cancel);
        var form = new StackPanel { Spacing = 10, Children = { kindBox, titleBox, bodyBox, withLog, info, status, buttons } };

        Window? win = null;
        void Close() { if (win is not null) win.Close(); else ShowSheet(null); }
        void Say(string text, bool bad = true)
        {
            status.Text = text; status.IsVisible = true;
            if (bad) status.Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#C0392B"));
            else status.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        }
        FeedbackKind Kind() => (FeedbackKind)Math.Max(0, kindBox.SelectedIndex);
        string? Log() => withLog.IsVisible && withLog.IsChecked == true ? lastError : null;
        cancel.Click += (_, _) => Close();
        github.Click += (_, _) => { OpenGitHubTicket(Kind(), (titleBox.Text ?? "").Trim(), (bodyBox.Text ?? "").Trim(), Log()); Close(); };
        send.Click += async (_, _) =>
        {
            var t = (titleBox.Text ?? "").Trim();
            var b = (bodyBox.Text ?? "").Trim();
            if (t.Length < 3) { Say(L("Bitte schreib einen kurzen Titel.")); titleBox.Focus(); return; }
            if (b.Length < 5) { Say(L("Bitte beschreib es in ein paar Worten.")); bodyBox.Focus(); return; }
            send.IsEnabled = false; Say(L("Wird gesendet …"), bad: false);
            var r = await FeedbackClient.SendAsync(_http, Kind(), t, b, AppPaths.Version, RuntimeInformation.OSDescription, Log(), device: FeedbackBook.Device);
            send.IsEnabled = true;
            switch (r.Outcome)
            {
                case FeedbackOutcome.Sent:
                    Close();
                    // kept on this device, so "My feedback" can show it with its state and the replies
                    FeedbackBook.Add(r.Number, Kind(), t, b, r.Url, DateTimeOffset.Now);
                    var sent = FeedbackBook.Items.FirstOrDefault(i => i.Number == r.Number);
                    Notify(L("Danke!"), r.Number > 0 ? L("Deine Meldung ist angekommen (Nr. {0}). Antworten siehst du unter „Mein Feedback“.", r.Number) : L("Deine Meldung ist angekommen."), good: true,
                        actionLabel: sent is null ? null : L("Ansehen"), action: sent is { } item ? () => OpenFeedbackThread(item) : null);
                    break;
                case FeedbackOutcome.TooMany: Say(L("Gerade kamen zu viele Meldungen. Bitte versuch es in einer Stunde noch einmal.")); break;
                case FeedbackOutcome.Offline: Say(L("Keine Verbindung zum Internet. Dein Text bleibt hier stehen, versuch es gleich noch einmal.")); break;
                case FeedbackOutcome.Refused: Say(L("Die Meldung wurde nicht angenommen. Bitte prüf Titel und Text.")); break;
                default: Say(L("Das Senden hat gerade nicht geklappt. Du kannst es noch einmal versuchen oder die Meldung auf GitHub öffnen.")); break;
            }
        };

        if (AppPlatform.IsMobile) { ShowSheet(heads[(int)kind], form); return; }
        form.Margin = new(20);
        form.Children.Insert(0, new TextBlock { Text = L("Rückmeldung an BibleStudy"), Classes = { "h2" } });
        win = new Window
        {
            Title = L("Rückmeldung an BibleStudy"), Width = 520, SizeToContent = SizeToContent.Height, CanResize = false, Background = Res("BsSurface"), Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = form,
        };
        win.Opened += (_, _) => (title.Length > 0 ? bodyBox : titleBox).Focus();
        _ = ShowModalAsync(win);
    }

    /// <summary>The same report as a prefilled ticket on GitHub (for people with an account; nothing is sent before they submit it there).</summary>
    void OpenGitHubTicket(FeedbackKind kind, string title, string text, string? log)
    {
        var (label, prefix, template) = kind switch
        {
            FeedbackKind.Bug => ("bug", L("Fehler: "), L("**Was ist passiert?**\n\n\n**Was hast du erwartet?**\n\n\n**Wie kann ich es nachstellen?**\n1. \n2. \n")),
            FeedbackKind.Idea => ("enhancement", L("Idee: "), L("**Meine Idee**\n\n\n**Wozu wäre sie gut?**\n")),
            _ => ("feedback", L("Feedback: "), L("**Das gefällt mir**\n\n\n**Das könnte besser sein**\n")),
        };
        var body = (text.Length > 0 ? text : template) + $"\n\n---\nBibleStudy {AppPaths.Version} · {RuntimeInformation.OSDescription}";
        // the last recorded error helps to find a bug; it is only sent if the user submits the form (and can delete it there)
        if (log is not null) body += "\n\n" + L("Letzter Fehler im Protokoll:") + "\n```\n" + log + "\n```";
        var url = $"{IssuesUrl}/new?labels={Uri.EscapeDataString(label)}&title={Uri.EscapeDataString(prefix + title)}&body={Uri.EscapeDataString(body)}";
        OpenUrl(url);
        StatusText.Text = L("Die Seite auf GitHub wurde im Browser geöffnet. Abgeschickt ist noch nichts.");
    }

    static void OpenUrl(string url)
    {
        try { Shell.Open(url); } catch { /* no browser */ }
    }

    static string? StartMenuLink() => OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "BibleStudy.lnk") : null;

    string AddStartMenuEntry()
    {
#if !MOBILE
        if (OperatingSystem.IsLinux())
        {
            if (DesktopFiles.Program is null) return L("Das geht nur mit der fertigen Programmdatei, nicht beim Start über „dotnet run“.");
            try { DesktopFiles.AddToMenu(); return L("Eingetragen. BibleStudy steht jetzt im Programmmenü."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return L("Das ging nicht: {0}", NetError.Describe(ex)); }
        }
#endif
        var exe = Environment.ProcessPath;
        if (!OperatingSystem.IsWindows() || exe is null || StartMenuLink() is not { } path) return "";
        try
        {
            var shell = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell");
            dynamic sh = Activator.CreateInstance(shell)!;
            dynamic link = sh.CreateShortcut(path);
            link.TargetPath = exe; link.WorkingDirectory = Path.GetDirectoryName(exe); link.Description = "BibleStudy"; link.IconLocation = exe + ",0";
            link.Save();
            return L("Eingetragen. Windows findet BibleStudy jetzt über die Suche (nach einigen Sekunden).");
        }
        catch (Exception ex) { return L("Das ging nicht: {0}", NetError.Describe(ex)); }
    }
}
