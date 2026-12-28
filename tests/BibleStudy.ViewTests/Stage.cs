using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BibleStudy.App;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace BibleStudy.ViewTests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App.App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont();
}

/// <summary>Shows a control in the middle of a larger window without clipping it: whatever it draws outside of its own area would be cut off in the program.</summary>
static class Stage
{
    // one program for all tests: with a new one for every test, a picture still being made in the background by the last test could take
    // the new UI thread for itself, and the next test failed with "a different thread owns it"
    static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp), AvaloniaTestIsolationLevel.PerAssembly);
    const int Margin = 120;

    /// <summary>Window areas from a small phone to a large monitor, upright, flat and small.</summary>
    public static readonly (int W, int H)[] Sizes =
        [(1920, 840), (2560, 1200), (3440, 1100), (1366, 520), (1000, 640), (900, 260), (700, 900), (390, 560), (360, 420), (320, 300), (800, 220)];

    public static void Run(Action test) => Session.Dispatch(test, CancellationToken.None).GetAwaiter().GetResult();

    public static void Pump(int times = 4) { for (var i = 0; i < times; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }

    /// <summary>The pixels drawn outside of the control, in a window of the given size (0: everything is inside), and the picture for a look at it.</summary>
    public static (int Outside, WriteableBitmap Picture) Draw(Control view, int w, int h, double scaling = 1, Func<bool>? ready = null, Action? after = null)
    {
        view.ClipToBounds = false; view.Width = w; view.Height = h;
        var paper = new Canvas { Background = Brushes.Magenta, Children = { view } };
        Canvas.SetLeft(view, Margin); Canvas.SetTop(view, Margin);
        var window = new Window { Width = w + 2 * Margin, Height = h + 2 * Margin, Content = paper, WindowDecorations = WindowDecorations.None };
        window.Show();
        window.SetRenderScaling(scaling);
        Pump();
        var until = DateTime.Now.AddSeconds(30);
        while (ready is not null && !ready() && DateTime.Now < until) { Pump(1); Thread.Sleep(10); }
        after?.Invoke();
        Pump();
        var picture = window.CaptureRenderedFrame()!;
        var outside = 0;
        using (var fb = picture.Lock())
        {
            var row = new byte[fb.RowBytes];
            double left = Margin * scaling, top = Margin * scaling, right = (Margin + w) * scaling, bottom = (Margin + h) * scaling;
            for (var y = 0; y < fb.Size.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(fb.Address + y * fb.RowBytes, row, 0, row.Length);
                for (var x = 0; x < fb.Size.Width; x++)
                {
                    // a pixel at the edge itself may be half covered
                    if (x >= left - 1 && x <= right && y >= top - 1 && y <= bottom) continue;
                    if (row[x * 4 + 1] > 6 || row[x * 4] < 249 || row[x * 4 + 2] < 249) outside++;
                }
            }
        }
        paper.Children.Clear();
        window.Close();
        return (outside, picture);
    }

    /// <summary>All sizes: the test names every one in which something is cut off. With BIBLESTUDY_VIEWSHOTS=folder the pictures are saved there.</summary>
    public static void FitsEverywhere(string name, Func<Control> make, Func<Control, bool>? ready = null, Action<Control>? after = null) => Run(() =>
    {
        var cut = new List<string>();
        var shots = Environment.GetEnvironmentVariable("BIBLESTUDY_VIEWSHOTS");
        void Try(int w, int h, double scaling)
        {
            var view = make();
            var (outside, picture) = Draw(view, w, h, scaling, ready is null ? null : () => ready(view), after is null ? null : () => after(view));
            if (shots is { Length: > 0 }) { Directory.CreateDirectory(shots); picture.Save(Path.Combine(shots, $"{name}_{w}x{h}@{scaling}.png")); }
            picture.Dispose();
            if (outside > 0) cut.Add($"{w}x{h}@{scaling}: {outside}");
        }
        foreach (var (w, h) in Sizes) Try(w, h, 1);
        foreach (var scaling in new[] { 1.25, 1.5, 2 }) Try(960, 500, scaling);
        Try(390, 560, 3);
        Assert.True(cut.Count == 0, $"{name}: drawn beyond its area (would be cut off) in {string.Join(", ", cut)}");
    });

    /// <summary>A graph of the whole Bible with made-up references, the same every time.</summary>
    public static readonly CrossRefGraph Graph = MakeGraph();

    static CrossRefGraph MakeGraph()
    {
        var books = BookData.UsfmIds.Select((id, i) => (id, Chapters: 1 + i * 7 % 40)).ToList();
        var skeleton = new CrossRefGraph(books, []);
        var random = new Random(3); var raw = new List<RawLink>();
        for (var i = 0; i < 30_000; i++)
        {
            int a = random.Next(skeleton.NodeCount), b = random.Next(skeleton.NodeCount);
            raw.Add(new RawLink(a, random.Next(1, 30), b, random.Next(1, 30), 0, random.Next(0, 90)));
        }
        // from the very first chapter to the very last: the largest arc there can be
        raw.Add(new RawLink(0, 1, skeleton.NodeCount - 1, 29, 0, 500));
        var graph = new CrossRefGraph(books, raw.GroupBy(r => (r.SrcNode, r.TgtNode)).Select(g => new GraphEdge(g.Key.SrcNode, g.Key.TgtNode, g.Count())));
        graph.Links = new VerseLinkSet(graph, raw);
        return graph;
    }

    /// <summary>The longest names of the books there are in German.</summary>
    public static string Name(string id) => BookData.NameOf(id, "de");
}
