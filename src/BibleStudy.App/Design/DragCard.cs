using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// What is being dragged, as a card in the hand: it lifts off the page (grows a little, casts a shadow), follows the pointer softly and leans
/// into the movement. A frame in the accent color glides to the place it would go to. Let go there, it sinks into that place; let go anywhere
/// else, it glides back to where it came from. Used wherever something is dragged (documents, the explorer, the quick editor, verses).
/// It lies in the overlay of the window only while something is dragged. Without animations it simply sticks to the pointer.
/// </summary>
public sealed class DragCard
{
    readonly OverlayLayer _layer;
    readonly Control? _source;
    readonly double _sourceOpacity;
    readonly Border _card, _aim;
    readonly Point _from;
    Point _want, _at;
    double _lift, _lean;
    TimeSpan? _last;
    bool _running, _done;
    Control? _over;

    /// <summary>Where the card hangs from the pointer.</summary>
    static readonly Vector Hang = new(14, 10);

    DragCard(OverlayLayer layer, Control? source, Point at, string icon, string title, string? sub, int count)
    {
        (_layer, _source, _from, _want, _at) = (layer, source, at, at, at);
        _sourceOpacity = source?.Opacity ?? 1;
        IObservable<object?> Res(string key) => layer.GetResourceObservable(key);

        var glyph = new Icon { Data = Geometry.Parse(icon), IconSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.Bind(TextElement.ForegroundProperty, Res("BsAccent"));
        var badge = new Border { Width = 28, Height = 28, CornerRadius = new(8), Child = glyph, VerticalAlignment = VerticalAlignment.Center };
        badge.Bind(Border.BackgroundProperty, Res("BsAccentSoft"));
        var head = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.SemiBold, MaxWidth = 250, TextTrimming = TextTrimming.CharacterEllipsis };
        head.Bind(TextBlock.ForegroundProperty, Res("BsText"));
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { head } };
        if (sub is { Length: > 0 })
        {
            var line = new TextBlock { Text = sub, FontSize = 12, MaxWidth = 250, MaxLines = 2, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
            line.Bind(TextBlock.ForegroundProperty, Res("BsMuted"));
            texts.Children.Add(line);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { badge, texts } };
        if (count > 1)
        {
            var number = new TextBlock { Text = count.ToString(), FontSize = 11, FontWeight = FontWeight.Bold };
            number.Bind(TextBlock.ForegroundProperty, Res("BsAccentFg"));
            var pill = new Border { Padding = new(7, 2), CornerRadius = new(9), Child = number, VerticalAlignment = VerticalAlignment.Center };
            pill.Bind(Border.BackgroundProperty, Res("BsAccent"));
            row.Children.Add(pill);
        }
        _card = new Border
        {
            Padding = new(10, 8, 14, 8), CornerRadius = new(14), BorderThickness = new(1), Child = row, IsHitTestVisible = false, ZIndex = 10,
            BoxShadow = BoxShadows.Parse("0 4 12 0 #22000000, 0 18 48 -8 #40000000"), RenderTransformOrigin = RelativePoint.TopLeft,
        };
        _card.Bind(Border.BackgroundProperty, Res("BsSurface"));
        _card.Bind(Border.BorderBrushProperty, Res("BsBorder"));

        var wash = new Border { CornerRadius = new(9), Opacity = 0.1 };
        wash.Bind(Border.BackgroundProperty, Res("BsAccent"));
        _aim = new Border { CornerRadius = new(11), BorderThickness = new(2), Child = wash, IsHitTestVisible = false, Opacity = 0, RenderTransformOrigin = RelativePoint.TopLeft };
        _aim.Bind(Border.BorderBrushProperty, Res("BsAccent"));
        layer.Children.Add(_aim);
        layer.Children.Add(_card);
        // what was lifted leaves a pale trace, so it is seen where it came from
        if (source is not null) source.Opacity = _sourceOpacity * 0.4;
        if (!Motion.Enabled()) _lift = 1;
        Draw();
        Wake();
    }

    /// <summary>Lifts a card where the pointer is; null when the thing is in no window.</summary>
    /// <param name="source">What is dragged (it turns pale meanwhile); null: nothing on the page turns pale.</param>
    public static DragCard? Lift(Visual host, Control? source, Func<Visual, Point> pointer, string icon, string title, string? sub = null, int count = 1) =>
        OverlayLayer.GetOverlayLayer(host) is { } layer ? new DragCard(layer, source, pointer(layer), icon, title, sub, count) : null;

    /// <summary>The pointer moved, and this is the place it would go to now (null: none).</summary>
    public void Move(Func<Visual, Point> pointer, Control? over)
    {
        if (_done) return;
        _want = pointer(_layer);
        if (!Motion.Enabled()) { _at = _want; Draw(); }
        if (!ReferenceEquals(over, _over))
        {
            if (over is not null && PlaceOf(over) is { } place) Motion.Glide(_aim, place.Inflate(2));   // glides on from the last place; the first time it is simply there
            _aim.Opacity = over is null ? 0 : 1;
            if (over is null) _aim.Tag = null;
            _over = over;
        }
        Wake();
    }

    /// <summary>Let go over a place: the card sinks into it. The place is given as it lies now, because the lists are often built anew right after.</summary>
    public void Land(Rect? place)
    {
        if (place is { } p) End(new Point(p.X + Math.Min(p.Width / 2, 120), p.Y + Math.Min(p.Height / 2, 60)), Motion.S(0.35)); else Cancel();
    }

