using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BibleStudy.App;

/// <summary>
/// A small Bible drawn as a real book, seen a little from above right: a leather cover with grain, a rounded spine with the hinge groove,
/// gilt page edges with the lines of the sheets on the top and on the fore-edge, the title stamped in gold foil into the leather, a ribbon
/// marker hanging out at the bottom and a soft shadow on the ground. Under the mouse the book rises off its shadow.
/// </summary>
public sealed class BookCover : Control
{
    public static readonly StyledProperty<double> LiftProperty = AvaloniaProperty.Register<BookCover, double>(nameof(Lift));

    /// <summary>0 = lying on the shelf, 1 = lifted under the mouse: the book rises, its shadow grows softer and lighter.</summary>
    public double Lift { get => GetValue(LiftProperty); set => SetValue(LiftProperty, value); }

    static BookCover() => AffectsRender<BookCover>(LiftProperty);

    readonly Color _cover, _spine;
    readonly string _title, _lang;
    readonly bool _selected;
    readonly FontFamily _serif;

    public BookCover(Color cover, Color spine, string title, string lang, bool selected, FontFamily serif, double width)
    {
        _cover = cover; _spine = spine; _title = title; _lang = lang; _selected = selected; _serif = serif;
        Width = width;
        Height = Math.Round(width * 1.36);
    }

