using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// Errors that are sent by themselves, only after the user ticked it: a step of the setup for a new installation, asked once after the update of
/// whoever had the program before, and a switch in the settings with every sent report to look at. What is in a report: <see cref="ErrorReport"/>.
/// </summary>
public partial class MainWindow
{
    bool _errorQuestionShown, _errorReportsSending;

    bool ErrorQuestionThisStart => !_settings.ErrorReportsAsked || _errorQuestionShown;

    void InitErrorReports()
    {
        ErrorLog.Reports.Switch(_settings.ErrorReports);   // the settings decide (the store knows it on its own only for errors before they are read)
        ErrorReportsCheck.IsChecked = _settings.ErrorReports;
        ErrorReportsCheck.IsCheckedChanged += (_, _) => SetErrorReports(ErrorReportsCheck.IsChecked == true);
        ErrorReportsBtn.Click += (_, _) => ShowErrorReports();
        // a while after the start, so it never slows the start down, and now and then for what happens in a long session
        DispatcherTimer.RunOnce(() => _ = SendErrorReportsAsync(), TimeSpan.FromSeconds(30));
        var again = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        again.Tick += (_, _) => _ = SendErrorReportsAsync();
        again.Start();
    }

    void SetErrorReports(bool on)
    {
        if (_settings.ErrorReports == on) return;
        _settings.ErrorReports = on; _settings.ErrorReportsAsked = true; SaveSettings();
        ErrorLog.Reports.Switch(on);
        ErrorReportsCheck.IsChecked = on;
    }

    async Task SendErrorReportsAsync()
    {
        if (_errorReportsSending || !_settings.ErrorReports) return;
        _errorReportsSending = true;
        try { await ErrorReportClient.SendAsync(_http, ErrorLog.Reports); }
        catch (Exception ex) { ErrorLog.Write(ex); }
        finally { _errorReportsSending = false; }
    }

    // ---- the question --------------------------------------------------------------------------------------------------------

    static string ErrorReportsText => L("Das hilft wirklich enorm: So lässt sich eine breite Masse an Fehlern beheben, auch solche, die unbemerkt im Hintergrund passieren. Die App wird dadurch deutlich stabiler und sicherer.");

    async Task OfferErrorReportsAsync()
    {
        for (var i = 0; i < 90 && !_settings.ErrorReportsAsked && !_exiting && QuestionMustWait; i++) await Task.Delay(2000);
        if (_settings.ErrorReportsAsked || _exiting || QuestionMustWait) return;   // (still another window: next start)
        _errorQuestionShown = true;
        await AskWithAsync(L("Fehler automatisch melden?"), ErrorReportsText, ErrorReportsChoice(), L("Fertig"));
        if (_exiting) return;   // the end of the program in the middle of it: asked again
        _settings.ErrorReportsAsked = true; SaveSettings();
    }

    /// <summary>The box to tick (never ticked beforehand), what is sent and what is not, and an example on request.</summary>
    Control ErrorReportsChoice()
    {
        var box = new CheckBox
        {
            Content = new TextBlock { Text = L("Ja, Fehler automatisch und ohne persönliche Daten melden"), TextWrapping = TextWrapping.Wrap },
            IsChecked = _settings.ErrorReports,
        };
        box.IsCheckedChanged += (_, _) => SetErrorReports(box.IsChecked == true);
        var what = new TextBlock
        {
            Text = L("Gesendet werden nur die Art des Fehlers, die Stelle im Programm, die zuletzt benutzten Knöpfe, Version und System. Nie deine Notizen, Texte, Suchbegriffe, Dateinamen oder dein Name. Die Berichte sind nicht öffentlich.")
                + " " + L("Das lässt sich jederzeit in den Einstellungen ändern."),
            Classes = { "caption" }, TextWrapping = TextWrapping.Wrap,
        };
        var example = ReportText(ErrorReportExample());
        example.IsVisible = false;
        var show = new Button { Content = L("Beispiel ansehen"), Classes = { "link" }, HorizontalAlignment = HorizontalAlignment.Left };
        show.Click += (_, _) => { example.IsVisible = !example.IsVisible; show.Content = example.IsVisible ? L("Beispiel ausblenden") : L("Beispiel ansehen"); };
        return new StackPanel { Spacing = 6, Children = { box, what, show, example } };
    }

    static ErrorReport ErrorReportExample() => new()
    {
        Version = AppPaths.Version, System = "Windows 10.0.22631 x64", Place = "MainWindow.Study.cs:346 ShowStudy", Types = ["System.InvalidOperationException 0x80131509"],
        Stack = ["System.Linq.ThrowHelper.ThrowNoElementsException", "BibleStudy.App.MainWindow.ShowStudy"], Before = ["tab 2 of SideTabs", "click SearchGoBtn"],
    };

    // ---- what was sent ---------------------------------------------------------------------------------------------------------

    static Border ReportText(ErrorReport report) => new()
    {
        Classes = { "card" }, Padding = new(12, 10),
        Child = new SelectableTextBlock { Text = ErrorReportClient.Show(report), FontFamily = new("Consolas,Menlo,monospace"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap },
    };

    void ShowErrorReports()
    {
        var store = ErrorLog.Reports;
        var page = new StackPanel { Spacing = 10 };
        void Head(string text) => page.Children.Add(new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        void Say(string text) => page.Children.Add(new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        Say(_settings.ErrorReports
            ? L("Hier steht jeder Bericht genau so, wie er gesendet wird. Derselbe Fehler geht je Version nur einmal hinaus.")
            : L("Das automatische Melden ist ausgeschaltet. Es wird nichts gesammelt und nichts gesendet."));
        if (store.Waiting is { Count: > 0 } waiting)
        {
            Head(L("Wird als Nächstes gesendet"));
            foreach (var r in waiting) page.Children.Add(ReportText(r));
        }
        if (store.Sent is { Count: > 0 } sent)
        {
            Head(L("Zuletzt gesendet"));
            foreach (var (at, r) in sent) { Say(at.LocalDateTime.ToString("g")); page.Children.Add(ReportText(r)); }
        }
        if (store.Waiting.Count == 0 && store.Sent.Count == 0)
        {
            Head(L("Noch wurde nichts gesendet. So sieht ein Bericht aus:"));
            page.Children.Add(ReportText(ErrorReportExample()));
        }
        var title = L("Fehlerberichte");
        if (AppPlatform.IsMobile) { ShowSheet(title, page); return; }
        page.Margin = new(20);
        page.Children.Insert(0, new TextBlock { Text = title, Classes = { "h2" } });
        new Window
        {
            Title = title, Width = 580, Height = 600, MinWidth = 420, MinHeight = 320, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = page, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
        }.Show(this);
    }
}
