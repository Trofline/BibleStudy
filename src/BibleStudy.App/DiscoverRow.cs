using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>"Entdecken" on the start page: a card for each view that is shown there, with a little picture of what it opens.</summary>
public sealed class DiscoverRow : Grid
{
    readonly Action<string> _open;
    readonly (string What, string Title, string Text, Control Picture)[] _cards;
    bool? _narrow; int _columns;

    public DiscoverRow(Action<string> open, Func<BibleArt.Data>? art, Func<string, bool> shows)
    {
        _open = open;
        _cards =
        [
            (HomeLayout.Globe, L("Bibel-Globus"), L("Die Reisen von Abraham, Mose und Paulus"), new Image { Source = GlobePicture(), Stretch = Stretch.Uniform }),
            (HomeLayout.Lineage, L("Von Adam bis Jesus"), L("Der Stammbaum zum Antippen"), new LineagePicture()),
            (HomeLayout.Art, L("Mein Kunstwerk"), L("Ein Bild aus allem, was du gelesen und markiert hast"), new ArtPicture(art)),
            (HomeLayout.Rooms, L("Orte in 3D (Beta)"), L("Durch Stiftshütte, Tempel und Arche gehen"), new Border { CornerRadius = new(16), ClipToBounds = true, Child = new Image { Source = RoomsView.Picture("tabernacle"), Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center } }),
            Extra(HomeLayout.Graph, L("Graph"), L("Querverweise als Netz, Bogen und Kreis")),
            Extra(HomeLayout.Map, L("Karte"), L("Die Orte des Kapitels oder Buches")),
            Extra(HomeLayout.Timeline, L("Zeitleiste"), L("Die Geschichte der Bibel mit Karte")),
            Extra(HomeLayout.Family, L("Stammbaum"), L("Die Familie einer Person")),
            Extra(HomeLayout.Canvas, L("Canvas"), L("Verse, Notizen und Bilder auf einer freien Fläche verbinden")),
            Extra(HomeLayout.Translate, L("Meine Übersetzung"), L("Die Bibel selbst aus dem Grundtext übersetzen")),
            Extra(HomeLayout.Knowledge, L("Wissensgraph"), L("Deine Dokumente und ihre Verse als Netz")),
        ];
        _cards = [.. _cards.Where(c => shows(c.What))];
        Lay(AppPlatform.IsMobile ? 360 : 900);
        SizeChanged += (_, e) => { if (e.NewSize.Width > 1) Lay(e.NewSize.Width); };
    }

    static (string, string, string, Control) Extra(string view, string title, string text) => (view, title, text, new ViewPicture(view));