    /// <summary>The book rises while the mouse is over <paramref name="host"/> (the button around it, with its name) and is pressed down a little under the finger.</summary>
    public void RiseOnHover(Control host)
    {
        Transitions = [new DoubleTransition { Property = LiftProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() }];
        host.PointerEntered += (_, _) => Lift = Motion.Strength;
        host.PointerExited += (_, _) => Lift = 0;
        host.AddHandler(PointerPressedEvent, (_, _) => Lift = Motion.A(0.3), RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        host.AddHandler(PointerReleasedEvent, (_, _) => Lift = host.IsPointerOver ? Motion.Strength : 0, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
    }

    // ---- colours ---------------------------------------------------------------------------------------------------

    static Color Mix(Color a, Color b, double k) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * k), (byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
    static Color Light(Color c, double k) => Mix(c, Colors.White, k);
    static Color Dark(Color c, double k) => Mix(c, Colors.Black, k);
    static Color A(byte a, Color c) => Color.FromArgb(a, c.R, c.G, c.B);

    static readonly Color GoldHi = Color.Parse("#F8E4A6"), Gold = Color.Parse("#D9B060"), GoldMid = Color.Parse("#B88B3A"), GoldLo = Color.Parse("#7C5A22");

    static LinearGradientBrush Lin(Point a, Point b, params (Color c, double at)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = new RelativePoint(a, RelativeUnit.Absolute), EndPoint = new RelativePoint(b, RelativeUnit.Absolute) };
        foreach (var (c, at) in stops) g.GradientStops.Add(new GradientStop(c, at));
        return g;
    }

    /// <summary>Gold foil: a bright band, a darker band and a bright edge again, as polished metal catches the light.</summary>
    static LinearGradientBrush Foil(double top, double bottom) =>
        Lin(new(0, top), new(0, bottom), (GoldHi, 0), (Gold, 0.35), (GoldLo, 0.55), (GoldMid, 0.75), (GoldHi, 1));

    /// <summary>The same for text, whose brush is measured on the text itself.</summary>
    static readonly LinearGradientBrush TextFoil = new()
    {
        StartPoint = new RelativePoint(0, 0.15, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 0.95, RelativeUnit.Relative),
        GradientStops = { new(GoldHi, 0), new(Gold, 0.3), new(GoldLo, 0.55), new(GoldMid, 0.75), new(GoldHi, 1) },
    };

    /// <summary>Gold foil over a larger area (the frame): the light runs across it diagonally, bright where it faces the light.</summary>
    static LinearGradientBrush Foil(Rect r) =>
        Lin(r.TopLeft, r.BottomRight, (GoldHi, 0), (Gold, 0.2), (GoldMid, 0.45), (GoldHi, 0.62), (GoldMid, 0.8), (GoldLo, 1));

    // ---- the grain of the leather: one tile, made once ---------------------------------------------------------------

    static Bitmap? _grain;

    /// <summary>
    /// Pebbled leather: a tileable cell pattern (each pebble a small dome with light from the top left, creases between them in the dark),
    /// stored as white and black with alpha so that it lies over any colour.
    /// </summary>
    static Bitmap Grain()
    {
        if (_grain is { } g) return g;
        const int cells = 16, cell = 6, size = cells * cell;
        var rnd = new Random(7);
        var pts = new (double X, double Y)[cells, cells];
        for (var i = 0; i < cells; i++) for (var j = 0; j < cells; j++) pts[i, j] = ((i + 0.2 + rnd.NextDouble() * 0.6) * cell, (j + 0.2 + rnd.NextDouble() * 0.6) * cell);
        var px = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            // the nearest and the second nearest point (the tile wraps around): the difference is small on a crease
            double d1 = double.MaxValue, d2 = double.MaxValue, nx = 0, ny = 0;
            var ci = x / cell; var cj = y / cell;
            for (var di = -1; di <= 1; di++) for (var dj = -1; dj <= 1; dj++)
            {
                var i = (ci + di + cells) % cells; var j = (cj + dj + cells) % cells;
                var p = pts[i, j];
                var fx = p.X + (ci + di < 0 ? -size : ci + di >= cells ? size : 0);
                var fy = p.Y + (cj + dj < 0 ? -size : cj + dj >= cells ? size : 0);
                var d = Math.Sqrt((x - fx) * (x - fx) + (y - fy) * (y - fy));
                if (d < d1) { d2 = d1; d1 = d; nx = fx; ny = fy; } else if (d < d2) d2 = d;
            }
            var crease = Math.Clamp((d2 - d1) / 3.2, 0, 1);             // 0 on the crease, 1 inside a pebble
            var light = ((nx - x) + (ny - y)) / (cell * 0.9);              // lit on the side towards the top left
            var v = -(1 - crease) * (1 - crease) * 0.42 + crease * Math.Clamp(-light, -1, 1) * 0.16 + (rnd.NextDouble() - 0.5) * 0.10;
            var a = (byte)Math.Clamp(Math.Abs(v) * 255, 0, 255);
            var w = v > 0 ? a : (byte)0;
            var o = (y * size + x) * 4;
            px[o] = w; px[o + 1] = w; px[o + 2] = w; px[o + 3] = a;   // premultiplied BGRA
        }
        var wb = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = wb.Lock())
            for (var row = 0; row < size; row++) Marshal.Copy(px, row * size * 4, fb.Address + row * fb.RowBytes, size * 4);
        return _grain = wb;
    }

    // ---- drawing ------------------------------------------------------------------------------------------------------

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        if (w < 8 || h < 8) return;
        var small = w < 40;
        var lift = Lift;

        // the book as a box: front cover, its depth goes to the upper right (dx, dy)
        var dx = Math.Max(2, w * 0.10); var dy = Math.Max(1.5, w * 0.065);
        var ribbon = small ? 0 : h * 0.06;
        var front = new Rect(0, dy, w - dx, h - dy - ribbon - Math.Max(1, h * 0.012));
        var rise = lift * Math.Max(1.5, w * 0.05);
        var back = front.Translate(new Vector(dx, -dy));
        var r = Math.Max(1.5, w * 0.05);

        // the shadow on the ground stays where it is; the book rises above it
        // (a box shadow leaves out the inside of its box, so the box stays hidden under the book, also when it is lifted)
        var shadowRect = new Rect(front.X + w * 0.03, front.Y + front.Height * 0.06, front.Width - w * 0.03, front.Height * 0.94 - rise);
        var sh = BoxShadows.Parse(string.Create(CultureInfo.InvariantCulture,
            $"{w * (0.03 + 0.04 * lift):0.##} {w * (0.05 + 0.07 * lift):0.##} {w * (0.08 + 0.10 * lift):0.##} 0 #{(byte)(0x70 - 0x28 * lift):X2}000000, 0 {w * 0.012:0.##} {w * 0.02 + 0.6:0.##} 0 #{(byte)(0x60 - 0x40 * lift):X2}000000"));
        ctx.DrawRectangle(Brushes.Transparent, null, new RoundedRect(shadowRect, r), sh);

        using var up = ctx.PushTransform(Matrix.CreateTranslation(0, -rise));

        // the back cover behind, a thin edge of leather around the pages
        var leatherEdge = Dark(_spine, 0.25);
        ctx.DrawRectangle(new SolidColorBrush(leatherEdge), null, new RoundedRect(back, r));

        // the block of pages between the covers: head (top) and fore-edge (right), set in a little from the covers ("the squares")
        var inset = Math.Max(0.8, w * 0.025);
        double c0 = 0.14, c1 = 0.86;   // the pages fill the depth between the two covers
        Point P(double x, double y, double t) => new(x + dx * t, y - dy * t);
        var headTop = front.Top + inset * 0.2;
        var right = front.Right - inset * 0.2;
        var leftPage = front.Left + w * 0.09;
        // fore-edge
        var fore = new StreamGeometry();
        using (var g = fore.Open())
        {
            g.BeginFigure(P(right, headTop, c0), true);
            g.LineTo(P(right, headTop, c1)); g.LineTo(P(right, front.Bottom - inset, c1)); g.LineTo(P(right, front.Bottom - inset, c0));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(Lin(new(right, 0), new(right + dx, 0), (Dark(GoldMid, 0.18), 0), (GoldMid, 0.5), (Dark(GoldMid, 0.3), 1)), null, fore);
        // head
        var head = new StreamGeometry();
        using (var g = head.Open())
        {
            g.BeginFigure(P(leftPage, headTop, c0), true);
            g.LineTo(P(right, headTop, c0)); g.LineTo(P(right, headTop, c1)); g.LineTo(P(leftPage, headTop, c1));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(Lin(new(0, headTop - dy), new(0, headTop), (GoldHi, 0), (Gold, 1)), null, head);
        // the sheets: fine lines on both edges, not quite even, as paper never is
        if (!small)
        {
            var lines = (int)Math.Clamp(w * 0.18, 5, 14);
            var rnd = new Random(_title.Length * 31 + 5);
            var pen = new Pen(new SolidColorBrush(A(0x55, GoldLo)), Math.Max(0.4, w * 0.006));
            var penHi = new Pen(new SolidColorBrush(A(0x50, GoldHi)), Math.Max(0.4, w * 0.006));
            for (var i = 1; i < lines; i++)
            {
                var t = c0 + (c1 - c0) * (i + (rnd.NextDouble() - 0.5) * 0.5) / lines;
                ctx.DrawLine(i % 3 == 0 ? penHi : pen, P(right, headTop + 0.5, t), P(right, front.Bottom - inset - 0.5, t));
                ctx.DrawLine(i % 3 == 1 ? penHi : pen, P(leftPage + 1, headTop, t), P(right - 0.5, headTop, t));
            }
        }
        // the inner edge of the front cover where it meets the pages: a thin strip of leather thickness
        var edge = new StreamGeometry();
        using (var g = edge.Open())
        {
            g.BeginFigure(new Point(front.Left + r, front.Top), true);
            g.LineTo(new Point(front.Right - r, front.Top));
            g.ArcTo(new Point(front.Right, front.Top + r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            g.LineTo(new Point(front.Right, front.Bottom - r));
            g.LineTo(P(front.Right, front.Bottom - r, c0)); g.LineTo(P(front.Right, front.Top + r * 0.4, c0));
            g.LineTo(P(front.Right - r, front.Top, c0)); g.LineTo(P(front.Left + r, front.Top, c0));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(Dark(_cover, 0.35)), null, edge);

        // ---- the front cover -----------------------------------------------------------------------------------------
        var rr = new RoundedRect(front, r * 0.6, r, r, r * 0.6);
        // leather: light from the top left, a little darker towards the spine where the cover bends round
        ctx.DrawRectangle(Lin(front.TopLeft, front.BottomRight, (Light(_cover, 0.10), 0), (_cover, 0.45), (Dark(_cover, 0.22), 1)), null, rr);
        var spineW = Math.Max(2.5, w * 0.11);
        using (ctx.PushClip(rr))
        {
            // the round spine coming over the edge, and the hinge groove beside it
            ctx.DrawRectangle(Lin(new(front.Left, 0), new(front.Left + spineW, 0),
                (Dark(_spine, 0.4), 0), (Dark(_spine, 0.05), 0.4), (Dark(_spine, 0.12), 0.75), (Dark(_spine, 0.3), 1)), null, new Rect(front.Left, front.Top, spineW, front.Height));
            var gx = front.Left + spineW;
            ctx.DrawRectangle(new SolidColorBrush(A(0x70, Colors.Black)), null, new Rect(gx, front.Top, Math.Max(0.7, w * 0.012), front.Height));
            ctx.DrawRectangle(new SolidColorBrush(A(0x30, Colors.White)), null, new Rect(gx + Math.Max(0.7, w * 0.012), front.Top, Math.Max(0.6, w * 0.01), front.Height));

            // the grain
            var tile = 16 * Math.Max(1.2, w * 0.028);
            ctx.DrawRectangle(new ImageBrush(Grain())
            {
                TileMode = TileMode.Tile, Stretch = Stretch.Fill, Opacity = small ? 0.35 : 0.55,
                DestinationRect = new RelativeRect(0, 0, tile, tile, RelativeUnit.Absolute),
            }, null, front);

            // the leather darkens towards its edges, where it is worn and turned in
            ctx.DrawRectangle(new RadialGradientBrush
            {
                Center = new RelativePoint(0.42, 0.38, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.42, 0.38, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.7, RelativeUnit.Relative),
                GradientStops = { new(A(0, Colors.Black), 0.55), new(A(0x50, Colors.Black), 1) },
            }, null, front);

            // sheen of the leather: a wide soft gloss across the upper left, and the edges catch and lose the light
            ctx.DrawRectangle(Lin(front.TopLeft, new Point(front.Left + front.Width * 0.9, front.Top + front.Height * 0.7),
                (A(0x26, Colors.White), 0.12), (A(0x0C, Colors.White), 0.38), (A(0x00, Colors.White), 0.6), (A(0x18, Colors.Black), 1)), null, front);
        }
        // bevel: a light rim at the top and left, a darker one at the bottom and right
        var rim = Math.Max(0.6, w * 0.01);
        var inner = new RoundedRect(front.Deflate(rim / 2), r * 0.6, r, r, r * 0.6);
        ctx.DrawRectangle(null, new Pen(Lin(front.TopLeft, front.BottomRight, (A(0x55, Colors.White), 0), (A(0x10, Colors.White), 0.4), (A(0x00, Colors.White), 0.6), (A(0x50, Colors.Black), 1)), rim), inner);

        // ---- the gold stamping ---------------------------------------------------------------------------------------
        var face = new Rect(front.Left + spineW + w * 0.05, front.Top, front.Right - front.Left - spineW - w * 0.05 - w * 0.04, front.Height);
        var cx = face.Center.X;
        if (!small)
        {
            // a double frame of fine gold lines
            var f1 = face.Deflate(new Thickness(0, h * 0.06, 0, h * 0.06));
            var f2 = f1.Deflate(Math.Max(1.2, w * 0.03));
            Stamp(ctx, (f, o) => f.DrawRectangle(null, new Pen(o ?? Foil(f1), Math.Max(0.7, w * 0.014)), new RoundedRect(f1, Math.Max(1, w * 0.02))), w);
            Stamp(ctx, (f, o) => f.DrawRectangle(null, new Pen(o ?? Foil(f2), Math.Max(0.5, w * 0.008)), new RoundedRect(f2, Math.Max(0.8, w * 0.012))), w);

            // a cross above the title
            var cs = w * 0.13; var cw = Math.Max(1, w * 0.022); var top = front.Top + front.Height * 0.20;
            Stamp(ctx, (f, o) =>
            {
                var b = o ?? Foil(top, top + cs);
                f.DrawRectangle(b, null, new Rect(cx - cw / 2, top, cw, cs));
                f.DrawRectangle(b, null, new Rect(cx - cs * 0.32, top + cs * 0.28, cs * 0.64, cw));
            }, w);
            // a fine rule below the title and the language under it
            var ry = front.Top + front.Height * 0.64;
            Stamp(ctx, (f, o) => f.DrawRectangle(o ?? Foil(ry, ry + 1), null, new Rect(cx - face.Width * 0.22, ry, face.Width * 0.44, Math.Max(0.6, w * 0.01))), w);
            if (_lang.Length > 0 && w >= 90)   // smaller, the letters would only be a blot
            {
                var lt = Text(_lang, Math.Max(6.5, w * 0.085), FontWeight.SemiBold, face.Width * 0.8, TextFoil);
                var ly = ry + h * 0.035;
                Stamp(ctx, (f, o) => { lt.SetForegroundBrush(o ?? TextFoil); f.DrawText(lt, new Point(cx - lt.Width / 2, ly)); }, w);
            }
        }

        // the title
        var size = small ? Math.Max(8, w * 0.3) : Math.Clamp(face.Width * 0.92 / Math.Max(3, _title.Length * 0.62), 8.5, w * 0.22);
        var room = small ? face.Width + w * 0.08 : face.Width - 2 * Math.Max(1.2, w * 0.03) - w * 0.06;   // inside the frame
        var tt = Text(_title, size, FontWeight.Bold, 10000, TextFoil);
        if (tt.WidthIncludingTrailingWhitespace > room * 0.94) tt = Text(_title, Math.Max(6, size * room * 0.94 / tt.WidthIncludingTrailingWhitespace), FontWeight.Bold, room, TextFoil);
        var ty = small ? front.Top + (front.Height - tt.Height) / 2 : front.Top + front.Height * 0.47 - tt.Height / 2;
        var tx = (small ? (front.Left + spineW + front.Right) / 2 : cx) - tt.Width / 2;
        Stamp(ctx, (f, o) => { tt.SetForegroundBrush(o ?? TextFoil); f.DrawText(tt, new Point(tx, ty)); }, w);

        // ---- the ribbon marker -------------------------------------------------------------------------------------------
        if (ribbon > 0)
        {
            var rw = Math.Max(2, w * 0.07); var rx = front.Left + front.Width * 0.62 + dx * 0.5; var ry0 = front.Bottom - dy * 0.5; var ry1 = h - 0.5;
            var rib = new StreamGeometry();
            using (var g = rib.Open())
            {
                g.BeginFigure(new Point(rx, ry0), true);
                g.LineTo(new Point(rx + rw, ry0)); g.LineTo(new Point(rx + rw, ry1)); g.LineTo(new Point(rx + rw / 2, ry1 - rw * 0.55)); g.LineTo(new Point(rx, ry1));
                g.EndFigure(true);
            }
            var red = Color.Parse("#A3262B");
            ctx.DrawGeometry(Lin(new(rx, 0), new(rx + rw, 0), (Dark(red, 0.2), 0), (Light(red, 0.15), 0.4), (Dark(red, 0.35), 1)), null, rib);
            ctx.DrawRectangle(new SolidColorBrush(A(0x60, Colors.Black)), null, new Rect(rx, ry0, rw, Math.Max(0.8, h * 0.012)));
        }

        // ---- chosen: a ring of gold around the book --------------------------------------------------------------------
        if (_selected)
        {
            var ring = new Rect(front.Left, back.Top, back.Right - front.Left, front.Bottom - back.Top).Inflate(Math.Max(1.5, w * 0.035));
            ctx.DrawRectangle(null, new Pen(new SolidColorBrush(Gold), Math.Max(1.5, w * 0.03)), new RoundedRect(ring, r * 1.6));
        }
    }

    FormattedText Text(string s, double size, FontWeight weight, double maxWidth, IBrush brush) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(_serif, FontStyle.Normal, weight), size, brush)
        {
            MaxTextWidth = Math.Max(1, maxWidth), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
        };

    /// <summary>
    /// Gold pressed into leather: the foil sits a little lower than the cover, so its upper edge is in shadow and its lower edge catches
    /// the light. The same drawing three times: dark up, light down, then the foil itself.
    /// </summary>
    static void Stamp(DrawingContext ctx, Action<DrawingContext, IBrush?> draw, double w)
    {
        var o = Math.Max(0.45, w * 0.009);
        using (ctx.PushTransform(Matrix.CreateTranslation(0, -o))) draw(ctx, StampDark);
        using (ctx.PushTransform(Matrix.CreateTranslation(0, o))) draw(ctx, StampLight);
        draw(ctx, null);
    }

    static readonly IBrush StampDark = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), StampLight = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
}
