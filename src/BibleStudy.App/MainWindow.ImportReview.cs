using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The page before a Bible from a file is taken over: what was read, how the text will look (verses everybody knows, in the font of the reader), which books are whole,
/// and everything the check found doubtful. Nothing is stored before the person says so here.
/// </summary>
public partial class MainWindow
{
    /// <summary>What the person decided: the Bible to store (with the name and language they gave it), or another character set to read the file with.</summary>
    internal sealed record ReviewAnswer(ParsedBible? Bible, string? Charset = null, bool Again = false);

    /// <summary>Set by automated tests: answers the page without showing it.</summary>
    internal Func<ParsedBible, ImportReview, ReviewAnswer>? AnswerReview;

    const string IcoWarn = "M12 9v5M12 17.5v.01M10.3 3.9 2.4 17.6A2 2 0 0 0 4.1 20.6h15.8a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z";

    async Task<ReviewAnswer> ReviewImportAsync(ParsedBible bible, ImportReview review, string? charset)
    {
        if (AnswerReview is { } test) return test(bible, review);
        var answer = new ReviewAnswer(null);
        var win = new Window
        {
            Title = L("Import prüfen"), Width = 780, Height = Math.Min(860, Math.Max(520, Bounds.Height - 40)), Background = Res("BsBackground"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var (body, nameBox, shortBox, langBox) = ReviewPage(bible, review, charset, picked => { answer = new ReviewAnswer(null, picked, true); win.Close(); });

        var take = new Button { Content = review.Result == ImportReview.Verdict.Bad ? L("Trotzdem übernehmen") : L("Bibel übernehmen"), MinWidth = 150, HorizontalContentAlignment = HorizontalAlignment.Center };
        take.Classes.Add(review.Result == ImportReview.Verdict.Bad ? "destructive" : "primary");
        var cancel = new Button { Content = L("Abbrechen"), MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        take.Click += (_, _) =>
        {
            var name = nameBox.Text?.Trim() is { Length: > 0 } n ? n : bible.Name;
            var shortName = shortBox.Text?.Trim() is { Length: > 0 } s ? s : bible.ShortName;
            answer = new ReviewAnswer(bible with { Name = name, ShortName = shortName, LanguageCode = LanguageGuess.Normalize(langBox.Text) ?? bible.LanguageCode });
            win.Close();
        };
        cancel.Click += (_, _) => win.Close();
        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; win.Close(); } };
        var buttons = new Border { BorderBrush = Res("BsSeparator"), BorderThickness = new(0, 1, 0, 0), Padding = new(IsPhone ? 16 : 24, 12), Child = new ButtonRow { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, take } } };
        DockPanel.SetDock(buttons, Dock.Bottom);
        win.Content = new DockPanel { Children = { buttons, new ScrollViewer { Content = body } } };
        await ShowModalAsync(win);
        return answer;
    }

    /// <summary>The page itself (its own method, so a test can look at it without a window).</summary>
    internal (Control Page, TextBox Name, TextBox Short, TextBox Language) ReviewPage(ParsedBible bible, ImportReview review, string? charset, Action<string?> readWith)
    {
        var page = new StackPanel { Spacing = 14, Margin = new(IsPhone ? 16 : 24, 20, IsPhone ? 16 : 24, 24) };

        // ---- the verdict
        var good = review.Result == ImportReview.Verdict.Good; var bad = review.Result == ImportReview.Verdict.Bad;
        var color = VerdictColor(review.Result);
        var words = new StackPanel
        {
            Spacing = 4, Margin = new(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = good ? L("Alles sauber eingelesen") : bad ? L("So stimmt der Text noch nicht") : L("Eingelesen, ein paar Stellen anschauen"), FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = Summary(review), TextWrapping = TextWrapping.Wrap, Foreground = Res("BsMuted"), LineHeight = 21 },
            },
        };
        var sign = MessageSign(good ? IcoCheck : IcoWarn, color, 48); DockPanel.SetDock(sign, Dock.Left); sign.VerticalAlignment = VerticalAlignment.Top;
        page.Children.Add(new DockPanel { Children = { sign, words } });
        // what the check found, in a word each; a click leads to it
        var cards = review.Points.Select(PointCard).ToList();
        if (cards.Count > 0)
        {
            var found = new ButtonRow();
            foreach (var (p, card) in review.Points.Zip(cards))
            {
                var tint = VerdictColor(p.Weight);
                var chip = new Button { Content = p.Title + (p.Count > 1 ? "  " + Number(p.Count) : ""), Background = new SolidColorBrush(tint, 0.14), BorderBrush = new SolidColorBrush(tint, 0.55), BorderThickness = new(1), CornerRadius = new(16), Padding = new(12, 6) };
                chip.Click += (_, _) => card.BringIntoView(new Avalonia.Rect(0, 0, 1, Math.Max(card.Bounds.Height, 400)));
                found.Children.Add(chip);
            }
            page.Children.Add(found);
        }

