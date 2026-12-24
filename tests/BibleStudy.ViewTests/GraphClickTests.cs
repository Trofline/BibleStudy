using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using BibleStudy.App;

namespace BibleStudy.ViewTests;

/// <summary>A click on a book, on a second one or on the band between them says what to read, also beside the thin lines that are drawn.</summary>
public class GraphClickTests
{
    static List<(string?, string?)> Clicks(Control view, Action<Action<(string?, string?)>> listen, params Point[] points)
    {
        var got = new List<(string?, string?)>();
        listen(got.Add);
        view.Width = 900; view.Height = 600;
        var window = new Window { Width = 900, Height = 600, Content = view, WindowDecorations = WindowDecorations.None };
        window.Show(); Stage.Pump();
        foreach (var p in points)
        {
            window.MouseMove(p); window.MouseDown(p, MouseButton.Left); window.MouseUp(p, MouseButton.Left); Stage.Pump(2);
        }
        window.Content = null; window.Close();
        return got;
    }

    [Fact]
    public void OldAndNewTestament() => Stage.Run(() =>
    {
        var view = new RefNetView();
        view.SetData([("GEN", "Genesis"), ("ISA", "Jesaja")], [("MAT", "Matthäus"), ("ROM", "Römer")], new Dictionary<(string, string), int> { [("ROM", "ISA")] = 50, [("MAT", "GEN")] = 20 });
        // beside the name of Romans, the name of Isaiah, Romans alone again, let go, the ribbon of Genesis (at its left end, a little beside the line), a place without anything
        var got = Clicks(view, add => view.Picked += (a, b) => add((a, b)), new(895, 440), new(3, 440), new(895, 440), new(895, 440), new(200, 159), new(450, 20));
        Assert.Equal([("ROM", null), ("ROM", "ISA"), ("ROM", null), (null, null), ("GEN", "MAT")], got.Select(g => g.Item1 == "MAT" ? (g.Item2, g.Item1) : g));
    });

    [Fact]
    public void Circle() => Stage.Run(() =>
    {
        var view = new ChordView();
        // two books of the same weight: the first on the right half of the circle, the second on the left
        view.SetData([("GEN", "Genesis"), ("ISA", "Jesaja")], new Dictionary<(string, string), int> { [("GEN", "ISA")] = 50 });
        var got = Clicks(view, add => view.Picked += (a, b) => add((a, b)), new(705, 300), new(705, 300), new(450, 303), new(450, 100));
        Assert.Equal([("GEN", null), (null, null), ("GEN", "ISA")], got);
    });
}
