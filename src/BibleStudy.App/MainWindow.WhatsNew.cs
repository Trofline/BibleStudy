using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// "New in this version": the page after an update. The changes that matter most, each with a small picture and one or two sentences; the
/// whole patch notes are one click away. It is made from the release notes, so a release needs nothing more than those.
/// </summary>
public partial class MainWindow
{
    const int MostHighlights = 7;

    /// <summary>What a change is about, by the words of its title (then of its text), with the drawing (Lucide) and the landscape of its picture. The first that fits counts.</summary>
    static readonly (string[] Words, string Drawing, BookCategory Scene)[] ChangeTopics =
    [
        (["feedback", "rückmeld"], "M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z M8 9h8 M8 13h5", BookCategory.General),
        (["beta", "version", "update"], "M12 3v12 M7 10l5 5 5-5 M5 21h14", BookCategory.Acts),
        (["übersetz", "translat", "sprache", "language"], "M4 5h8 M8 3v2 M10.5 5c-.6 3.6-3 6.600-6.500 8 M5.500 8.500c1.200 2.200 3 3.800 5.500 4.500 M12 21l4.500-10L21 21 M13.600 17.500h5.800", BookCategory.Paul),
        (["kommentar", "commentar", "e-book"], "M4 19.500A2.500 2.500 0 0 1 6.500 17H20V3H6.500A2.500 2.500 0 0 0 4 5.500z M4 19.500A2.500 2.500 0 0 0 6.500 22H20v-5 M8 7h8 M8 11h5", BookCategory.MajorProphets),
        (["zusammen", "together", "freund", "friend"], "M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2 M9 11a4 4 0 1 0 0-8a4 4 0 0 0 0 8z M22 21v-2a4 4 0 0 0-3-3.870 M16 3.130a4 4 0 0 1 0 7.750", BookCategory.Gospels),
        (["sync", "abgleich"], "M21 12a9 9 0 0 1-15.500 6.200L3 16 M3 12a9 9 0 0 1 15.500-6.200L21 8 M21 3v5h-5 M3 21v-5h5", BookCategory.Acts),
        (["karte", "map", "reise", "journey", "globus", "globe"], "M12 22s7-6.200 7-12a7 7 0 1 0-14 0c0 5.800 7 12 7 12z M12 12.500a2.500 2.500 0 1 0 0-5a2.500 2.500 0 0 0 0 5z", BookCategory.Paul),
        (["vorlesen", "hören", "klang", "klänge", "read aloud", "listen", "sound", "audio"], "M11 5L6 9H3v6h3l5 4z M15.500 8.500a5 5 0 0 1 0 7 M18.500 5.500a9 9 0 0 1 0 13", BookCategory.Poetry),
        (["landschaft", "landscape", "design", "farbe", "color", "dunkel", "dark", "schrift", "font", "glas"], "M12 16a4 4 0 1 0 0-8a4 4 0 0 0 0 8z M12 2v2 M12 20v2 M4.900 4.900l1.400 1.400 M17.700 17.700l1.400 1.400 M2 12h2 M20 12h2 M4.900 19.100l1.400-1.400 M17.700 6.300l1.400-1.400", BookCategory.Poetry),
        (["markier", "mark", "textmarker"], "M9 11l-6 6v3h3l6-6 M22 12l-4.600 4.600a2 2 0 0 1-2.800 0l-5.200-5.200a2 2 0 0 1 0-2.800L14 4z", BookCategory.Gospels),
        (["notiz", "note", "dokument", "document"], "M12 20h9 M16.500 3.500a2.100 2.100 0 0 1 3 3L7 19l-4 1 1-4z", BookCategory.MinorProphets),
        (["suche", "search", "finden", "find"], "M11 19a8 8 0 1 0 0-16a8 8 0 0 0 0 16z M21 21l-4.300-4.300", BookCategory.History),
        (["handy", "phone", "android", "widget"], "M7 2h10a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z M11 18h2", BookCategory.General),
        (["schnell", "flüssig", "fast", "smooth", "ruckel"], "M13 2L4 14h7l-1 8 9-12h-7z", BookCategory.MinorProphets),
        (["reiter", "tab", "spalte", "column", "fenster", "window"], "M3 5h18v14H3z M3 10h18 M9 5v5", BookCategory.Law),
        (["les", "read", "kapitel", "chapter", "vers", "bibel", "bible"], "M12 7v14 M3 18a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1h5a4 4 0 0 1 4 4 4 4 0 0 1 4-4h5a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1h-6a3 3 0 0 0-3 3 3 3 0 0 0-3-3z", BookCategory.Gospels),
    ];