    /// <summary>Narrow (a phone, or a small window): the name under the picture; else the picture on the left and the words beside it. Up to three cards stand in one row, four in two; from five on there are three beside each other where there is room, else two.</summary>
    void Lay(double width)
    {
        var narrow = width < 620; var columns = _cards.Length switch { <= 3 => Math.Max(1, _cards.Length), 4 => width < 1100 ? 2 : 4, _ => width < 840 ? 2 : 3 };
        if (_narrow == narrow && _columns == columns) return;
        _narrow = narrow; _columns = columns;
        ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", columns))); RowDefinitions = new RowDefinitions(string.Join(',', Enumerable.Repeat("Auto", (_cards.Length + columns - 1) / columns)));
        foreach (var c in _cards) (c.Picture.Parent as Panel)?.Children.Remove(c.Picture);
        Children.Clear();
        ColumnSpacing = RowSpacing = narrow ? 8 : 12; Margin = new(0, narrow ? 8 : 12, 0, 0);
        for (var i = 0; i < _cards.Length; i++)
        {
            var (what, title, text, picture) = _cards[i];
            picture.Height = narrow ? 78 : 92; picture.Width = narrow ? double.NaN : 92; picture.IsHitTestVisible = false;
            var name = new TextBlock { Text = title, FontSize = narrow ? 13 : 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = narrow ? TextAlignment.Center : TextAlignment.Left };
            Control inside;
            if (narrow) inside = new StackPanel { Spacing = 8, Children = { picture, name } };
            else
            {
                var more = new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
                more.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
                var words = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Margin = new(14, 0, 0, 0), Children = { name, more } };
                SetColumn(words, 1);
                inside = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { picture, words } };
            }
            // a button, so that the keyboard and the screen reader reach it too
            var card = new Button
            {
                Content = inside, CornerRadius = new(narrow ? 18 : 22), BorderThickness = new(1), Padding = narrow ? new(8, 12) : new(16, 14), Cursor = new Cursor(StandardCursorType.Hand),
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = narrow ? VerticalAlignment.Top : VerticalAlignment.Center,
            };
            card.Bind(Button.BackgroundProperty, this.GetResourceObservable("BsSurface")); card.Bind(Button.BorderBrushProperty, this.GetResourceObservable("BsSeparator"));
            Avalonia.Automation.AutomationProperties.SetName(card, title);
            card.Click += (_, _) => _open(what);
            SetColumn(card, i % columns); SetRow(card, i / columns); Children.Add(card);
        }
    }

    static Bitmap? _globe;
    static Bitmap? GlobePicture()
    {
        try { return _globe ??= new Bitmap(AssetLoader.Open(new Uri("avares://BibleStudy.App/Assets/Globe/card.png"))); }
        catch { return null; }   // the card works without its picture
    }

    /// <summary>A thread of light with names on it that parts and comes together again.</summary>
    sealed class LineagePicture : Control
    {
        public override void Render(DrawingContext dc)
        {
            double cx = Bounds.Width / 2, h = Bounds.Height, side = h * 0.24;
            Color gold = Color.Parse("#D9A441"), blue = Color.Parse("#4C9BD6");
            void Curve(Color c, params Point[] p)
            {
                var g = new StreamGeometry();
                using (var o = g.Open()) { o.BeginFigure(p[0], false); for (var i = 1; i < p.Length; i++) { var m = (p[i - 1].Y + p[i].Y) / 2; o.CubicBezierTo(new(p[i - 1].X, m), new(p[i].X, m), p[i]); } o.EndFigure(false); }
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(c, 0.22), 7, lineCap: PenLineCap.Round), g); dc.DrawGeometry(null, new Pen(new SolidColorBrush(c), 2, lineCap: PenLineCap.Round), g);
            }
            Point P(double x, double y) => new(cx + x * side, h * y);
            Curve(blue, P(0, 0.40), P(1, 0.60), P(0, 0.88));
            Curve(gold, P(0, 0.08), P(0.35, 0.24), P(0, 0.40), P(-1, 0.60), P(0, 0.88));
            void Dot(Color c, Point p, double r) { dc.DrawEllipse(new SolidColorBrush(c, 0.25), null, p, r * 1.9, r * 1.9); dc.DrawEllipse(new SolidColorBrush(c), null, p, r, r); }
            Dot(gold, P(0, 0.08), 4.5); Dot(gold, P(0.35, 0.24), 3.5); Dot(gold, P(0, 0.40), 4); Dot(gold, P(-1, 0.60), 3.5); Dot(blue, P(1, 0.60), 3.5); Dot(gold, P(0, 0.88), 6);
        }
    }

    /// <summary>The reader's own window, small. It is painted once the page stands, so that opening the start page does not wait for it.</summary>
    sealed class ArtPicture : Image
    {
        static (int Done, int Marks, int Books) _of; static RenderTargetBitmap? _bitmap;

        public ArtPicture(Func<BibleArt.Data>? art)
        {
            Stretch = Stretch.Uniform; Source = _bitmap;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (art?.Invoke() is not { Books.Count: > 0 } data) return;
                var now = (data.Done, data.MarkCount, data.Books.Count);
                if (_bitmap is null || now != _of) { _of = now; _bitmap = BibleArt.Icon(data, 240); }
                Source = _bitmap;
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
    }
}
