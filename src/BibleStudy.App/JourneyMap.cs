using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using BibleStudy.Core.Import;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The journey through the Bible: a map with a winding way through all 66 books. A land nobody has read lies in the mist; every chapter
/// that is read brings light to the land around its book, in the color of the book, until the whole map shines. The ground is drawn once per size
/// and state, off the UI thread (<see cref="Paint"/>); the way, the books and their names lie over it.
/// </summary>
public sealed class JourneyMap : Control
{
    /// <summary>A book on the way: how much of it is read (0..1).</summary>
    public sealed record Stop(string Id, string Name, string Short, Color Color, double Read, int Done, int Chapters, bool OldTestament);

    /// <summary>A book on the map was chosen.</summary>
    public event Action<string>? Chosen;

    IReadOnlyList<Stop> _stops = [];
    string? _here;
    Point[] _at = [];
    double _wide, _newTestamentY;
    Bitmap? _dim, _lit;
    int _painting;
    double _light = 1;   // 0..1 while the lights go on
    int _hover = -1;
    bool _fresh;

    public JourneyMap()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = true;
        this.OnPress((_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && Hit(e.GetPosition(this)) is >= 0 and var i) Chosen?.Invoke(_stops[i].Id); });
        PointerMoved += (_, e) =>
        {
            var i = e.Pointer.Type == PointerType.Mouse ? Hit(e.GetPosition(this)) : -1;
            if (i == _hover) return;
            _hover = i;
            ToolTip.SetTip(this, i < 0 ? null : L("{0} · {1}/{2} gelesen", _stops[i].Name, _stops[i].Done, _stops[i].Chapters));
            InvalidateVisual();
        };
        PointerExited += (_, _) => { if (_hover >= 0) { _hover = -1; InvalidateVisual(); } };
        SizeChanged += (_, _) => _ = PaintAsync();
        ActualThemeVariantChanged += (_, _) => _ = PaintAsync();
        AttachedToVisualTree += (_, _) => _ = PaintAsync();
    }

    /// <summary>Shows the books in their order; <paramref name="here"/> is the one being read. <paramref name="fresh"/>: the page has just been opened, the lights go on one after the other.</summary>
    public void Show(IReadOnlyList<Stop> stops, string? here, bool fresh)
    {
        _stops = stops; _here = here; _fresh = fresh && Motion.Enabled();
        _light = _fresh ? 0 : 1;
        InvalidateMeasure();
    }

    // ---- where everything lies ----------------------------------------------------------------------------------------

    const double Radius = 15;
    bool Narrow => _wide < 520;

    protected override Size MeasureOverride(Size available)
    {
        _wide = double.IsFinite(available.Width) ? available.Width : 900;
        var perRow = Math.Clamp((int)(_wide / (Narrow ? 66 : 88)), 4, 12);
        var stepX = _wide / perRow; var stepY = Narrow ? 80 : 92;
        _at = new Point[_stops.Count];
        double y = 62; var inRow = 0; var row = 0;
        _newTestamentY = -1;
        for (var i = 0; i < _stops.Count; i++)
        {
            if (i > 0 && _stops[i - 1].OldTestament && !_stops[i].OldTestament)
            {
                // the New Testament begins a stretch of its own
                y += stepY + 46; inRow = 0; row++; _newTestamentY = y - 58;
            }
            else if (inRow == perRow) { y += stepY; inRow = 0; row++; }
            // there and back like a mountain road, never quite straight
            var col = row % 2 == 0 ? inRow : perRow - 1 - inRow;
            var swing = Math.Sin(inRow * 1.25 + row * 1.9) * stepY * 0.13 + (ScenePainter.Hash(i, 71) - 0.5) * stepY * 0.10;
            _at[i] = new Point(stepX * (col + 0.5) + (ScenePainter.Hash(i, 72) - 0.5) * stepX * 0.18, y + swing);
            inRow++;
        }
        return new Size(_wide, _stops.Count == 0 ? 0 : y + 64);
    }

    int Hit(Point p)
    {
        var best = -1; var near = 34.0 * 34;
        for (var i = 0; i < _at.Length; i++)
        {
            var dx = _at[i].X - p.X; var dy = _at[i].Y + 6 - p.Y; var d = dx * dx + dy * dy;
            if (d < near) { near = d; best = i; }
        }
        return best;
    }

    // ---- the ground ---------------------------------------------------------------------------------------------------

    Color Res(string key, Color fallback) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color : fallback;

    async Task PaintAsync()
    {
        if (Bounds.Width < 8 || Bounds.Height < 8 || _stops.Count == 0 || TopLevel.GetTopLevel(this) is not { } top) return;
        var turn = ++_painting;
        var scale = Math.Min(Math.Min(1.5, top.RenderScaling), Math.Sqrt(1_500_000 / (Bounds.Width * Bounds.Height)));
        var size = new PixelSize((int)Math.Ceiling(Bounds.Width * scale), (int)Math.Ceiling(Bounds.Height * scale));
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var page = Res("BsSurface", dark ? Colors.Black : Colors.White); var ink = Res("BsMuted", Colors.Gray);
        var stops = _stops; var at = _at.ToArray();
        try
        {
            var (dim, lit) = await Task.Run(() => (Paint(stops, at, size, scale, dark, page, ink, false), Paint(stops, at, size, scale, dark, page, ink, true)));
            if (turn != _painting) return;
            var (oldDim, oldLit) = (_dim, _lit);
            _dim = BookScene.ToBitmap(dim, size); _lit = BookScene.ToBitmap(lit, size);
            Avalonia.Threading.DispatcherTimer.RunOnce(() => { oldDim?.Dispose(); oldLit?.Dispose(); }, TimeSpan.FromSeconds(2));
            InvalidateVisual();
            if (_fresh) { _fresh = false; Motion.Run(this, 2200, t => { _light = t; InvalidateVisual(); }); }
        }
        catch (Exception ex) { ErrorLog.Write(ex); _light = 1; }   // the way and the books are drawn without the ground too
    }

    static byte[] Paint(IReadOnlyList<Stop> stops, Point[] at, PixelSize size, double scale, bool dark, Color page, Color ink, bool lit)
    {
        int w = size.Width, h = size.Height;
        var px = new byte[w * h * 4];
        // the light, worked out on a coarse grid (it is soft) and spread between its points
        const int cell = 8;
        int gw = w / cell + 2, gh = h / cell + 2;
        var light = new float[gw * gh * 4];   // strength and color
        if (lit)
            Parallel.For(0, gh, gy =>
            {
                for (var gx = 0; gx < gw; gx++)
                {
                    var x = gx * cell / scale; var y = gy * cell / scale;
                    float dimmed = 1, sum = 1e-4f, r = 0, g = 0, b = 0;
                    for (var i = 0; i < stops.Count; i++)
                    {
                        if (stops[i].Read <= 0) continue;
                        var dx = x - at[i].X; var dy = (y - at[i].Y) * 1.05; var d2 = dx * dx + dy * dy;
                        if (d2 > 190 * 190) continue;
                        // a book just begun is a lantern, a finished one lights up its land
                        var reach = 26 + 44 * Math.Sqrt(stops[i].Read);
                        var glow = (float)((0.45 + 0.55 * stops[i].Read) * Math.Exp(-d2 / (2 * reach * reach)));
                        dimmed *= 1 - glow; sum += glow;
                        r += glow * stops[i].Color.R; g += glow * stops[i].Color.G; b += glow * stops[i].Color.B;
                    }
                    var p = (gy * gw + gx) * 4;
                    light[p] = 1 - dimmed; light[p + 1] = r / sum; light[p + 2] = g / sum; light[p + 3] = b / sum;
                }
            });
        // the shape of the land: soft hills, lit from the upper left, with the contour lines of a map
        float Height(float x, float y)
        {
            float sum = 0, amp = 0.5f, all = 0; var fx = x / 96; var fy = y / 78;
            for (var o = 0; o < 4; o++)
            {
                int ix = (int)MathF.Floor(fx), iy = (int)MathF.Floor(fy); float tx = ScenePainter.Smooth(fx - ix), ty = ScenePainter.Smooth(fy - iy);
                float N(int a, int c) => ScenePainter.Hash(a + c * 157, 400 + o);
                var top = N(ix, iy) + (N(ix + 1, iy) - N(ix, iy)) * tx; var low = N(ix, iy + 1) + (N(ix + 1, iy + 1) - N(ix, iy + 1)) * tx;
                sum += amp * (top + (low - top) * ty); all += amp; amp *= 0.5f; fx *= 2.03f; fy *= 2.03f;
            }
            return sum / all;
        }
        Parallel.For(0, h, row =>
        {
            var y = (float)(row / scale);
            for (var col = 0; col < w; col++)
            {
                var x = (float)(col / scale);
                var high = Height(x, y);
                var slope = Math.Clamp((Height(x + 3, y + 3) - high) * 9, -1, 1);
                var line = high * 13; var off = MathF.Abs(line - MathF.Round(line));
                var contour = 1 - ScenePainter.Smooth(off * 9);
                float R = page.R, G = page.G, B = page.B;
                void Mix(float r, float g, float b, float t) { R += (r - R) * t; G += (g - G) * t; B += (b - B) * t; }
                if (!lit)
                {
                    // in the mist: hardly a shape
                    Mix(ink.R, ink.G, ink.B, 0.07f - 0.035f * slope + 0.05f * contour);
                }
                else
                {
                    float gx = col / (float)cell, gy = row / (float)cell; int ix = (int)gx, iy = (int)gy; float tx = gx - ix, ty = gy - iy;
                    float At(int c)
                    {
                        float a = light[(iy * gw + ix) * 4 + c], b = light[(iy * gw + ix + 1) * 4 + c], d = light[((iy + 1) * gw + ix) * 4 + c], e = light[((iy + 1) * gw + ix + 1) * 4 + c];
                        return a + (b - a) * tx + (d + (e - d) * tx - (a + (b - a) * tx)) * ty;
                    }
                    var on = At(0);
                    Mix(ink.R, ink.G, ink.B, (0.07f - 0.035f * slope + 0.05f * contour) * (1 - on));
                    Mix(At(1), At(2), At(3), on * (dark ? 0.50f : 0.46f) * (0.86f - 0.42f * slope + 0.30f * contour));
                    if (slope < 0) { var sun = on * -slope * (dark ? 0.16f : 0.34f); Mix(255, 244, 214, sun); }
                }
                var p = (row * w + col) * 4;
                px[p] = (byte)B; px[p + 1] = (byte)G; px[p + 2] = (byte)R; px[p + 3] = 255;
            }
        });
        return px;
    }

    // ---- the way and the books ----------------------------------------------------------------------------------------

    /// <summary>The way from one book to the next as a soft curve.</summary>
    static StreamGeometry Way(Point[] at, int from, int to)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(at[from], false);
        for (var i = from; i < to; i++)
        {
            var a = at[Math.Max(from, i - 1)]; var b = at[i]; var d = at[i + 1]; var e = at[Math.Min(to, i + 2)];
            c.CubicBezierTo(b + (d - a) / 6, d - (e - b) / 6, d);
        }
        c.EndFigure(false);
        return g;
    }

    public override void Render(DrawingContext context)
    {
        var all = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, all);
        if (_stops.Count == 0 || _at.Length != _stops.Count) return;
        if (_dim is { } dim) context.DrawImage(dim, new Rect(dim.Size), all);
        if (_lit is { } lit) using (context.PushOpacity(Math.Clamp(_light * 1.15, 0, 1))) context.DrawImage(lit, new Rect(lit.Size), all);

        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var text = Res("BsText", Colors.Gray); var muted = Res("BsMuted", Colors.Gray); var ground = Res("BsSurface", Colors.Black); var accent = Res("BsAccent", Colors.Gray);
        var font = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

        // the names first: the way leaves them free
        var names = new (FormattedText Text, Point At)[_stops.Count];
        var free = new GeometryGroup { FillRule = FillRule.NonZero };
        for (var i = 0; i < _stops.Count; i++)
        {
            var s = _stops[i];
            var name = new FormattedText(Narrow ? s.Short : s.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 11.5, new ImmutableSolidColorBrush(s.Read > 0 || i == _hover ? text : muted))
                { MaxTextWidth = Math.Max(40, Bounds.Width / 4), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            var at = new Point(Math.Clamp(_at[i].X - name.Width / 2, 4, Math.Max(4, Bounds.Width - name.Width - 4)), _at[i].Y + Radius + 7);
            names[i] = (name, at);
            free.Children.Add(new RectangleGeometry(new Rect(at.X - 4, at.Y, name.Width + 8, name.Height)));
        }

        var faint = new ImmutablePen(new ImmutableSolidColorBrush(muted, 0.55), 2, new ImmutableDashStyle([0.1, 3.2], 0), PenLineCap.Round);
        var split = Enumerable.Range(1, _stops.Count - 1).FirstOrDefault(i => _stops[i - 1].OldTestament && !_stops[i].OldTestament);
        using (context.PushGeometryClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), free)))
        {
            if (split > 1) context.DrawGeometry(null, faint, Way(_at, 0, split - 1));
            if (_stops.Count - split > 1) context.DrawGeometry(null, faint, Way(_at, split, _stops.Count - 1));
        }
        // between two finished books the way is walked
        for (var i = 1; i < _stops.Count; i++)
            if (i != split && _stops[i].Read >= 1 && _stops[i - 1].Read >= 1 && On(i) >= 1)
            {
                var a = _at[Math.Max(i >= split && split > 0 ? split : 0, i - 2)]; var b = _at[i - 1]; var d = _at[i]; var e = _at[Math.Min(_stops.Count - 1, i + 1)];
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(b, false); c.CubicBezierTo(b + (d - a) / 6, d - (e - b) / 6, d); c.EndFigure(false); }
                context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(_stops[i].Color, 0.9), 3, null, PenLineCap.Round), g);
            }

        if (_newTestamentY > 0)
        {
            var t = new FormattedText(L("Neues Testament"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current!.FindResource("UiSerif")!, FontStyle.Normal, FontWeight.SemiBold), 20, new ImmutableSolidColorBrush(text));
            context.DrawText(t, new Point((Bounds.Width - t.Width) / 2, _newTestamentY - 24));
        }

        for (var i = 0; i < _stops.Count; i++)
        {
            var s = _stops[i]; var p = _at[i]; var on = On(i);
            var r = Radius + (i == _hover ? 2.5 : 0);
            var done = s.Read >= 1;
            if (s.Read > 0 && on > 0) context.DrawEllipse(new ImmutableSolidColorBrush(s.Color, (done ? 0.30 : 0.16) * on), null, p, r + 8, r + 8);
            context.DrawEllipse(new ImmutableSolidColorBrush(done && on > 0 ? Blend(ground, s.Color, on * (dark ? 0.72 : 0.80)) : ground), new ImmutablePen(new ImmutableSolidColorBrush(s.Read > 0 ? s.Color : muted, s.Read > 0 ? 0.55 : 0.45), 1.5), p, r, r);
            if (s.Read is > 0 and < 1 && on > 0) context.DrawGeometry(null, new ImmutablePen(new ImmutableSolidColorBrush(s.Color), 3.5, null, PenLineCap.Round), Arc(p, r, s.Read * on));
            if (s.Id == _here) context.DrawEllipse(null, new ImmutablePen(new ImmutableSolidColorBrush(accent), 2), p, r + 5, r + 5);
            // finished: a tick; begun: how many chapters are read; the rest: nothing
            var mark = done ? "✓" : s.Done > 0 ? s.Done.ToString(CultureInfo.CurrentCulture) : "";
            if (done && on > 0.5)
            {
                var tick = new StreamGeometry();
                using (var c = tick.Open()) { c.BeginFigure(p + new Vector(-5.5, 0.5), false); c.LineTo(p + new Vector(-1.5, 4.5)); c.LineTo(p + new Vector(6, -4)); c.EndFigure(false); }
                context.DrawGeometry(null, new ImmutablePen(Brushes.White.ToImmutable(), 2.4, null, PenLineCap.Round, PenLineJoin.Round), tick);
            }
            else if (mark.Length > 0 && !done)
            {
                var n = new FormattedText(mark, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 11, new ImmutableSolidColorBrush(text));
                context.DrawText(n, new Point(p.X - n.Width / 2, p.Y - n.Height / 2));
            }
            context.DrawText(names[i].Text, names[i].At);
        }
    }

    /// <summary>How far the light of a book is on: they go on along the way, one after the other.</summary>
    double On(int i)
    {
        if (_light >= 1) return 1;
        var last = 0;
        for (var j = 0; j < _stops.Count; j++) if (_stops[j].Read > 0) last = j;
        return Math.Clamp((_light * (last + 6) - i) / 6, 0, 1);
    }

    static Color Blend(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    static StreamGeometry Arc(Point center, double r, double part)
    {
        var end = Math.Min(part, 0.999) * 2 * Math.PI;
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(center + new Vector(0, -r), false);
        c.ArcTo(center + new Vector(Math.Sin(end) * r, -Math.Cos(end) * r), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise);
        c.EndFigure(false);
        return g;
    }
}

/// <summary>The whole way in one line, for the card on the start page: a small light for each book.</summary>
sealed class JourneyLine : Control
{
    readonly IReadOnlyList<JourneyMap.Stop> _stops;
    readonly Color _rest;

    public JourneyLine(IReadOnlyList<JourneyMap.Stop> stops, Color rest) { _stops = stops; _rest = rest; Height = 22; IsHitTestVisible = false; }

    public override void Render(DrawingContext context)
    {
        if (_stops.Count < 2) return;
        var step = (Bounds.Width - 12) / (_stops.Count - 1); var r = Math.Clamp(step * 0.30, 1.4, 3.6);
        for (var i = 0; i < _stops.Count; i++)
        {
            var s = _stops[i]; var p = new Point(6 + i * step, Bounds.Height / 2 + 4 * Math.Sin(i * 0.55));
            if (s.Read >= 1) context.DrawEllipse(new ImmutableSolidColorBrush(s.Color, 0.28), null, p, r * 2.3, r * 2.3);
            context.DrawEllipse(new ImmutableSolidColorBrush(s.Read > 0 ? s.Color : _rest, s.Read > 0 ? 0.45 + 0.55 * s.Read : 0.35), null, p, r, r);
        }
    }
}