    const string StarDrawing = "M12 3l2.200 6.300L21 12l-6.800 2.700L12 21l-2.200-6.300L3 12l6.800-2.700z";
    const string ShieldDrawing = "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z M9 12l2 2 4-4";
    const string CheckDrawing = "M12 22a10 10 0 1 0 0-20a10 10 0 0 0 0 20z M8 12.500l2.800 2.800L16 9.500";

    static (string Drawing, BookCategory Scene) PictureOf(ReleaseHighlight h)
    {
        if (h.Kind == ChangeKind.Security) return (ShieldDrawing, BookCategory.History);
        if (h.Kind == ChangeKind.Fix) return (CheckDrawing, BookCategory.MinorProphets);
        foreach (var text in new[] { h.Title, h.Text })
            foreach (var (words, drawing, scene) in ChangeTopics)
                if (words.Any(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase))) return (drawing, scene);
        return (StarDrawing, BookCategory.Revelation);
    }

    /// <summary>By hand (command field): the running version, or the newest published one before it (a beta or a build of one's own).</summary>
    async Task ShowWhatsNewAsync()
    {
        if (_patchNotes is not null) { _patchNotes.Activate(); return; }
        _updater ??= new Updater(_http);
        try
        {
            var list = await _updater.ListAsync(AppPaths.Version);
            var current = Updater.Parse(AppPaths.Version);
            var at = list.FirstOrDefault(r => current is null || Updater.Parse(r.Version) is { } v && v <= current);
            if (at is null || !ShowWhatsNew(list, at, null)) ShowPatchNotes(list);
        }
        catch (Exception ex) { StatusText.Text = L("Die Patch Notes konnten nicht geladen werden: {0}", NetError.Describe(ex)); }
    }

    /// <param name="at">The version the page is about.</param>
    /// <param name="since">The version seen last: what came in the versions between belongs to it too.</param>
    /// <returns>False when the notes hold no single changes to show (the patch notes are the way then).</returns>
    bool ShowWhatsNew(List<ReleaseNote> list, ReleaseNote at, Version? since)
    {
        if (_patchNotes is not null) { _patchNotes.Activate(); return true; }
        var newest = Updater.Parse(at.Version);
        var changes = list.Where(r => r == at || (since is not null && Updater.Parse(r.Version) is { } v && v > since && v < newest))
            .SelectMany(r => ReleaseHighlights.Parse(Updater.NotesFor(r.Notes, Loc.Code))).ToList();
        if (changes.Count == 0) return false;
        var fixes = changes.Count(c => c.Kind == ChangeKind.Fix);
        var shown = changes.Where(c => c.Kind != ChangeKind.Fix).OrderBy(c => c.Kind).Take(MostHighlights).ToList();
        var more = changes.Count - fixes - shown.Count;
        if (shown.Count == 0) { shown = changes.Take(MostHighlights).ToList(); fixes = 0; more = changes.Count - shown.Count; }

        // the head: a landscape in the light of the hour, the words on its quiet left side
        var scene = new BookScene();
        scene.Show(new(BookCategory.Gospels, HomeView.Colors[BookCategory.Gospels], 0.6, 7, Card: true, Hour: BookScene.HourNow));
        var title = new TextBlock { Text = L("Neu in Version {0}", at.Version), FontSize = 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var sub = new TextBlock { Text = L("Das Wichtigste auf einen Blick"), FontSize = 14, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
        var head = new Border { Height = 132, ClipToBounds = true, Child = new Panel { Children = { scene, new StackPanel { Margin = new(24, 20), Spacing = 3, VerticalAlignment = VerticalAlignment.Top, Children = { title, sub } } } } };

        var rows = new StackPanel { Spacing = 16, Margin = new(24, 18, 24, 14) };
        var askScenes = SceneQuestionDue;
        if (askScenes) rows.Children.Add(SceneQuestionCard());
        foreach (var c in shown) rows.Children.Add(ChangeRow(c));
        var rest = new List<string>();
        if (more > 0) rest.Add(more == 1 ? L("1 weitere Neuerung") : L("{0} weitere Neuerungen", more));
        if (fixes > 0) rest.Add(fixes == 1 ? L("1 behobener Fehler") : L("{0} behobene Fehler", fixes));
        if (rest.Count > 0) rows.Children.Add(new TextBlock { Text = L("Außerdem: {0}", string.Join(", ", rest)), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });

        var win = new Window { Title = L("Neu in dieser Version"), Width = 600, Height = Math.Min(680, 230 + 92 * shown.Count + (askScenes ? 220 : 0)), MinWidth = 380, MinHeight = 320, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var ok = new Button { Content = L("Weiterlesen"), Classes = { "primary" }, IsDefault = true };
        var all = new Button { Content = L("Alle Änderungen"), Classes = { "ghost" } };
        ok.Click += (_, _) => win.Close();
        all.Click += (_, _) => { win.Close(); ShowPatchNotes(list, since); };
        var bar = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(24, 10, 24, 18), Children = { all, ok } };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom);
        win.Content = new DockPanel { Children = { head, bar, new FillScroll { Content = rows } } };
        win.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { e.Handled = true; win.Close(); } };
        win.Closed += (_, _) => { if (_patchNotes == win) _patchNotes = null; if (askScenes) SceneQuestionAnswered(); };
        _patchNotes = win;
        win.Show(this);
        Stagger(rows.Children.OfType<Control>(), 55);
        return true;
    }

    /// <summary>One change: its small picture (a landscape with a drawing), the title and a sentence or two.</summary>
    Control ChangeRow(ReleaseHighlight h)
    {
        var (drawing, kind) = PictureOf(h);
        var scene = new BookScene();
        scene.Show(new(kind, HomeView.Colors[kind], 0.5, (h.Title + h.Text).Length, Card: true, Hour: BookScene.HourNow));
        var icon = new Icon { Data = Geometry.Parse(drawing), IconSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetValue(Avalonia.Controls.Documents.TextElement.ForegroundProperty, Brushes.White);
        var disc = new Border { Width = 40, Height = 40, CornerRadius = new(20), Background = new SolidColorBrush(HomeView.Colors[kind], 0.92), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = icon };
        var picture = new Border { Width = 88, Height = 64, CornerRadius = new(14), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 0, 14, 0), Child = new Panel { Children = { scene, disc } } };
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        if (h.Title.Length > 0) words.Children.Add(new TextBlock { Text = h.Title, FontSize = 15.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (h.Text.Length > 0) words.Children.Add(new TextBlock { Text = ReleaseHighlights.Short(h.Text, 150), FontSize = 13.5, Opacity = 0.8, TextWrapping = TextWrapping.Wrap });
        DockPanel.SetDock(picture, Dock.Left);
        return new DockPanel { Children = { picture, words } };
    }
}

/// <summary>
/// A scrolling part that only fills what is left of its window: asked how high it would like to be, it says "nothing". So a window is never
/// taken for one whose form does not fit (App.KeepOnScreen), and the buttons under it stay in place.
/// </summary>
sealed class FillScroll : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return double.IsInfinity(availableSize.Height) ? size.WithHeight(0) : size;
    }
}
