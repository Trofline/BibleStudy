using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// "My feedback": what was sent from this device, where it stands on GitHub (sent, open, done, closed) and the developer's replies.
/// The program asks the relay at the start (at most every few hours) and when the list is opened; the relay only answers for reports that carry
/// the hash of this device's secret, and only passes on the comments of the owner and maintainers. Without internet the last known state shows.
/// </summary>
public partial class MainWindow
{
    FeedbackStore? _feedbackStore;
    FeedbackStore FeedbackBook => _feedbackStore ??= new FeedbackStore(Path.Combine(AppPaths.Root, "feedback.json"));
    Window? _feedbackWin;
    bool _feedbackChecking;
    string _feedbackNote = "";

    void InitMyFeedback()
    {
        MyFeedbackBtn.Click += (_, _) => OpenMyFeedback();
        UpdateFeedbackBadge();
        // a while after the start, so it never slows the start down; only when something was sent from here
        if (FeedbackBook.Due(DateTimeOffset.Now))
            DispatcherTimer.RunOnce(() => _ = CheckFeedbackAsync(quiet: true), TimeSpan.FromSeconds(12));
    }

    /// <summary>The menu entry and the dot on the bug symbol show that a reply came.</summary>
    void UpdateFeedbackBadge()
    {
        var n = FeedbackBook.UnreadCount;
        MyFeedbackBtn.Content = n > 0 ? L("Mein Feedback ({0} neu) …", n) : L("Mein Feedback …");
        FeedbackTopDot.IsVisible = n > 0;
    }

    string MyFeedbackLabel() => FeedbackBook.UnreadCount is var n and > 0 ? L("Mein Feedback ({0} neu) …", n) : L("Mein Feedback …");

    /// <summary>Asks the relay. Quiet: on its own at the start (a notice only when something new came, nothing about errors).</summary>
    async Task CheckFeedbackAsync(bool quiet)
    {
        var store = FeedbackBook;
        var numbers = store.ToAsk(DateTimeOffset.Now);
        if (numbers.Count == 0 || _feedbackChecking) return;
        _feedbackChecking = true;
        if (!quiet) { _feedbackNote = L("Wird abgefragt …"); RefreshFeedbackPage(); }
        try
        {
            var status = await FeedbackClient.StatusAsync(_http, store.Device, numbers);
            if (status.Outcome == FeedbackOutcome.Sent)
            {
                var news = store.Apply(status, DateTimeOffset.Now);
                _feedbackNote = L("Zuletzt abgefragt: {0}", DateTime.Now.ToString("t"));
                UpdateFeedbackBadge();
                if (news.Count > 0 && (quiet || _feedbackWin is null && !SheetShowsFeedback()))
                    Notify(news.Count == 1 && news[0].ReplyCount > 0 ? L("Neue Antwort auf dein Feedback") : L("Neues zu deinem Feedback"),
                        news.Count == 1 ? news[0].Title : L("{0} Meldungen haben Neuigkeiten.", news.Count),
                        actionLabel: L("Öffnen"), action: () => { if (news.Count == 1) OpenFeedbackThread(news[0]); else OpenMyFeedback(check: false); },
                        stay: TimeSpan.FromSeconds(20));
            }
            else
            {
                if (status.Outcome is FeedbackOutcome.Offline or FeedbackOutcome.TooMany) store.Checked(DateTimeOffset.Now);   // try again in a few hours, not at every start
                _feedbackNote = status.Outcome switch
                {
                    FeedbackOutcome.Offline => L("Keine Verbindung zum Internet. Du siehst den letzten bekannten Stand."),
                    FeedbackOutcome.TooMany => L("Gerade wurde zu oft abgefragt. Bitte versuch es später noch einmal."),
                    _ => L("Der Stand ließ sich gerade nicht abfragen. Du siehst den letzten bekannten Stand."),
                };
            }
        }
        finally { _feedbackChecking = false; }
        RefreshFeedbackPage();
    }

    // ---- the pages: the list, and one report with its replies ----

    Action? _feedbackPage;   // builds the page that is shown (to show it anew after a check)

    void RefreshFeedbackPage()
    {
        if (_feedbackPage is null) return;
        if (_feedbackWin is not null || SheetShowsFeedback()) _feedbackPage();
    }

    bool SheetShowsFeedback() => AppPlatform.IsMobile && _feedbackPage is not null && _sheetLayer is { IsVisible: true, IsHitTestVisible: true }
        && _sheetTitle?.Text is { } t && (t == L("Mein Feedback") || FeedbackBook.Items.Any(i => i.Title == t));