    /// <summary>Let go where nothing takes it: it glides back.</summary>
    public void Cancel() => End(_from, 0.9);

    /// <summary>Where a control lies in the overlay (cut to what its scroll area shows).</summary>
    public Rect? PlaceOf(Control c)
    {
        if (c.TranslatePoint(default, _layer) is not { } tl) return null;
        var r = new Rect(tl, c.Bounds.Size);
        if (c.FindAncestorOfType<ScrollViewer>() is { } sv && sv.TranslatePoint(default, _layer) is { } st && r.Intersect(new Rect(st, sv.Bounds.Size)) is { Width: > 0, Height: > 0 } seen) r = seen;
        return r;
    }

    void End(Point to, double scale)
    {
        if (_done) return;
        _done = true;
        if (_source is not null) _source.Opacity = _sourceOpacity;
        _aim.Opacity = 0;
        var (start, lift, lean) = (_at, _lift, _lean);
        Motion.Run(_card, 260, t =>
        {
            _at = start + (to - start) * t;
            _lean = lean * (1 - t);
            _lift = lift;
            Draw(1 + (scale - 1) * t);
            _card.Opacity = t < 0.45 ? 1 : 1 - (t - 0.45) / 0.55;
        }, () => { _layer.Children.Remove(_card); _layer.Children.Remove(_aim); });
    }

    /// <summary>The frames run only while the card is still on its way; a hand that rests costs nothing.</summary>
    void Wake()
    {
        if (_running || _done || !Motion.Enabled()) return;
        _running = true; _last = null;
        Motion.NextFrame(_card, Frame);
    }

    void Frame(TimeSpan now)
    {
        if (_done || TopLevel.GetTopLevel(_card) is null) { _running = false; return; }
        var dt = Math.Clamp((now - (_last ?? now)).TotalSeconds / Motion.SlowMo, 0.004, 0.05);
        _last = now;
        var way = _want - _at;
        _at += way * (1 - Math.Exp(-dt * 26));
        _lift += (1 - _lift) * (1 - Math.Exp(-dt * 16));
        var lean = Math.Clamp(way.X * 0.12, -Motion.A(5), Motion.A(5));   // it hangs back a little against the movement
        _lean += (lean - _lean) * (1 - Math.Exp(-dt * 14));
        if (Math.Abs(way.X) + Math.Abs(way.Y) < 0.4 && _lift > 0.995 && Math.Abs(_lean) < 0.05)
        {
            _at = _want; _lift = 1; _lean = 0; Draw(); _running = false;
            return;
        }
        Draw();
        Motion.NextFrame(_card, Frame);
    }

    void Draw(double shrink = 1)
    {
        var s = (Motion.S(0.9) + (Motion.S(1.03) - Motion.S(0.9)) * _lift) * shrink;
        _card.RenderTransform = new MatrixTransform(Matrix.CreateScale(s, s) * Matrix.CreateRotation(_lean * Math.PI / 180) * Matrix.CreateTranslation(_at.X + Hang.X, _at.Y + Hang.Y));
    }
}

/// <summary>
/// A list that is built anew after something was dropped: the rows that were there before glide from their old place to the new one, and what
/// came in rises softly into its place. The rows carry a key, since they are new controls each time.
/// </summary>
public static class RowGlide
{
    public static readonly AttachedProperty<object?> KeyProperty = AvaloniaProperty.RegisterAttached<Control, object?>("Key", typeof(RowGlide));

    public static T Keyed<T>(this T row, object key) where T : Control { row.SetValue(KeyProperty, key); return row; }

    /// <summary>Where the rows lie now (call before the list is built anew).</summary>
    public static Dictionary<object, double> Places(Panel list)
    {
        var at = new Dictionary<object, double>();
        foreach (var c in list.Children) if (c.GetValue(KeyProperty) is { } key) at[key] = c.Bounds.Y;
        return at;
    }

    /// <summary>The row with this key, laid out (null: it is not in the list).</summary>
    public static Control? Row(Panel list, object key) => list.Children.FirstOrDefault(c => Equals(c.GetValue(KeyProperty), key));

    /// <summary>Lets the rows glide from where they were (<paramref name="before"/>) to where they are.</summary>
    public static void Settle(Panel list, Dictionary<object, double> before)
    {
        if (!Motion.Enabled() || before.Count == 0 || TopLevel.GetTopLevel(list) is null) return;
        list.UpdateLayout();
        var moving = new List<(Control Row, double Dy)>();
        foreach (var c in list.Children)
        {
            if (moving.Count >= 80) break;   // a very long list: the rest is far below anyway
            if (c.GetValue(KeyProperty) is not { } key) continue;
            if (!before.TryGetValue(key, out var y)) Motion.Enter(c, 0, -8, 60, 0.97);
            else if (Math.Abs(y - c.Bounds.Y) > 0.5) moving.Add((c, y - c.Bounds.Y));
        }
        if (moving.Count == 0) return;
        foreach (var (row, _) in moving) row.Transitions = null;
        Motion.Run(list, 340, t => { foreach (var (row, dy) in moving) row.RenderTransform = new TranslateTransform(0, Motion.A(dy) * (1 - t)); },
            () => { foreach (var (row, _) in moving) { row.ClearValue(Visual.RenderTransformProperty); row.ClearValue(Animatable.TransitionsProperty); } });
    }
}
