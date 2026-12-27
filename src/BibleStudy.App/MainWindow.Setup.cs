using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Providers;

namespace BibleStudy.App;

/// <summary>
/// The setup on the very first start: language, a translation to read, and what to fetch now so that it works offline later.
/// Everything can be skipped and changed in the settings at any time.
/// </summary>
public partial class MainWindow
{
    static readonly Dictionary<string, string> LanguageNames = new() { ["de"] = "German", ["en"] = "English", ["es"] = "Spanish", ["fr"] = "French", ["ru"] = "Russian" };

    /// <summary>Returns when the setup window is closed.</summary>
    async Task RunSetupWizardAsync()
    {
        var done = new TaskCompletionSource();
        var languages = Loc.Languages.ToList();
        var chosenCode = Loc.Code;
        var title = new TextBlock { Text = L("Willkommen bei BibleStudy"), FontSize = 24, FontWeight = FontWeight.SemiBold };
        var intro = new TextBlock { Text = L("Sieben kurze Schritte. Alles lässt sich später in den Einstellungen ändern, und du kannst jeden Schritt überspringen."), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };

        var langBox = new ComboBox { ItemsSource = languages.Select(l => l.Name).ToList(), SelectedIndex = Math.Max(0, languages.FindIndex(l => l.Code == Loc.Code)), HorizontalAlignment = HorizontalAlignment.Stretch };
        var transBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        void FillTranslations()
        {
            var wanted = LanguageNames.GetValueOrDefault(chosenCode, "English");
            var list = _all.Where(t => t.LanguageName == wanted).OrderBy(t => t.Name).ToList();
            if (list.Count == 0) list = _all.Where(t => t.LanguageName == "English").OrderBy(t => t.Name).ToList();
            transBox.ItemsSource = list;
            // the usual Bible of the language (KJV, Luther …) first; before, the first free one by name came (for English "AAB – Accessible Ancients Bible")
            transBox.SelectedItem = list.FirstOrDefault(t => t.Id == FirstBible(chosenCode)) ?? list.FirstOrDefault(t => t.License.PublicDomain) ?? list.FirstOrDefault();
        }
        FillTranslations();
        var note = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        langBox.SelectionChanged += (_, _) =>
        {
            if (langBox.SelectedIndex < 0) return;
            chosenCode = languages[langBox.SelectedIndex].Code; FillTranslations();
            note.Text = chosenCode == Loc.Code ? "" : LText(chosenCode, "Die neue Sprache gilt nach einem Neustart des Programms.");
        };

        // everything is loaded right after the setup, on a page with its progress (MainWindow.AutoResources.cs)
        var load = new CheckBox { Content = new TextBlock { Text = L("Alles gleich laden (empfohlen)"), TextWrapping = TextWrapping.Wrap }, IsChecked = _settings.AutoBasics && !OperatingSystem.IsBrowser() };
        var loadNote = new TextBlock { Text = L("Übersetzung, Suche, Querverweise, Wörterbücher, Grundtext und Karte kommen einmal am Anfang (ca. {0}). Danach wartest du nicht mehr, und fast alles geht ohne Internet.", MbText(BasicMb())), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        var go = new Button { Content = L("Los geht’s"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
        var skip = new Button { Content = L("Überspringen"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 8, 0) };

        var colors = AccentChoice();
        // a new installation starts simple: the setup shows it chosen, and one tap gives the whole program
        SetEasyMode(true, quiet: true);
        var mode = ModeChoice();
        _settings.ScenesAsked = true;   // asked here, not a second time after an update
        _settings.ErrorReportsAsked = true;
        var stack = new StackPanel { Spacing = 8, Margin = new(AppPlatform.IsMobile ? 0 : 24) };
        if (!AppPlatform.IsMobile) stack.Children.Add(title);
        stack.Children.Add(intro);
        stack.Children.Add(new TextBlock { Text = L("1. Sprache des Programms"), FontWeight = FontWeight.SemiBold, Margin = new(0, 10, 0, 0) });
        stack.Children.Add(langBox); stack.Children.Add(note);
        stack.Children.Add(new TextBlock { Text = L("2. Wie viel möchtest du sehen?"), FontWeight = FontWeight.SemiBold, Margin = new(0, 10, 0, 0) });
        stack.Children.Add(mode);
        stack.Children.Add(new TextBlock { Text = L("3. Welche Akzentfarbe magst du?"), FontWeight = FontWeight.SemiBold, Margin = new(0, 10, 0, 0) });
        stack.Children.Add(colors);
        stack.Children.Add(new TextBlock { Text = L("4. Möchtest du Landschaften sehen?"), FontWeight = FontWeight.SemiBold, Margin = new(0, 10, 0, 0) });
        stack.Children.Add(SceneChoice());
        stack.Children.Add(new TextBlock { Text = L("5. Übersetzung zum Lesen"), FontWeight = FontWeight.SemiBold, Margin = new(0, 10, 0, 0) });
        stack.Children.Add(transBox);
        stack.Children.Add(new TextBlock { Text = L("6. Daten gleich laden"), FontWeight = FontWeight.SemiBold, Margin = new(0, 10, 0, 0) });
        stack.Children.Add(load); stack.Children.Add(loadNote);
        stack.Children.Add(new TextBlock { Text = L("7. Fehler automatisch melden?"), FontWeight = FontWeight.SemiBold, Margin = new(0, 10, 0, 0) });
        stack.Children.Add(new TextBlock { Text = ErrorReportsText, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        stack.Children.Add(ErrorReportsChoice());
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { skip, go } });

        Window? win = null;
        void Finish()
        {
            if (win is not null) { win.Close(); return; }
            // (the phone: the sheet; an update or the end of the program in the middle of it brings the setup back at the next start)
            if (!_exiting) { _settings.SetupDone = true; SaveSettings(); }
            ShowSheet(null);
            done.TrySetResult();
        }
        if (AppPlatform.IsMobile)
        {
            ShowSheet(L("Willkommen bei BibleStudy"), stack);
            _sheetReturn = () => { if (!_exiting) { _settings.SetupDone = true; SaveSettings(); } done.TrySetResult(); };   // closed with a swipe or a tap beside it
            WireSetup();
            await done.Task;
            return;
        }
        win = new Window { Title = L("Einrichtung"), Width = 560, SizeToContent = SizeToContent.Height, MinWidth = 420, CanResize = false, Background = Res("BsSurface"), Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = stack };
        win.Closed += (_, _) =>
        {
            // an update or the end of the program in the middle of it: the setup comes back at the next start
            if (!_exiting) { _settings.SetupDone = true; SaveSettings(); }
            done.TrySetResult();
        };
        WireSetup();
        win.Show(this);
        await done.Task;

        void WireSetup()
        {
            skip.Click += (_, _) => Finish();
            go.Click += (_, _) =>
            {
                go.IsEnabled = skip.IsEnabled = langBox.IsEnabled = transBox.IsEnabled = false;
                if (transBox.SelectedItem is TranslationInfo t)
                {
                    LanguageBox.SelectedItem = t.LanguageName;
                    TranslationBox.SelectedItem = _all.FirstOrDefault(x => x.Id == t.Id) ?? t;
                    _settings.TranslationId = t.Id;   // the restart for a new language may come before its first chapter is there
                }
                _settings.AutoBasics = load.IsChecked == true;
                _settings.Language = chosenCode; _settings.SetupDone = true; SaveSettings();
                Finish();
                if (chosenCode != Loc.Code) Restart();
            };
        }
    }

    /// <summary>Two large choices side by side: simple mode (the essentials, for a start) or the whole program. A tap applies it at once.</summary>
    Control ModeChoice()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var cards = new List<(Button Card, bool Easy)>();
        void Paint()
        {
            foreach (var (card, easy) in cards)
            {
                var on = easy == _settings.EasyMode;
                card.BorderThickness = new(on ? 2 : 1);
                card.BorderBrush = Res(on ? "BsAccent" : "BsBorder");
                card.Background = Res(on ? "BsSurface2" : "BsSurface");
            }
        }
        Button Card(bool easy, string icon, string title, string text, string? badge)
        {
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new Icon { Data = Geometry.Parse(icon), IconSize = 18, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap } } };
            var body = new StackPanel { Spacing = 6, Children = { head, new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap } } };
            if (badge is not null) body.Children.Add(new TextBlock { Text = badge, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Res("BsAccent") });
            var b = new Button
            {
                Content = body, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new(14, 12), CornerRadius = new(12), MinHeight = 0,
            };
            Avalonia.Automation.AutomationProperties.SetName(b, title);
            b.Click += (_, _) => { SetEasyMode(easy, quiet: true); Paint(); };
            cards.Add((b, easy));
            return b;
        }
        var simple = Card(true, "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z", L("Einfach"),
            L("Lesen, markieren, merken, Notizen und Suche. Weniger Knöpfe, leichter Einstieg."), L("Empfohlen für den Anfang"));
        var full = Card(false, "M3 3h7v7H3z M14 3h7v7h-7z M14 14h7v7h-7z M3 14h7v7H3z", L("Alle Funktionen"),
            L("Dazu Grundtext, Wortstudie, Graphen, Dokumente, Predigt, Zusammen studieren und KI."), null);
        Grid.SetColumn(full, 2);
        grid.Children.Add(simple); grid.Children.Add(full);
        Paint();
        var hint = new TextBlock { Text = L("Umschalten geht jederzeit in den Einstellungen; dabei geht nichts verloren."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) };
        return new StackPanel { Children = { grid, hint } };
    }

    /// <summary>The ready-made accent colours as large dots with their names; a tap shows the colour in the whole program at once.</summary>
    Control AccentChoice()
    {
        var row = new WrapPanel();
        void Build()
        {
            row.Children.Clear();
            var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
            foreach (var (name, light, darkHex) in Accents)
            {
                var on = name == _settings.Accent;
                var dot = new Border
                {
                    Width = 36, Height = 36, CornerRadius = new(18), HorizontalAlignment = HorizontalAlignment.Center,
                    Background = new SolidColorBrush(Color.Parse(dark ? darkHex : light)),
                    BorderThickness = new(on ? 3 : 0), BorderBrush = Res("BsText"),
                    Child = on ? new TextBlock { Text = "✓", Foreground = Res("BsAccentFg"), FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
                };
                var captured = name;
                var item = new PressCard
                {
                    Act = () => { ApplyAccent(captured); BuildAccentPanel(); Build(); }, CornerRadius = new(10),
                    Width = 66, Margin = new(0, 2, 4, 2), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Background = Brushes.Transparent,
                    Child = new StackPanel { Spacing = 4, Children = { dot, new TextBlock { Text = L(name), Classes = { "caption" }, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal } } },
                };
                item.OnPress((_, _) => { ApplyAccent(captured); BuildAccentPanel(); Build(); });
                row.Children.Add(item);
            }
        }
        Build();
        ActualThemeVariantChanged += (_, _) => Build();
        return row;
    }
}
