using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using BibleStudy.App;

namespace BibleStudy.ViewTests;

/// <summary>The pages around the pictures: no button, list or picture stands beyond the edge (the map of the timeline did on a phone), and the picture keeps some room.</summary>
public class PagesFitTests
{
    static void Fits<TPicture>(string name, Func<Control> make) where TPicture : Control => Stage.Run(() =>
    {
        var wrong = new List<string>();
        // a phone upright and sideways, the smallest window on a computer, usual ones and a very wide one
        foreach (var (w, h) in new[] { (390, 680), (360, 560), (844, 290), (850, 480), (1000, 640), (1366, 640), (1920, 920), (3440, 1300) })
        {
            var page = make();
            page.Width = w; page.Height = h;   // the window of the test offers endless height, the program does not
            var window = new Window { Width = w, Height = h, Content = page, WindowDecorations = WindowDecorations.None };
            window.Show(); Stage.Pump(8);
            foreach (var c in page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && c is Button or Slider or ComboBox or TextBlock or ListBox or TextBox or TPicture))
            {
                if (c.GetVisualAncestors().TakeWhile(a => a != page).Any(a => a is ScrollViewer or Button or ComboBox or ListBox or Slider)) continue;   // what scrolls may be longer, and parts of a control are its own matter
                var box = new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(page)!.Value);
                if (box.X < -1 || box.Y < -1 || box.Right > w + 1 || box.Bottom > h + 1) wrong.Add($"{w}x{h}: {c.GetType().Name} {(c as TextBlock)?.Text ?? (c as ContentControl)?.Content} at {box}");
                if (c is TPicture && box.Height < 70) wrong.Add($"{w}x{h}: only {box.Height:0} high is left for the picture");
            }
            window.Content = null; window.Close();
        }
        Assert.True(wrong.Count == 0, $"{name}:\n{string.Join("\n", wrong)}");
    });

    [Fact] public void Timeline() => Fits<TimelineCanvas>("timeline", () => new TimelineView());

    /// <summary>The card of an entry takes its room beside or below the line and leaves some of it in view.</summary>
    [Fact]
    public void TimelineWithACard() => Fits<TimelineCanvas>("timeline with a card", () =>
    {
        var v = new TimelineView();
        typeof(TimelineView).GetMethod("Pick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(v, [BibleStudy.Core.Models.Timeline.Load().Items.First(i => i.Id == "own-red-sea")]);
        return v;
    });
    /// <summary>The quiet time from its first step to the last: the bar with its steps and the buttons at the foot stay in view.</summary>
    [Theory, InlineData(0), InlineData(1), InlineData(3), InlineData(4)]
    public void Devotion(int steps) => Fits<BookScene>("devotion", () =>
    {
        const string words = "Und ob ich schon wanderte im finstern Tal, fürchte ich kein Unglück; denn du bist bei mir.";
        var psalm = new BibleStudy.Core.Models.VerseRef("PSA", 23, 4); var kept = new List<BibleStudy.Core.Storage.Devotion> { new(1, "old", DateTime.Today.AddYears(-1), psalm, words, "Danke") };
        var v = new DevotionView
        {
            From = new DevotionView.Source
            {
                Font = () => Avalonia.Media.FontFamily.Default, Passages = () => [new("Leseplan", "Psalm 23", "PSA", 23)], Load = _ => Task.FromResult<IReadOnlyList<(int, string)>>([(4, words)]),
                Scene = (_, _) => null, Label = r => $"Psalm {r.Chapter},{r.Verse}", Ago = _ => "vor einem Jahr", Entries = () => kept, Change = (_, _) => { }, Delete = (_, _) => { }, Pray = (_, _) => { }, IsRead = _ => false, MarkRead = _ => { },
                Save = (r, w, t) => { kept.Insert(0, new(2, "new", DateTime.Today, r, w, t)); return "new"; },
            },
        };
        void Click(Func<Button, bool> which) => v.GetLogicalDescendants().OfType<Button>().First(which).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        v.Open();
        for (var i = 0; i < steps; i++)
        {
            if (i == 2) Click(b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("4 ") == true);
            Click(b => b.Classes.Contains("primary"));
        }
        if (steps == 4) Assert.Equal(2, kept.Count);
        return v;
    });
    [Fact] public void Map() => Fits<MapCanvas>("map", () => new MapView());
    [Fact] public void Globe() => Fits<GlobeCanvas>("globe", () => new GlobeView());
    [Fact] public void Knowledge() => Fits<ForceCanvas>("knowledge", () => { var v = new KnowledgeView(); v.SetData([], []); return v; });

    [Fact]
    public void GraphWithTheListOfVerses() => Fits<ChordView>("graph with verses", () =>
    {
        var v = new GraphView(); v.SetGraph(Stage.Graph, Stage.Name); v.SetView(3);
        v.Study.Host = new GraphStudyHost
        {
            Label = s => $"{Stage.Name(s.First.Book)} {s.First.Chapter}:{s.First.Verse}", Texts = (_, _) => Task.FromResult<Func<int, string>>(_ => "Der Gerechte aber wird aus Glauben leben, so steht es geschrieben."),
            WholeBible = _ => Task.FromResult<Func<BibleStudy.Core.Models.VerseRef, string>?>(null), Open = _ => { }, IsRemembered = _ => false, Remember = (_, _) => true, Mark = (_, _) => { },
            Canvas = (_, _, _) => { }, More = (_, _, _) => { }, All = (_, _, _, _, _) => { },
        };
        _ = v.StudyBooksAsync("1TH", "SNG");
        return v;
    });

    [Fact]
    public void GraphWithTheDetailsOfAChapter() => Fits<NetworkCanvas>("graph", () => { var v = new GraphView(); v.SetGraph(Stage.Graph, Stage.Name); v.FocusChapter("JHN", 3); return v; });
}
