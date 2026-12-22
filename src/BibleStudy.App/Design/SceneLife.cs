using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>What moves in a landscape: the stars that twinkle, the lights on the water, the clouds (places in points of the picture).</summary>
sealed record SceneMotion(SceneMotion.Spot[] Stars, SceneMotion.Spot[] Glints, SceneMotion.Cloud[] Clouds, Color Light)
{
    public readonly record struct Spot(float X, float Y, float Size, float Light, float Phase);
    public Falling? Fall { get; init; }

    public enum FallKind { Rain, Snow, Petals, Leaves, Fireflies }
    /// <summary>One drop, flake or leaf: where it starts (0..1) and what is its own (0..1).</summary>
    public readonly record struct Bit(float X, float Y, float Own, float Phase);
    /// <summary>What falls: its pieces, how large, in which colors, how strong, and how much of it is seen at a place (the picture runs out at its edges).</summary>
    public sealed record Falling(FallKind Kind, Bit[] Bits, float Size, Color[] Colors, float Light, Func<float, float, float> Seen) { public double Ground { get; init; } }
    public sealed record Cloud(Bitmap Picture, float X, float Y, float Width, float Height, float Speed, float Light);
}

/// <summary>
/// The quiet life of a landscape, over its finished picture: clouds drift, a few stars twinkle, light glitters on the water, now and then it rains or snows. Only these few
/// shapes are drawn again, about fifteen times a second, twenty-five in the rain (nothing else here moves faster than some points a second), never the picture.
/// It stands still whenever something else needs the time or nobody looks: while a page around it scrolls and shortly after, when it is scrolled
/// away or under a glass bar (the glass would have to take its picture again each time), when the window is not in front, with the animations off.
/// </summary>
sealed class SceneLife : Control
{
    const int FrameMs = 66, FallMs = 40, SleepMs = 500, RestMs = 700;

    /// <summary>Whether anything moves (the setting; set by the main window).</summary>
    public static Func<bool> Enabled { get; set; } = () => true;
    /// <summary>How much of the top of the page lies under floating glass (set by the main window).</summary>
    public static double GlassTop { get; set; }

    static bool _background;   // the app on a phone is not in front

    static SceneLife()
    {
        if (Application.Current?.TryGetFeature<IActivatableLifetime>() is not { } life) return;
        life.Deactivated += (_, e) => { if (e.Kind == ActivationKind.Background) _background = true; };
        life.Activated += (_, e) => { if (e.Kind == ActivationKind.Background) _background = false; };
    }

    readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(FrameMs) };
    readonly List<ScrollViewer> _pages = [];
    SceneMotion? _motion;
    double _time;        // seconds it has been moving (it goes on where it stood)
    long _last, _restUntil;

    public SceneLife()
    {
        IsHitTestVisible = false;
        _timer.Tick += (_, _) => Tick();
        AttachedToVisualTree += (_, _) =>
        {
            for (var v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(this); v is not null; v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
                if (v is ScrollViewer page) { _pages.Add(page); page.ScrollChanged += Rest; }
            if (_motion is not null) _timer.Start();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _timer.Stop();
            foreach (var page in _pages) page.ScrollChanged -= Rest;
            _pages.Clear();
        };
    }

    public void Show(SceneMotion? motion)
    {
        var old = _motion;
        _motion = motion;
        if (motion is null) _timer.Stop(); else if (_pages.Count > 0 || TopLevel.GetTopLevel(this) is not null) _timer.Start();
        InvalidateVisual();
        // the clouds of before go when no frame can still draw them
        if (old is not null) DispatcherTimer.RunOnce(() => { foreach (var c in old.Clouds) c.Picture.Dispose(); }, TimeSpan.FromSeconds(2));
    }

    void Rest(object? sender, ScrollChangedEventArgs e) => _restUntil = Environment.TickCount64 + RestMs;

    bool Awake()
    {
        if (_background || !IsEffectivelyVisible || !Enabled() || !Motion.Enabled()) return false;
        if (Environment.TickCount64 < _restUntil) return false;
        if (TopLevel.GetTopLevel(this) is Avalonia.Controls.Window { IsActive: false }) return false;
        foreach (var page in _pages)
            if (this.TranslatePoint(default, page) is not { } at || at.Y < GlassTop - 4 || at.Y > page.Bounds.Height - 40) return false;
        return true;
    }

    void Tick()
    {
        var now = Environment.TickCount64;
        var awake = Awake();
        var interval = TimeSpan.FromMilliseconds(awake || now < _restUntil ? _motion?.Fall?.Kind is SceneMotion.FallKind.Rain or SceneMotion.FallKind.Snow ? FallMs : FrameMs : SleepMs);
        if (_timer.Interval != interval) _timer.Interval = interval;
        if (awake)
        {
            _time += Math.Min(now - _last, 2 * FrameMs) / 1000.0 / Motion.SlowMo;
            InvalidateVisual();
        }
        _last = now;
    }

    /// <summary>Puts the clock of the movement to a moment (for pictures and tests).</summary>
    internal void Seek(double seconds) { _time = seconds; InvalidateVisual(); }

    // a color in steps of its strength: no new brush for every star in every frame
    ImmutableSolidColorBrush[]? _brushes;
    Color _brushesFor;

    ImmutableSolidColorBrush Brush(Color c, double strength)
    {
        if (_brushes is null || _brushesFor != c) { _brushes = [.. Enumerable.Range(0, 33).Select(i => new ImmutableSolidColorBrush(c, i / 32.0))]; _brushesFor = c; }
        return _brushes[(int)Math.Round(Math.Clamp(strength, 0, 1) * 32)];
    }

    public override void Render(DrawingContext context)
    {
        if (_motion is not { } m) return;
        var strength = Motion.Strength;
        foreach (var c in m.Clouds)
        {
            // from the left edge out over the right one and in again
            var way = Bounds.Width + c.Width;
            var x = (c.X + c.Width + _time * c.Speed * strength) % way - c.Width;
            // over the title on the left they are only a breath
            var mid = (x + c.Width / 2) / Math.Max(1, Bounds.Width);
            var light = c.Light * Math.Clamp(0.35 + mid * 1.3, 0.35, 1);
            using (context.PushOpacity(light)) context.DrawImage(c.Picture, new Rect(c.Picture.Size), new Rect(x, c.Y, c.Width, c.Height));
        }
        foreach (var s in m.Stars)
        {
            var on = Math.Sin(_time * (0.5 + 0.5 * s.Phase) + s.Phase * 40);
            var light = s.Light * (0.35 + 0.65 * strength * Math.Max(0, on));
            context.DrawEllipse(Brush(m.Light, light), null, new Point(s.X, s.Y), s.Size, s.Size);
            if (on > 0.5) context.DrawEllipse(Brush(m.Light, light * 0.28 * (on - 0.5) * 2), null, new Point(s.X, s.Y), s.Size * 2.6, s.Size * 2.6);
        }
        foreach (var g in m.Glints)
        {
            var on = Math.Sin(_time * (0.7 + 0.7 * g.Phase) + g.Phase * 50);
            if (on <= 0) continue;
            context.DrawEllipse(Brush(m.Light, g.Light * on * (0.5 + 0.5 * strength)), null, new Point(g.X + Motion.A(1.6) * Math.Sin(_time * 0.6 + g.Phase * 30), g.Y), g.Size * (0.6 + 0.4 * on), 0.8);
        }
        if (m.Fall is { } fall && Motion.Enabled()) DrawFall(context, fall, strength);
    }

    // the pens of the rain and the brushes of the leaves, in steps of their strength like the light above
    ImmutablePen[]? _pens;
    (Color, float) _pensFor;
    ImmutableSolidColorBrush[][]? _leaves;
    Color[]? _leavesFor;

    void DrawFall(DrawingContext context, SceneMotion.Falling f, double strength)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;
        static double Wrap(double v, double to) => (v % to + to) % to;
        if (_leavesFor != f.Colors) { _leaves = [.. f.Colors.Select(c => Enumerable.Range(0, 17).Select(i => new ImmutableSolidColorBrush(c, i / 16.0)).ToArray())]; _leavesFor = f.Colors; }
        ImmutableSolidColorBrush Of(int color, double light) => _leaves![color % _leaves.Length][(int)Math.Round(Math.Clamp(light, 0, 1) * 16)];
        if (f.Kind == SceneMotion.FallKind.Rain)
        {
            if (_pens is null || _pensFor != (f.Colors[0], f.Size)) { _pens = [.. Enumerable.Range(0, 17).Select(i => new ImmutablePen(new ImmutableSolidColorBrush(f.Colors[0], i / 16.0), 0.8 * f.Size, null, PenLineCap.Round))]; _pensFor = (f.Colors[0], f.Size); }
            foreach (var b in f.Bits)
            {
                // near drops are longer, faster and clearer than far ones
                var near = 0.45 + 0.55 * b.Own; var length = 13 * near * f.Size; var way = h + 2 * length;
                var fallen = b.Y * way + _time * 210 * near * f.Size * (0.6 + 0.4 * strength);
                var y = Wrap(fallen, way) - length; var x = Wrap(b.X * w + 61.8 * Math.Floor(fallen / way) - y * 0.10, w);
                var step = (int)Math.Round(Math.Clamp(f.Light * near * f.Seen((float)x, (float)y), 0, 1) * 16);
                if (step > 0) context.DrawLine(_pens[step], new Point(x, y), new Point(x - length * 0.10, y + length));
            }
            return;
        }
        for (var i = 0; i < f.Bits.Length; i++)
        {
            var b = f.Bits[i];
            if (f.Kind == SceneMotion.FallKind.Snow)
            {
                var near = 0.4 + 0.6 * b.Own; var r = 1.9 * near * f.Size; var way = h + 8;
                var fallen = b.Y * way + _time * 24 * near * f.Size;
                var y = Wrap(fallen, way) - 4; var x = Wrap(b.X * w + 47.3 * Math.Floor(fallen / way) + 9 * f.Size * strength * Math.Sin(_time * (0.35 + 0.4 * b.Phase) + b.Phase * 40), w);
                var light = f.Light * (0.35 + 0.65 * near) * f.Seen((float)x, (float)y);
                if (light > 0.03) context.DrawEllipse(Of(0, light), null, new Point(x, y), r, r);
            }
            else if (f.Kind == SceneMotion.FallKind.Fireflies)
            {
                var x = Wrap(b.X * w + 22 * f.Size * Math.Sin(_time * 0.23 * (0.6 + b.Own) + b.Phase * 40) * strength, w);
                var y = f.Ground - (6 + 58 * b.Y) * f.Size + 9 * f.Size * strength * Math.Sin(_time * 0.37 * (0.6 + b.Phase) + b.Own * 40);
                var on = Math.Pow(Math.Max(0, Math.Sin(_time * (0.5 + 0.6 * b.Own) + b.Phase * 50)), 1.5) * f.Light * f.Seen((float)x, (float)y);
                if (on < 0.03) continue;
                context.DrawEllipse(Of(0, on * 0.22), null, new Point(x, y), 4.4 * f.Size, 4.4 * f.Size);
                context.DrawEllipse(Of(0, on), null, new Point(x, y), 1.3 * f.Size, 1.3 * f.Size);
            }
            else
            {
                // petals and leaves: they sail down in arcs and turn while they do
                var leaf = f.Kind == SceneMotion.FallKind.Leaves; var way = h + 24;
                var fallen = b.Y * way + _time * (leaf ? 13 : 9) * (0.7 + 0.6 * b.Own) * f.Size;
                var swing = _time * (0.5 + 0.35 * b.Phase) + b.Phase * 40;
                var y = Wrap(fallen, way) - 12; var x = Wrap(b.X * (w + 40) + 71.7 * Math.Floor(fallen / way) + _time * 5 * f.Size * strength + 16 * f.Size * strength * Math.Sin(swing), w + 40) - 20;
                var light = f.Light * f.Seen((float)Math.Clamp(x, 0, w), (float)y);
                if (light < 0.04) continue;
                var turn = Matrix.CreateScale(1, 0.35 + 0.65 * Math.Abs(Math.Cos(swing * 0.8))) * Matrix.CreateRotation(0.7 * Math.Cos(swing) + b.Own * 6) * Matrix.CreateTranslation(x, y);
                using (context.PushTransform(turn)) context.DrawEllipse(Of(i, light), null, default, (leaf ? 3.9 : 2.7) * f.Size, (leaf ? 2.0 : 1.9) * f.Size);
            }
        }
    }
}
