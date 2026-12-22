using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace BibleStudy.App;

/// <summary>The page of the personal picture (<see cref="BibleArt"/>): motif and format to choose, the picture, and the way to share it.</summary>
public sealed class ArtView : UserControl
{
    public event Action? CloseRequested;
    /// <summary>The finished picture is to be saved and shared.</summary>
    public event Action<RenderTargetBitmap>? ShareRequested;

    BibleArt.Data? _data;
    BibleArt.Motif _motif = BibleArt.Motif.Window;
    int _format;
    readonly Image _dark = new() { Stretch = Stretch.Uniform }, _lit = new() { Stretch = Stretch.Uniform };
    readonly CheckBox _words = new() { IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _hint = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 560 };
    readonly Border _frame;
    static readonly PixelSize[] Formats = [new(1080, 1080), new(1080, 1920), new(1920, 1080)];

    public ArtView()
    {
        var back = new Button { Content = L("← Zum Text"), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => CloseRequested?.Invoke();
        var bar = new WrapPanel { Margin = new(16, 10, 16, 8), ItemSpacing = 6, LineSpacing = 6, Children = { back } };
        void Group(string[] names, Func<int> now, Action<int> choose)
        {
            List<ToggleButton> chips = []; chips.AddRange(names.Select((name, i) => { var c = new ToggleButton { Content = name, Classes = { "pillbtn" }, VerticalAlignment = VerticalAlignment.Center }; c.Click += (_, _) => { choose(i); Mark(); Paint(true); }; return c; }));
            void Mark() { for (var i = 0; i < chips.Count; i++) chips[i].IsChecked = i == now(); }
            Mark();
            bar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new(0, 0, 10, 0) }.With(chips));
        }
        Group([L("Rosettenfenster"), L("Sternenhimmel")], () => (int)_motif, i => _motif = (BibleArt.Motif)i);
        Group([L("Quadrat"), L("Hochformat"), L("Querformat")], () => _format, i => _format = i);

        _words.Content = L("Text auf dem Bild");
        _words.IsCheckedChanged += (_, _) => Paint(false);
        var share = new Button { Classes = { "primary" }, VerticalAlignment = VerticalAlignment.Center, Content = AppPlatform.IsMobile ? L("Teilen") : L("Als Bild speichern") };
        share.Click += (_, _) => { if (_data is { } d) ShareRequested?.Invoke(BibleArt.Paint(d, _motif, new PixelSize(Formats[_format].Width * 2, Formats[_format].Height * 2), Title, Line)); };
        _hint.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var foot = new StackPanel { Spacing = 8, Margin = new(16, 10, 16, 16), Children = { _hint, new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, ItemSpacing = 14, LineSpacing = 6, Children = { _words, share } } } };

        // the frame is as large as the picture in it, so that its corners can be round
        _frame = new Border { CornerRadius = new(18), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new Panel { Children = { _dark, _lit } } };
        _frame.Bind(Border.BoxShadowProperty, this.GetResourceObservable("BsLiftShadow"));
        var stage = new Panel { Margin = new(16, 4, 16, 0), Children = { _frame } };
        stage.SizeChanged += (_, _) => Fit();
        void FitNow() { var s = stage.Bounds.Size; var f = Formats[_format]; if (s.Width < 1 || s.Height < 1) return; var k = Math.Min(s.Width / f.Width, s.Height / f.Height); _frame.Width = f.Width * k; _frame.Height = f.Height * k; }
        Fit = FitNow;

        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        dock.Children.Add(bar); dock.Children.Add(foot); dock.Children.Add(stage);
        Content = dock;
    }

    readonly Action Fit;

    string Title => _words.IsChecked == true ? L("Meine Bibel") : "";
    string Line => _words.IsChecked == true && _data is { } d ? L("{0} von {1} Kapiteln gelesen", d.Done, d.Total) + (d.MarkCount > 0 ? "  ·  " + L("{0} Markierungen", d.MarkCount) : "") : "";

    public void Open(BibleArt.Data data)
    {
        _data = data;
        _hint.Text = data.Done == 0 ? L("Noch ist alles dunkel. Jedes Kapitel, das du als gelesen markierst, bringt eine Scheibe zum Leuchten.")
            : L("Jedes gelesene Kapitel leuchtet in der Farbe seines Buches, deine Markierungen funkeln darin. Das Bild wächst mit dir.");
        Paint(true);
    }

    /// <summary>Paints the picture anew; with <paramref name="lights"/> it first lies in the dark and lights up from the middle.</summary>
    void Paint(bool lights)
    {
        if (_data is not { } d) return;
        Fit();
        var (oldDark, oldLit) = (_dark.Source as IDisposable, _lit.Source as IDisposable);
        lights &= Motion.Enabled() && d.Done > 0;
        _lit.Source = BibleArt.Paint(d, _motif, Formats[_format], Title, Line);
        _dark.Source = lights ? BibleArt.Paint(d.Dark, _motif, Formats[_format], Title, Line) : null;
        Avalonia.Threading.DispatcherTimer.RunOnce(() => { oldDark?.Dispose(); oldLit?.Dispose(); }, TimeSpan.FromSeconds(1));
        _lit.Clip = null;
        if (!lights) return;
        var mine = _lit.Source;
        Motion.Run(_lit, 2200, t =>
        {
            if (_lit.Source != mine) return;
            var s = _frame.Bounds.Size; var r = Math.Max(1, t * Math.Sqrt(s.Width * s.Width + s.Height * s.Height));
            _lit.Clip = t >= 1 ? null : new EllipseGeometry(new Rect(s.Width / 2 - r, s.Height * 0.45 - r, 2 * r, 2 * r));
            _lit.Opacity = Math.Min(1, 0.25 + t);
        });
    }
}

static class PanelMore
{
    /// <summary>Puts the controls into the panel and gives it back.</summary>
    public static T With<T>(this T panel, IEnumerable<Control> children) where T : Panel { panel.Children.AddRange(children); return panel; }
}
