using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The quick choice whether landscapes stand behind the text: a step of the setup for a new installation, and asked once of whoever had the
/// program before. After an update it is part of the page "New in this version"; when that page does not come (switched off, no internet, a
/// build that is not published) it is a small question of its own, so that there is never more than one window at a time.
/// </summary>
public partial class MainWindow
{
    bool _sceneQuestionShown;

    /// <summary>Still to be asked; whoever switched the landscapes off already gave the answer.</summary>
    bool SceneQuestionDue => !_settings.ScenesAsked && _settings.BookScenes;

    /// <summary>This start asks about the landscapes: other one-time notes wait for the next one.</summary>
    bool SceneQuestionThisStart => SceneQuestionDue || _sceneQuestionShown;

    /// <summary>After the start: the page after an update, which holds the question, or the question by itself.</summary>
    async Task PatchNotesThenQuestionsAsync()
    {
        await ShowPatchNotesIfNewAsync();
        await OfferScenesAsync();
        await OfferErrorReportsAsync();
    }

    async Task OfferScenesAsync()
    {
        // another window is open or still to come: wait for it (it may be the page that asks this itself)
        for (var i = 0; i < 90 && SceneQuestionDue && !_exiting && QuestionMustWait; i++) await Task.Delay(2000);
        if (_settings.ScenesAsked || _exiting) return;
        if (!SceneQuestionDue) { _settings.ScenesAsked = true; SaveSettings(); return; }
        if (QuestionMustWait) return;   // next start
        _sceneQuestionShown = true;
        await AskWithAsync(L("Möchtest du Landschaften sehen?"), SceneQuestionText, SceneChoice(), L("Fertig"));
        SceneQuestionAnswered();
    }

    /// <summary>Another window is open or still to come: a question of the start waits for it.</summary>
    bool QuestionMustWait => !IsVisible || OwnedWindows.Count > 0 || SplashWindow.IsShowing || _touring || _introLayer is not null || _patchNotesWaiting || _patchNotesChecking;

    static string SceneQuestionText => L("Hinter dem Kapitelkopf und auf der Startseite kann eine Landschaft stehen, passend zum Buch. Tippe an, was dir gefällt.");

    /// <summary>The question as a part of the page after an update.</summary>
    Control SceneQuestionCard()
    {
        _sceneQuestionShown = true;
        var card = new Border
        {
            CornerRadius = new(16), BorderThickness = new(1), Padding = new(16, 14),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = L("Möchtest du Landschaften sehen?"), FontSize = 15.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    SceneChoice(),
                },
            },
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
        card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return card;
    }

    /// <summary>The window with the question was closed: what is chosen then holds. (The end of the program in the middle of it: asked again.)</summary>
    void SceneQuestionAnswered()
    {
        if (_exiting) return;
        _settings.ScenesAsked = true; SaveSettings();
    }

    /// <summary>Two small pictures of a page side by side, with a landscape and without. A tap applies it at once.</summary>
    Control SceneChoice()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var cards = new List<(Button Card, bool On)>();
        void Paint()
        {
            foreach (var (card, on) in cards)
            {
                var chosen = on == _settings.BookScenes;
                card.BorderThickness = new(chosen ? 2 : 1);
                card.Margin = new(chosen ? 0 : 1);   // (the thicker edge does not push the content)
                card.BorderBrush = Res(chosen ? "BsAccent" : "BsBorder");
                card.Background = Res(chosen ? "BsSurface2" : "BsSurface");
            }
        }
        Button Card(bool on, string title, string text)
        {
            var body = new StackPanel
            {
                Spacing = 3,
                Children = { PagePicture(on), new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(2, 6, 2, 0) },
                    new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(2, 0) } },
            };
            var b = new Button
            {
                Content = body, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new(8, 8, 8, 10), CornerRadius = new(14), MinHeight = 0,
            };
            Avalonia.Automation.AutomationProperties.SetName(b, title);
            b.Click += (_, _) => { ShowScenes(on); Paint(); };
            cards.Add((b, on));
            return b;
        }
        var with = Card(true, L("Mit Landschaften"), L("Berge, Meer und Himmel passend zum Buch"));
        var without = Card(false, L("Ohne Landschaften"), L("Ein schlichter, ruhiger Hintergrund"));
        Grid.SetColumn(without, 2);
        grid.Children.Add(with); grid.Children.Add(without);
        Paint();
        var hint = new TextBlock { Text = L("Das lässt sich jederzeit in den Einstellungen ändern."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) };
        return new StackPanel { Children = { grid, hint } };
    }

    /// <summary>The head of a chapter in small: a heading and lines of text, with the landscape behind it or without.</summary>
    Control PagePicture(bool landscape)
    {
        Border Line(double width, double height, double opacity, double above)
        {
            var line = new Border { Width = width, Height = height, CornerRadius = new(height / 2), Opacity = opacity, Margin = new(0, above, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            line.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsText"));
            return line;
        }
        var page = new Panel();
        if (landscape)
        {
            var scene = new BookScene();
            scene.Show(new(BookCategory.Poetry, HomeView.Colors[BookCategory.Poetry], 0.5, 23, Card: true, Hour: BookScene.HourNow));
            page.Children.Add(scene);
        }
        page.Children.Add(new StackPanel { Margin = new(12, 12), Children = { Line(52, 8, 0.85, 0), Line(84, 4, 0.4, 9), Line(70, 4, 0.4, 6) } });
        var frame = new Border { Height = 84, CornerRadius = new(9), ClipToBounds = true, BorderThickness = new(1), Child = page };
        frame.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return frame;
    }

    /// <summary>Landscapes on or off, as the switch in the settings does it; the start page follows at once when it is in view.</summary>
    void ShowScenes(bool on)
    {
        if (_settings.BookScenes == on) return;
        SceneCheck.IsChecked = on;   // its handler saves it and draws the chapter
        if (Home.IsVisible) ShowHome(false);
    }
}