    void ShowFeedbackPage(string title, Control content)
    {
        if (AppPlatform.IsMobile) { ShowSheet(title, content); return; }
        var page = new StackPanel { Spacing = 12, Margin = new(20) };
        page.Children.Add(new TextBlock { Text = title, Classes = { "h2" }, TextWrapping = TextWrapping.Wrap });
        page.Children.Add(content);
        var scroll = new ScrollViewer { Content = page, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        if (_feedbackWin is { } open) { open.Content = scroll; open.Title = title; return; }
        _feedbackWin = new Window
        {
            Title = title, Width = 580, Height = 640, MinWidth = 420, MinHeight = 360, Background = Res("BsSurface"), Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = scroll,
        };
        _feedbackWin.Closed += (_, _) => { _feedbackWin = null; _feedbackPage = null; };
        _feedbackWin.Show(this);
    }

    void CloseFeedbackPage()
    {
        _feedbackPage = null;
        if (_feedbackWin is { } w) w.Close(); else ShowSheet(null);
    }

    /// <summary>The list of the reports sent from this device.</summary>
    void OpenMyFeedback(bool check = true)
    {
        _feedbackPage = () => ShowFeedbackPage(L("Mein Feedback"), FeedbackListView());
        _feedbackPage();
        if (check && !_feedbackChecking) _ = CheckFeedbackAsync(quiet: false);
    }

    Control FeedbackListView()
    {
        var box = new StackPanel { Spacing = 10 };
        box.Children.Add(new TextBlock
        {
            Text = L("Hier siehst du, was du von diesem Gerät geschickt hast, wie es darum steht und meine Antworten. Alles davon ist öffentlich auf GitHub zu lesen."),
            Classes = { "caption" }, TextWrapping = TextWrapping.Wrap,
        });
        var items = FeedbackBook.Items;
        if (items.Count == 0)
        {
            box.Children.Add(new Border
            {
                Classes = { "card" },
                Child = new TextBlock { Text = L("Du hast von diesem Gerät noch nichts geschickt. Sobald du einen Fehler meldest oder eine Idee schickst, steht sie hier."), TextWrapping = TextWrapping.Wrap },
            });
        }
        foreach (var item in items) box.Children.Add(FeedbackRow(item));
        if (_feedbackNote.Length > 0) box.Children.Add(new TextBlock { Text = _feedbackNote, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });

        var newBtn = new Button { Content = L("Neue Meldung …"), Classes = { "primary" } };
        newBtn.Click += (_, _) => { CloseFeedbackPage(); Dispatcher.UIThread.Post(() => OpenFeedback(FeedbackKind.Feedback), DispatcherPriority.Background); };
        var refresh = new Button { Content = L("Aktualisieren"), IsEnabled = items.Count > 0 && !_feedbackChecking };
        refresh.Click += (_, _) => _ = CheckFeedbackAsync(quiet: false);
        var row = new ButtonRow { Margin = new(0, 4, 0, 0) };
        row.Children.Add(newBtn); row.Children.Add(refresh);
        if (!AppPlatform.IsMobile)
        {
            var close = new Button { Content = L("Schließen") };
            close.Click += (_, _) => CloseFeedbackPage();
            row.Children.Add(close);
        }
        box.Children.Add(row);
        return box;
    }

    Control FeedbackRow(FeedbackItem item)
    {
        var top = new DockPanel();
        var chip = StateChip(item.State);
        DockPanel.SetDock(chip, Dock.Right);
        top.Children.Add(chip);
        top.Children.Add(new TextBlock
        {
            Text = $"{KindName(item.Kind)} · {L("Nr. {0}", item.Number)} · {item.SentAt.LocalDateTime:d}", Classes = { "caption" },
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var title = new TextBlock { Text = item.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        bottom.Children.Add(new TextBlock
        {
            Text = item.ReplyCount switch { 0 => L("Noch keine Antwort"), 1 => L("1 Antwort"), var n => L("{0} Antworten", n) },
            Classes = { "caption" }, VerticalAlignment = VerticalAlignment.Center,
        });
        if (item.Unread) bottom.Children.Add(NewBadge());
        var content = new StackPanel { Spacing = 4, Children = { top, title, bottom } };
        var btn = new Button
        {
            Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new(14, 10), Background = Res("BsCard"), BorderBrush = Res("BsBorder"), BorderThickness = new(1), CornerRadius = new(12),
        };
        AutomationName(btn, item.Title);
        btn.Click += (_, _) => OpenFeedbackThread(item);
        return btn;
    }

    static void AutomationName(Control c, string name) => Avalonia.Automation.AutomationProperties.SetName(c, name);

    Border NewBadge() => new()
    {
        Background = Res("BsAccent"), CornerRadius = new(8), Padding = new(7, 1),
        Child = new TextBlock { Text = L("Neu"), FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Res("BsAccentFg") ?? Brushes.White },
    };

    string KindName(FeedbackKind k) => k switch { FeedbackKind.Bug => L("Fehler"), FeedbackKind.Idea => L("Idee"), _ => L("Feedback") };

    string StateName(FeedbackState s) => s switch
    {
        FeedbackState.Open => L("Offen"),
        FeedbackState.Done => L("Erledigt"),
        FeedbackState.Closed => L("Geschlossen"),
        FeedbackState.Gone => L("Nicht mehr da"),
        _ => L("Gesendet"),
    };

    Border StateChip(FeedbackState s)
    {
        var color = s switch
        {
            FeedbackState.Open => Color.Parse("#3B82F6"),
            FeedbackState.Done => Color.Parse("#2F9E5B"),
            FeedbackState.Closed or FeedbackState.Gone => Color.Parse("#8A8F98"),
            _ => Color.Parse("#E0912F"),
        };
        return new Border
        {
            Background = new SolidColorBrush(color, 0.16), BorderBrush = new SolidColorBrush(color, 0.55), BorderThickness = new(1),
            CornerRadius = new(9), Padding = new(8, 1), VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0),
            Child = new TextBlock { Text = StateName(s), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(color) },
        };
    }

    /// <summary>One report: the user's text and the developer's replies, like a short conversation.</summary>
    void OpenFeedbackThread(FeedbackItem item)
    {
        FeedbackBook.MarkRead(item.Number);
        UpdateFeedbackBadge();
        _feedbackPage = () => ShowFeedbackPage(item.Title, FeedbackThreadView(item));
        _feedbackPage();
    }

    Control FeedbackThreadView(FeedbackItem item)
    {
        var box = new StackPanel { Spacing = 10 };
        var meta = new DockPanel();
        var chip = StateChip(item.State);
        chip.Margin = new(0);
        DockPanel.SetDock(chip, Dock.Left);
        meta.Children.Add(chip);
        meta.Children.Add(new TextBlock
        {
            Text = $"{KindName(item.Kind)} · {L("Nr. {0}", item.Number)}", Classes = { "caption" }, Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        box.Children.Add(meta);
        var explain = item.State switch
        {
            FeedbackState.Sent => L("Angekommen. Der Stand wird abgefragt, sobald eine Verbindung da ist."),
            FeedbackState.Done => L("Erledigt: Das Thema ist abgeschlossen, meist ist es im nächsten Update dabei."),
            FeedbackState.Closed => L("Geschlossen, ohne dass sich etwas ändert (zum Beispiel weil es schon eine gleiche Meldung gibt)."),
            FeedbackState.Gone => L("Diese Meldung ist auf GitHub nicht mehr zu finden."),
            _ => null,
        };
        if (explain is not null) box.Children.Add(new TextBlock { Text = explain, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });

        box.Children.Add(Bubble(L("Du"), item.SentAt, new TextBlock { Text = item.Body, TextWrapping = TextWrapping.Wrap }, mine: true));
        var md = new MarkdownView(OpenUrl, Res);
        foreach (var r in item.Replies)
        {
            if (r.Mine)
            {
                box.Children.Add(Bubble(L("Du"), r.At, new TextBlock { Text = r.Body, TextWrapping = TextWrapping.Wrap }, mine: true));
                continue;
            }
            var body = new StackPanel { Spacing = 6 };
            foreach (var b in md.Render(r.Body)) body.Children.Add(b.Control);
            box.Children.Add(Bubble(L("Antwort von BibleStudy"), r.At, body, mine: false));
        }
        if (item.ReplyCount == 0 && item.State is FeedbackState.Sent or FeedbackState.Open)
            box.Children.Add(new TextBlock
            {
                Text = L("Noch keine Antwort. Sobald ich antworte, bekommst du hier beim Start einen Hinweis."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap,
            });

        if (item.State != FeedbackState.Gone && item.Number > 0) box.Children.Add(FeedbackAnswerBox(item));

        var row = new ButtonRow { Margin = new(0, 4, 0, 0) };
        var back = new Button { Content = L("Zurück") };
        back.Click += (_, _) => OpenMyFeedback(check: false);
        row.Children.Add(back);
        if (item.Url is { } url)
        {
            var gh = new Button { Content = L("Auf GitHub ansehen") };
            gh.Click += (_, _) => OpenUrl(url);
            row.Children.Add(gh);
        }
        var remove = new Button { Content = L("Aus der Liste entfernen"), Classes = { "link" } };
        ToolTip.SetTip(remove, L("Nimmt die Meldung nur aus dieser Liste. Auf GitHub bleibt sie stehen."));
        remove.Click += (_, _) => { FeedbackBook.Remove(item.Number); UpdateFeedbackBadge(); OpenMyFeedback(check: false); };
        row.Children.Add(remove);
        box.Children.Add(row);
        return box;
    }

    string _feedbackDraft = "";
    int _feedbackDraftFor;

    /// <summary>The field to answer: the text goes through the relay as a comment on the issue (public, like the report).</summary>
    Control FeedbackAnswerBox(FeedbackItem item)
    {
        if (_feedbackDraftFor != item.Number) { _feedbackDraft = ""; _feedbackDraftFor = item.Number; }
        var box = new StackPanel { Spacing = 8, Margin = new(0, 6, 0, 0) };
        box.Children.Add(new TextBlock { Text = L("Antworten"), FontWeight = FontWeight.SemiBold });
        var text = new TextBox
        {
            Text = _feedbackDraft, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80, MaxHeight = 220,
            MaxLength = FeedbackClient.MaxReply, Watermark = L("Schreib hier zurück, zum Beispiel ob es jetzt geht …"),
        };
        AutomationName(text, L("Antworten"));
        box.Children.Add(text);
        var note = new TextBlock
        {
            Text = L("Deine Antwort erscheint öffentlich auf GitHub unter deiner Meldung. Links werden dort nur als Text gezeigt."),
            Classes = { "caption" }, TextWrapping = TextWrapping.Wrap,
        };
        var send = new Button { Content = L("Antwort senden"), Classes = { "primary" }, IsEnabled = text.Text?.Trim().Length >= 2 };
        text.TextChanged += (_, _) => { _feedbackDraft = text.Text ?? ""; send.IsEnabled = _feedbackDraft.Trim().Length >= 2; };
        send.Click += async (_, _) =>
        {
            var body = (text.Text ?? "").Trim();
            if (body.Length < 2) return;
            send.IsEnabled = false; text.IsEnabled = false;
            note.Text = L("Wird gesendet …");
            var r = await FeedbackClient.ReplyAsync(_http, FeedbackBook.Device, item.Number, body);
            text.IsEnabled = true;
            if (r.Outcome == FeedbackOutcome.Sent)
            {
                FeedbackBook.AddMine(item.Number, r.Id, body, r.At == default ? DateTimeOffset.Now : r.At);
                _feedbackDraft = "";
                OpenFeedbackThread(item);
                return;
            }
            if (r.Problem == FeedbackReplyProblem.Gone) { FeedbackBook.Apply(new FeedbackStatus(FeedbackOutcome.Sent, [], [item.Number]), DateTimeOffset.Now); }
            send.IsEnabled = true;
            note.Text = r.Outcome switch
            {
                FeedbackOutcome.Offline => L("Keine Verbindung zum Internet. Deine Antwort bleibt hier stehen, versuch es später noch einmal."),
                FeedbackOutcome.TooMany => L("Gerade kamen zu viele Antworten. Bitte versuch es später noch einmal."),
                _ when r.Problem == FeedbackReplyProblem.Links => L("Bitte höchstens 3 Links in eine Antwort."),
                _ when r.Problem == FeedbackReplyProblem.Long => L("Die Antwort ist zu lang (höchstens {0} Zeichen).", FeedbackClient.MaxReply),
                _ when r.Problem == FeedbackReplyProblem.Gone => L("Diese Meldung ist auf GitHub nicht mehr zu finden."),
                _ when r.Problem == FeedbackReplyProblem.Locked => L("Auf diese Meldung kann man nicht mehr antworten. Schick gern eine neue Meldung."),
                _ => L("Die Antwort ließ sich gerade nicht senden. Bitte versuch es später noch einmal."),
            };
        };
        var row = new ButtonRow();
        row.Children.Add(send);
        box.Children.Add(row);
        box.Children.Add(note);
        return box;
    }

    Control Bubble(string who, DateTimeOffset at, Control body, bool mine)
    {
        var head = new TextBlock
        {
            Text = at > DateTimeOffset.MinValue ? $"{who} · {at.LocalDateTime:g}" : who, Classes = { "caption" }, FontWeight = FontWeight.SemiBold,
        };
        return new Border
        {
            Background = mine ? Res("BsAccentSoft") : Res("BsCard"), BorderBrush = Res("BsBorder"), BorderThickness = new(mine ? 0 : 1),
            CornerRadius = mine ? new CornerRadius(14, 14, 4, 14) : new CornerRadius(14, 14, 14, 4), Padding = new(14, 10),
            Margin = mine ? new Thickness(36, 0, 0, 0) : new Thickness(0, 0, 36, 0),
            Child = new StackPanel { Spacing = 6, Children = { head, body } },
        };
    }
}