        // ---- name and language, as they will stand in the list
        var name = new TextBox { Text = bible.Name, HorizontalAlignment = HorizontalAlignment.Stretch }; AutomationProperties.SetName(name, L("Name"));
        var shortName = new TextBox { Text = bible.ShortName, Width = 130, MaxLength = 16 }; AutomationProperties.SetName(shortName, L("Kürzel"));
        var language = new TextBox { Text = bible.LanguageCode, Width = 80, MaxLength = 12 }; AutomationProperties.SetName(language, L("Sprache"));
        var languageName = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Res("BsMuted"), TextWrapping = TextWrapping.Wrap };
        void NameLanguage() => languageName.Text = LanguageLabel(language.Text) + (bible.DetectedLanguage is { } d && d == LanguageGuess.Normalize(language.Text) ? "  ·  " + L("am Text erkannt") : "");
        NameLanguage(); language.TextChanged += (_, _) => NameLanguage();
        page.Children.Add(ReviewCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Labelled(L("Name"), name),
                new WrapPanel { ItemSpacing = 16, LineSpacing = 10, Children = { Labelled(L("Kürzel"), shortName), Labelled(L("Sprache"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { language, languageName } }) } },
            },
        }));

        // ---- how it will look
        if (review.Samples.Count > 0)
        {
            var text = new StackPanel { Spacing = 10 };
            text.Children.Add(ReviewTitle(L("SO SIEHT DER TEXT IM LESE-REITER AUS")));
            var rtl = LanguageGuess.IsRightToLeft(string.Concat(review.Samples.SelectMany(v => v.Segments).Select(s => s.Text)));
            foreach (var v in review.Samples) text.Children.Add(SampleVerse(bible, v, rtl));
            if (bible.Log is { } log && (charset is not null || log.Count(ImportLog.Kind.CharsetRead) + log.Count(ImportLog.Kind.UnsureCharset) > 0 || review.Points.Any(p => p.Weight == ImportReview.Verdict.Bad && p.Title == L("Unlesbare Zeichen"))))
            {
                var used = charset ?? log.Entries.FirstOrDefault(e => e.Kind is ImportLog.Kind.CharsetRead or ImportLog.Kind.UnsureCharset)?.Text;
                var sets = new ComboBox { MinWidth = 260, MaxWidth = 420, ItemsSource = new[] { L("automatisch") }.Concat(TextDecoder.Sets.Select(s => $"{s.Languages}  ({s.Name})")).ToList(), SelectedIndex = Array.FindIndex(TextDecoder.Sets, s => string.Equals(s.Name, used, StringComparison.OrdinalIgnoreCase)) + 1 };
                sets.SelectionChanged += (_, _) => readWith(sets.SelectedIndex <= 0 ? null : TextDecoder.Sets[sets.SelectedIndex - 1].Name);
                text.Children.Add(new Border { Height = 1, Background = Res("BsSeparator"), Margin = new(0, 4) });
                text.Children.Add(Labelled(L("Sind Buchstaben falsch? Dann lies die Datei mit einem anderen Zeichensatz:"), new Border { Classes = { "pill" }, Child = sets, HorizontalAlignment = HorizontalAlignment.Left }));
            }
            page.Children.Add(ReviewCard(text));
        }

        // ---- which books are there
        page.Children.Add(ReviewCard(BookShelf(review)));

        // ---- what the check found
        page.Children.AddRange(cards);
        if (good) page.Children.Add(ReviewCard(new TextBlock { Text = L("Geprüft: jede Versnummer in jedem Kapitel, alle Schriftzeichen, Reste von Formatcodes, verklebte, doppelte und leere Verse. Nichts Auffälliges."), TextWrapping = TextWrapping.Wrap, LineHeight = 21 }));

        if (review.Repaired.Count > 0)
        {
            var done = new StackPanel { Spacing = 6, Children = { ReviewTitle(L("AUTOMATISCH IN ORDNUNG GEBRACHT")) } };
            foreach (var r in review.Repaired) done.Children.Add(IconLine(IcoCheck, VerdictColor(ImportReview.Verdict.Good), r));
            page.Children.Add(ReviewCard(done));
        }
        return (page, name, shortName, language);
    }

    static string Number(int n) => n.ToString("N0", CultureInfo.CurrentUICulture);

    static string Summary(ImportReview r)
    {
        var books = new List<string>();
        if (r.OldBooks > 0) books.Add(L("{0} aus dem Alten Testament", r.OldBooks));
        if (r.NewBooks > 0) books.Add(L("{0} aus dem Neuen Testament", r.NewBooks));
        if (r.LateBooks > 0) books.Add(L("{0} Spätschriften", r.LateBooks));
        var parts = new List<string> { L("{0} Bücher", r.Books) + (books.Count > 0 ? " (" + string.Join(", ", books) + ")" : ""), L("{0} Kapitel", Number(r.Chapters)), L("{0} Verse", Number(r.Verses)) };
        if (r.Notes > 0) parts.Add(L("{0} Fußnoten", Number(r.Notes)));
        if (r.Headings > 0) parts.Add(L("{0} Überschriften", Number(r.Headings)));
        return string.Join("  ·  ", parts);
    }

    static string LanguageLabel(string? code)
    {
        if (LanguageGuess.Normalize(code) is not { } known) return "";
        try
        {
            var c = CultureInfo.GetCultureInfo(known);
            return c.EnglishName.StartsWith("Unknown", StringComparison.Ordinal) || c.NativeName == known ? known : c.NativeName;
        }
        catch (CultureNotFoundException) { return known; }
    }

    Color VerdictColor(ImportReview.Verdict v) => v switch
    {
        ImportReview.Verdict.Good => Res("BsSuccess") is ISolidColorBrush { Color: var ok } ? ok : Color.Parse("#2E7D4F"),
        ImportReview.Verdict.Bad => Res("BsDanger") is ISolidColorBrush { Color: var no } ? no : Color.Parse("#C23A2B"),
        _ => Color.Parse(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "#E3B65F" : "#A8730B"),
    };

    static Border ReviewCard(Control child) => new() { Classes = { "card" }, Child = child, HorizontalAlignment = HorizontalAlignment.Stretch };

    static TextBlock ReviewTitle(string text) => new() { Classes = { "eyebrow" }, Text = text, TextWrapping = TextWrapping.Wrap };

    static StackPanel Labelled(string label, Control box) => new() { Spacing = 4, Children = { new TextBlock { Classes = { "caption" }, Text = label, TextWrapping = TextWrapping.Wrap }, box } };

    Control IconLine(string icon, Color color, string text)
    {
        var sign = new Icon { Data = Geo(icon), IconSize = 16, Margin = new(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        sign.SetValue(TextElement.ForegroundProperty, new SolidColorBrush(color));
        DockPanel.SetDock(sign, Dock.Left);
        return new DockPanel { Children = { sign, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 } } };
    }

    /// <summary>A verse as the reader draws it: its place, then number and text in the reading font and the direction of the script.</summary>
    Control SampleVerse(ParsedBible bible, ParsedVerse v, bool rtl)
    {
        var line = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontFamily = ScriptureFont, FontSize = 19, LineHeight = 30,
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var number = new Run((v.EndVerse > v.Verse ? $"{v.Verse}–{v.EndVerse}" : v.Verse.ToString(CultureInfo.InvariantCulture)) + " ") { FontSize = 13, FontWeight = FontWeight.Bold, BaselineAlignment = BaselineAlignment.Top, Foreground = Res("BsVerseNumber") };
        line.Inlines!.Add(number);
        var room = 420;
        foreach (var s in v.Segments.Where(s => s.NoteId is null && s.Text.Length > 0))
        {
            if (room <= 0) { line.Inlines.Add(new Run(" …")); break; }
            var run = new Run(s.Text.Length > room ? s.Text[..room] : s.Text); room -= s.Text.Length;
            if (s.WordsOfJesus && _settings.JesusRed) run.Foreground = Res("BsJesus");
            line.Inlines.Add(run);
        }
        return new StackPanel { Spacing = 2, Children = { new TextBlock { Classes = { "caption" }, Text = PlaceLabel(v.Book, v.Chapter, v.Verse) }, line } };
    }

    static string PlaceLabel(string book, int chapter, int verse) =>
        $"{BookData.NameOf(book, BibleStudy.Core.Loc.Code)} {chapter}" + (verse > 0 ? (BibleStudy.Core.Loc.Code == "de" ? "," : ":") + verse : "");

    /// <summary>The books of the Bible as a shelf: a full spine is a whole book, a marked one has gaps, an empty place is a book that is not in the file.</summary>
    Control BookShelf(ImportReview review)
    {
        var there = review.Shelf.ToDictionary(s => s.Book);
        var ids = BookData.UsfmIds.Take(39).Concat(BookData.ExtraIds.Where(there.ContainsKey)).Concat(BookData.UsfmIds.Skip(39)).ToList();
        var shelf = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        var gaps = 0;
        for (var i = 0; i < ids.Count; i++)
        {
            var id = ids[i]; var has = there.TryGetValue(id, out var state); var gap = has && state.Missing > 0; if (gap) gaps++;
            var color = BookGradient((double)i / (ids.Count - 1));
            var spine = new Border
            {
                Width = 44, Height = 30, CornerRadius = new(6), BorderThickness = new(gap ? 2 : 1),
                BorderBrush = gap ? new SolidColorBrush(VerdictColor(ImportReview.Verdict.Look)) : has ? Brushes.Transparent : Res("BsSeparator"),
                Background = has ? new SolidColorBrush(color, 0.22) : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = ShelfLabel(id), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = has ? FontWeight.SemiBold : FontWeight.Normal, Foreground = has ? Res("BsText") : Res("BsMuted"), Opacity = has ? 1 : 0.55,
                },
            };
            var tip = BookData.NameOf(id, BibleStudy.Core.Loc.Code) + ": " + (!has ? L("nicht in der Datei") : L("{0} Verse", Number(state.Verses)) + (gap ? ", " + L("Lücken") : ""));
            ToolTip.SetTip(spine, tip); AutomationProperties.SetName(spine, tip);
            shelf.Children.Add(spine);
        }
        var said = gaps == 0 ? L("Blass umrandet: nicht in der Datei.") : L("Gelb umrandet: Dort fehlen Verse oder Kapitel. Blass umrandet: nicht in der Datei.");
        return new StackPanel { Spacing = 10, Children = { ReviewTitle(L("BÜCHER")), shelf, new TextBlock { Classes = { "caption" }, Text = said, TextWrapping = TextWrapping.Wrap, IsVisible = gaps > 0 || there.Count < 66 } } };
    }

    static string ShelfLabel(string id)
    {
        var name = (BookData.ShortName(id, BibleStudy.Core.Loc.Code) ?? BookData.NameOf(id, BibleStudy.Core.Loc.Code)).Replace(" ", "").Replace(".", "");
        return name.Length > 5 ? name[..5] : name;
    }

    Control PointCard(ImportReview.Point p)
    {
        var color = VerdictColor(p.Weight);
        var title = new TextBlock { Text = p.Title + (p.Count > 1 ? $"  ({Number(p.Count)})" : ""), FontWeight = FontWeight.SemiBold, FontSize = 15.5, TextWrapping = TextWrapping.Wrap };
        var sign = MessageSign(IcoWarn, color, 30); sign.Margin = new(0, 0, 12, 0); sign.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(sign, Dock.Left);
        var words = new StackPanel { Spacing = 6, Children = { title } };
        if (p.Detail.Length > 0) words.Children.Add(new TextBlock { Text = p.Detail, TextWrapping = TextWrapping.Wrap, Foreground = Res("BsMuted"), LineHeight = 21 });
        if (p.Places.Count > 0)
        {
            var list = new StackPanel { Spacing = 6, Margin = new(0, 4, 0, 0) };
            words.Children.Add(list);
            void Show(List<ImportReview.Place> told, int from, int to) { foreach (var place in told.Skip(from).Take(to - from)) list.Children.Add(PlaceLine(place)); }
            // places without a text of their own (missing verses) are short: they stand in one paragraph
            var bare = p.Places.Where(x => x.Text.Length == 0).ToList(); var told = p.Places.Where(x => x.Text.Length > 0).ToList();
            if (bare.Count > 0)
                list.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21, Text = string.Join("; ", bare.Select(x => PlaceLabel(x.Book, x.Chapter, x.Verse))) + (p.Count > p.Places.Count ? " …" : "") });
            if (told.Count > 0)
            {
                const int few = 4;
                Show(told, 0, few);
                if (told.Count > few)
                {
                    var more = new Button { Content = L("Weitere {0} zeigen", told.Count - few), HorizontalAlignment = HorizontalAlignment.Left };
                    more.Click += (_, _) => { words.Children.Remove(more); Show(told, few, told.Count); };
                    words.Children.Add(more);
                }
            }
        }
        return ReviewCard(new DockPanel { Children = { sign, words } });
    }

    static Control PlaceLine(ImportReview.Place p)
    {
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
        if (p.Book.Length > 0) line.Inlines!.Add(new Run(PlaceLabel(p.Book, p.Chapter, p.Verse) + (p.Text.Length > 0 ? "  " : "")) { FontWeight = FontWeight.SemiBold });
        if (p.Text.Length > 0) line.Inlines!.Add(new Run(p.Text));
        return line;
    }
}
