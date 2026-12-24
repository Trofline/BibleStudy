using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The picture behind the head of a chapter, the start page and the page of a book: a quiet landscape in the color of the book, another
/// one for each group of books (Sinai for the Law, a walled city for the history books, a lake for the Gospels, a ship for Acts ...).
/// The sun (in the dark look: the moon) travels across it with the chapters, from the left at the first to the right at the last.
/// Nothing is loaded: <see cref="ScenePainter"/> draws it, once per size and off the UI thread; afterwards it is one picture that scrolls
/// with the text and costs no more than that. The light follows the hour of the day (<see cref="DayLight"/>), and over the picture a few things move very
/// quietly (<see cref="SceneLife"/>). It runs out to nothing at the top and the bottom, so it has no edge on the page.
/// </summary>
public sealed class BookScene : Control
{
    /// <summary>What is shown; Progress = how far into the book (0..1), Card = fills a card (no fading at the edges), Low = the light stands just over the horizon (the sky above it belongs to words), Hour = the time of day (null: no hour, the plain light of the look), Season = the colors of the land (null: those of the book alone), Weather = rain or snow, Size = how large the things in it are (smaller: a wider view, for a whole screen), Beside = so many points on the right lie under something else: sky and hills run on there, the light and what stands in the land keep clear of it.</summary>
    public sealed record Spec(BookCategory Kind, Color Tint, double Progress, int Seed, bool Card, bool Low = false, double? Hour = null, Season? Season = null, Weather Weather = Weather.None, double Size = 1, double Beside = 0);

    /// <summary>Whether the light follows the clock (the setting; set by the main window).</summary>
    public static Func<bool> FollowsDay { get; set; } = () => true;
    /// <summary>Whether the land changes with the seasons, and whether it rains or snows now and then (the settings).</summary>
    public static Func<bool> FollowsSeason { get; set; } = () => true;
    public static Func<bool> HasWeather { get; set; } = () => true;
    public static double? HourNow => FollowsDay() ? DayLight.Now : null;

    readonly SceneLife _life = new();
    double _lifeTop;

    /// <summary>The part at the top where nothing moves (it lies under a glass bar).</summary>
    public double LifeTop { get => _lifeTop; set { if (_lifeTop == value) return; _lifeTop = value; InvalidateArrange(); Later(0); } }

    /// <summary>Only the picture, nothing moves in it (the small screens of the speaker's view).</summary>
    public bool Still { get; init; }

    double _beside;

    /// <summary>The part on the right that lies under something else (the graph of the cross references).</summary>
    public double Beside { get => _beside; set { if (_beside == value) return; _beside = value; Later(0); } }

    Spec? _spec;
    WriteableBitmap? _picture;
    (Spec Spec, PixelSize Size, bool Dark, Color Page, double LifeTop, bool Life)? _shown, _wanted;
    IDisposable? _wait;

    public BookScene()
    {
        IsHitTestVisible = false;
        LogicalChildren.Add(_life); VisualChildren.Add(_life);
        SizeChanged += (_, _) => Later(_picture is null ? 0 : 160);   // while a window is dragged larger the old picture is stretched
        ActualThemeVariantChanged += (_, _) => Later(0);
        ResourcesChanged += (_, _) => Later(0);   // another dark background
        AttachedToVisualTree += (_, _) => Later(0);
        // the light goes on with the day while the page stays open
        var clock = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        clock.Tick += (_, _) => { if (_spec is { Hour: { } hour } spec && HourNow is { } now && now != hour) Show(spec with { Hour = now }); };
        AttachedToVisualTree += (_, _) => clock.Start();
        DetachedFromVisualTree += (_, _) => { clock.Stop(); _wait?.Dispose(); _wait = null; };
    }

    protected override Size MeasureOverride(Size availableSize) { _life.Measure(availableSize); return default; }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // (its places are counted from the top of the picture: moved by the part that is left out, see the Offset given to Life)
        _life.Arrange(new Rect(0, Math.Min(_lifeTop, finalSize.Height), finalSize.Width, Math.Max(0, finalSize.Height - _lifeTop)));
        return finalSize;
    }

    /// <summary>Sets the picture (null: none).</summary>
    public void Show(Spec? spec)
    {
        if (_spec == spec) return;
        _spec = spec;
        if (spec is null) { _picture = null; _shown = _wanted = null; _life.Show(null); InvalidateVisual(); }
        else Later(0);
    }

    void Later(int ms)
    {
        _wait?.Dispose();
        _wait = DispatcherTimer.RunOnce(() => { _ = MakeAsync(); }, TimeSpan.FromMilliseconds(Math.Max(1, ms)), DispatcherPriority.Background);
    }

    async Task MakeAsync()
    {
        if (_spec is not { } spec || TopLevel.GetTopLevel(this) is not { } top || Bounds.Width < 8 || Bounds.Height < 8) return;
        spec = spec with { Beside = _beside };
        // soft shapes: more than two pixels per point cannot be seen, and a wide screen stays below 1.6 million of them
        var scale = Math.Min(2, top.RenderScaling);
        scale = Math.Min(scale, Math.Sqrt(1_600_000 / (Bounds.Width * Bounds.Height)));
        var size = new PixelSize((int)Math.Ceiling(Bounds.Width * scale), (int)Math.Ceiling(Bounds.Height * scale));
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var page = this.TryFindResource(spec.Card ? "BsSurface" : "BsBackground", ActualThemeVariant, out var r) && r is ISolidColorBrush b ? b.Color : dark ? Colors.Black : Colors.White;
        var lifeTop = _lifeTop; var area = Bounds.Size;
        var want = (spec, size, dark, page, lifeTop, !Still && SceneLife.Enabled());
        if (_shown == want) { _wanted = null; return; }   // (back at this one while the next was still being drawn: that one is not wanted any more)
        if (_wanted == want) return;
        _wanted = want;
        try
        {
            var (pixels, motion) = await Task.Run(() => (ScenePainter.Paint(spec, size.Width, size.Height, scale, dark, page),
                want.Item6 ? ScenePainter.Life(spec, (float)area.Width, (float)area.Height, (float)lifeTop, dark, page) : null));
            if (_wanted != want) { if (motion is not null) foreach (var c in motion.Clouds) c.Picture.Dispose(); return; }   // the next chapter was faster
            var bmp = ToBitmap(pixels, size);
            // (the old one goes when no frame can still draw it; left to the garbage collector it would hold its megabytes for a long time)
            if (_picture is { } old) DispatcherTimer.RunOnce(old.Dispose, TimeSpan.FromSeconds(2));
            _picture = bmp; _shown = want;
            _life.Show(motion);
            InvalidateVisual();
            _grow?.Invoke(); _grow = null;
        }
        catch (Exception ex) { ErrorLog.Write(ex); }   // a decoration: the page is complete without it
        finally { if (_wanted == want) _wanted = null; }
    }

    Action? _grow;

    /// <summary>
    /// The landscape opens out of a smaller card (<paramref name="from"/>, in points of this control) to its full size, as soon as its picture is
    /// there. Only what is seen of it grows, the picture itself stays as it is.
    /// </summary>
    public void GrowFrom(Rect from, double radius)
    {
        if (!Motion.Enabled()) return;
        Clip = new RectangleGeometry(default);
        var started = false;
        void Start()
        {
            if (started) return;
            started = true;
            Motion.Run(this, 460, t => Clip = t >= 1 ? null : Motion.Between(from, new Rect(Bounds.Size), radius, 0, t));
        }
        _grow = Start;
        DispatcherTimer.RunOnce(Start, TimeSpan.FromMilliseconds(500));   // whatever happens, it does not stay hidden
    }

    internal static WriteableBitmap ToBitmap(byte[] pixels, PixelSize size)
    {
        var bmp = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bmp.Lock();
        for (var y = 0; y < size.Height; y++) System.Runtime.InteropServices.Marshal.Copy(pixels, y * size.Width * 4, fb.Address + y * fb.RowBytes, size.Width * 4);
        return bmp;
    }

    /// <summary>The landscape as a finished picture of that many pixels (for a picture to share); waits until it is drawn.</summary>
    public static Bitmap Picture(Spec spec, PixelSize size, double scale, bool dark, Color page) =>
        ToBitmap(ScenePainter.Paint(spec, size.Width, size.Height, scale, dark, page), size);

    public override void Render(DrawingContext context)
    {
        if (_picture is { } p) context.DrawImage(p, new Rect(p.Size), new Rect(Bounds.Size));
    }
}

/// <summary>Draws the landscapes of <see cref="BookScene"/> pixel by pixel (sky, light, hills in the haze, what stands on them).</summary>
static class ScenePainter
{
    readonly record struct Rgb(float R, float G, float B)
    {
        public static Rgb Of(Color c) => new(c.R, c.G, c.B);
        public Rgb To(Rgb o, float t) => new(R + (o.R - R) * t, G + (o.G - G) * t, B + (o.B - B) * t);
    }

    /// <summary>A layer of land: its skyline (y per column, in points) and its color at the ridge and further down.</summary>
    sealed record Layer(float[] Top, Rgb Ridge, Rgb Foot);

    internal static float Hash(int i, int seed)
    {
        var h = (uint)(i * 374761393 + seed * 668265263);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
    }

    internal static float Smooth(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Soft noise along a line, 0..1.</summary>
    static float Noise(float x, int seed, int octaves = 4)
    {
        float sum = 0, amp = 0.5f, all = 0;
        for (var o = 0; o < octaves; o++)
        {
            var i = (int)MathF.Floor(x); var f = Smooth(x - i);
            sum += amp * (Hash(i, seed + o) + (Hash(i + 1, seed + o) - Hash(i, seed + o)) * f);
            all += amp; amp *= 0.5f; x *= 2.03f;
        }
        return sum / all;
    }

    /// <summary>The width in which the light and the things have their places.</summary>
    static float Free(BookScene.Spec spec, float W) => MathF.Max(W * 0.4f, W - (float)spec.Beside);

    public static byte[] Paint(BookScene.Spec spec, int w, int h, double scale, bool dark, Color pageColor)
    {
        var px = new byte[w * h * 4];
        var W = (float)(w / scale); var H = (float)(h / scale); var s = (float)scale;
        var page = Rgb.Of(pageColor); var tint = Rgb.Of(spec.Tint);
        var glowColor = tint.To(dark ? new Rgb(255, 236, 205) : new Rgb(255, 219, 150), dark ? 0.55f : 0.88f);
        var day = spec.Hour is { } hour ? DayLight.At(hour) : (DayLight?)null;
        var moon = spec.Hour is { } mh ? DayLight.IsMoon(mh) : dark;
        // clouds before the light: it only just comes through
        var wet = spec.Weather != Weather.None;
        var veil = wet ? 0.34f : 1f;
        if (day is { } g) glowColor = glowColor.To(Rgb.Of(g.Glow), (float)g.GlowMix * (dark ? 0.8f : 0.9f));
        var water = spec.Kind is BookCategory.Gospels or BookCategory.Acts or BookCategory.Poetry;
        var horizon = H * (spec.Card ? 0.74f : 0.66f);
        var free = Free(spec, W);
        var k = H / 300f * (float)spec.Size;   // the size of things grows with the picture

        // the light: rises on the left with the first chapter, stands high in the middle, sets on the right with the last
        var way = (float)Math.Clamp(spec.Progress, 0, 1);
        var high = MathF.Sin(MathF.PI * (0.12f + 0.76f * way));
        var narrow = W < 520;   // on a phone the title and the chips take the left and the middle: the light stays above them on the right
        var sunX = free * (narrow ? 0.68f + 0.22f * way : 0.5f + 0.4f * way);
        var sunY = horizon - (narrow ? spec.Card ? 118 + 16 * high : 88 + 24 * high : 34 + 62 * high) * k;
        // low in the morning and the evening, high at noon (on a phone not as low: there the chips of the head stand)
        if (day is { } dh) sunY = horizon - (horizon - sunY) * (float)(narrow ? 0.72 + 0.28 * dh.Height : 0.30 + 0.70 * dh.Height);
        // "the city had no need of the sun": its light stands in the middle of the city itself (Revelation 21:23)
        if (spec.Kind == BookCategory.Revelation) { sunX = free * 0.72f; sunY = horizon - (narrow ? 84 : 78 + 14 * way) * k; }
        if (spec.Low)
        {
            sunY = horizon - 42 * k;
            if (spec.Kind == BookCategory.Law) sunX = free * 0.16f;   // beside the mountain, not behind it
        }
        var sunR = (dark ? 13f : 17f) * k;

        var skyLow = page.To(tint, dark ? 0.42f : 0.34f);
        var skyHigh = page;
        var landTint = tint;
        if (day is { } sky1)
        {
            skyLow = page.To(tint.To(Rgb.Of(sky1.Low), (float)sky1.LowMix), dark ? 0.44f : 0.36f + 0.16f * (float)sky1.Land);
            skyHigh = page.To(Rgb.Of(sky1.High), (float)sky1.HighMix * (dark ? 0.75f : 0.9f));
            if (!dark) landTint = tint.To(new Rgb(38, 49, 94), (float)sky1.Land * 0.8f);
        }
        if (wet)
        {
            var cloud = dark ? new Rgb(92, 104, 126) : new Rgb(120, 134, 156);
            var night = day is { } dn ? (float)dn.Land : dark ? 0.55f : 0;
            skyHigh = skyHigh.To(cloud, (dark ? 0.30f : 0.42f) * (1 - 0.5f * night)); skyLow = skyLow.To(cloud, (dark ? 0.34f : 0.40f) * (1 - 0.5f * night));
        }
        var layers = Land(spec, W, w, s, horizon, k, page, landTint, dark);
        // snow lies on the land: thick on the ridges, thinner further down; all winter only where it does stay, elsewhere while it snows
        var white = Math.Max((spec.Season?.Winter ?? 0) * SceneWeather.ClimateOf(spec.Kind).Lying, spec.Weather == Weather.Snow ? 0.75f : 0);
        var snow = dark ? new Rgb(176, 192, 220) : new Rgb(252, 253, 255);
        if (dark && day is { } dsn) snow = snow.To(Rgb.Of(dsn.High), 0.35f * (float)dsn.Land);
        if (!dark && day is { } lsn) snow = snow.To(Rgb.Of(lsn.High), 0.55f * (float)lsn.Land);
        var shapes = Things(spec, W, horizon, k);
        var near = page.To(landTint, dark ? 0.10f : 0.62f);
        if (dark) near = near.To(new Rgb(0, 0, 0), 0.35f);
        var starLight = (day is { } st ? (float)st.Stars : dark ? 1 : 0) * (wet ? 0.12f : 1);
        var stars = starLight > 0.02f ? Stars(W, horizon, spec.Seed, spec.Kind) : [];
        var crescent = moon && spec.Hour is not null && spec.Kind != BookCategory.Revelation;
        // where something stands at all (asked for every pixel, the shapes would cost most of the picture)
        var thingsTop = horizon - 104 * k; var thingsBottom = horizon + 24 * k; var thingsLeft = free * 0.66f - 186 * k;
        var starRows = stars.ToLookup(a => (int)(a.Y * s) / 4);

        Parallel.For(0, h, row =>
        {
            var y = (row + 0.5f) / s;
            var t = Math.Clamp(y / horizon, 0, 1);
            var sky = skyHigh.To(skyLow, t * t * (0.35f + 0.65f * t));
            var rng = (uint)(row * 7919 + 13);
            // runs out at the top and the bottom (a card is filled)
            var fadeY = spec.Card ? 1 : Smooth(y / (H * 0.32f)) * (1 - Smooth((y - H * 0.62f) / (H * 0.38f)));
            for (var col = 0; col < w; col++)
            {
                var x = (col + 0.5f) / s;
                var c = sky;
                var dx = x - sunX; var dy = y - sunY;
                var d = MathF.Sqrt(dx * dx + dy * dy);
                // the light: a wide glow in the haze, a close one around the disc
                var glow = 0.55f * MathF.Exp(-d / (92 * k)) + 0.22f * MathF.Exp(-(dy * dy) / (2300 * k * k)) * MathF.Exp(-MathF.Abs(dx) / (260 * k));
                if (spec.Kind is BookCategory.Revelation or BookCategory.MajorProphets)
                {
                    // rays of light
                    var a = MathF.Atan2(dy, dx);
                    glow += (dark ? 0.20f : 0.26f) * Smooth(Noise(a * 7 + 40, spec.Seed + 5, 2) * 2.4f - 0.9f) * MathF.Exp(-d / (230 * k));
                }
                c = c.To(glowColor, Math.Clamp(glow * veil, 0, 0.9f));
                var disc = Math.Clamp((sunR - d) * s + 0.5f, 0, 1) * 0.96f * (wet ? 0.30f : 1);
                if (crescent && disc > 0)
                {
                    // the crescent of the moon; its dark side only just shows
                    var mx = dx + 0.42f * sunR; var my = dy + 0.16f * sunR;
                    disc *= 0.10f + 0.90f * Math.Clamp((MathF.Sqrt(mx * mx + my * my) - 0.94f * sunR) * s * 0.7f + 0.5f, 0, 1);
                }
                c = c.To(dark ? new Rgb(255, 250, 238) : new Rgb(255, 250, 235), disc);

                var land = false;
                void Stand()
                {
                    if (y < thingsTop || y > thingsBottom || x < thingsLeft) return;
                    foreach (var shape in shapes)
                    {
                        var cover = shape(x, y, s);
                        if (cover > 0) { c = c.To(near, cover); land = true; }
                    }
                }
                for (var i = 0; i < layers.Length; i++)
                {
                    var l = layers[i];
                    if (!water && i == layers.Length - 1) Stand();   // behind the nearest hill, which hides their feet
                    var cover = Math.Clamp((y - l.Top[col]) * s + 0.5f, 0, 1);
                    if (cover <= 0) continue;
                    land = true;
                    var body = l.Ridge.To(l.Foot, Smooth((y - horizon + 90 * k) / (150 * k)));
                    if (white > 0.01f)
                    {
                        // fields lie under it entirely, on a steep mountain the rock comes through in soft patches
                        var below = y - l.Top[col]; var steep = spec.Kind is BookCategory.Law or BookCategory.MajorProphets && i < layers.Length - 1;
                        var lies = steep ? 0.42f + 0.58f * (1 - Smooth((below - (4 + 46 * Noise(x / (24 * k) + 9 * i, spec.Seed + 61 + i, 3)) * k) / (34 * k))) : 1 - 0.34f * Smooth(below / (85 * k));
                        if (spec.Kind == BookCategory.Law && i == layers.Length - 1) lies *= 0.35f;   // on Sinai it is the peaks that turn white, hardly the plain
                        body = body.To(snow, white * (dark ? 0.60f : 0.70f + 0.20f * i / Math.Max(1, layers.Length - 1)) * lies);
                    }
                    body = body.To(glowColor, veil * 0.30f * MathF.Exp(-d / (110 * k)));   // the light spills over the ridge
                    c = c.To(body, cover);
                }
                if (water && y > horizon)
                {
                    // the lake: the sky again, darker, and the light on it as a path of broken lines
                    land = true;
                    var depth = (y - horizon) / (H - horizon);
                    var lake = page.To(tint, (dark ? 0.26f : 0.36f) * (1 - 0.6f * depth));
                    var width = (16 + 70 * depth) * k;
                    var line = MathF.Sqrt(depth) * 40; var li = (int)line;
                    float Wave(int i) => Noise(x / ((13 + 16 * depth) * k) + 100, spec.Seed + 31 + i * 17, 2);
                    var ripple = Wave(li) + (Wave(li + 1) - Wave(li)) * Smooth(line - li);
                    var path = MathF.Exp(-(dx * dx) / (2 * width * width)) * Smooth(ripple * 3f - 0.85f);
                    if (wet) lake = lake.To(skyLow, 0.35f);
                    lake = lake.To(glowColor, 0.75f * veil * path + 0.05f * Smooth(ripple * 4 - 2.4f));
                    c = c.To(lake, Math.Clamp((y - horizon) * s, 0, 1));
                }
                if (water) Stand();
                if (!land && stars.Length > 0)
                    for (var band = row / 4 - 1; band <= row / 4 + 1; band++)
                        foreach (var star in starRows[band])
                        {
                            var q = MathF.Sqrt((x - star.X) * (x - star.X) + (y - star.Y) * (y - star.Y));
                            if (q < star.R + 1) c = c.To(new Rgb(255, 250, 240), Math.Clamp((star.R - q) * s + 0.5f, 0, 1) * star.Light * starLight * (1 - Math.Clamp(glow * 1.6f, 0, 1)));
                        }

                // quieter on the left, where the title stands
                var fade = fadeY * (spec.Card ? 1 : 0.55f + 0.45f * Smooth((x / W - 0.08f) / 0.42f));
                // a grain of about one shade, so that the soft runs show no steps
                rng = rng * 1664525 + 1013904223; var n = ((rng >> 8) & 0xFFFF) / 65535f + ((rng >> 16) & 0xFFFF) / 65535f - 1;
                var p = (row * w + col) * 4;
                var alpha = MathF.Round(fade * 255);
                px[p] = Put(c.B, fade, n, alpha); px[p + 1] = Put(c.G, fade, n, alpha); px[p + 2] = Put(c.R, fade, n, alpha); px[p + 3] = (byte)alpha;
            }
        });
        return px;
    }

    /// <summary>
    /// What may move over the picture of <see cref="Paint"/> at that size, below <paramref name="top"/>: its places are counted from there.
    /// </summary>
    public static SceneMotion Life(BookScene.Spec spec, float W, float H, float top, bool dark, Color pageColor)
    {
        var page = Rgb.Of(pageColor); var tint = Rgb.Of(spec.Tint);
        var horizon = H * (spec.Card ? 0.74f : 0.66f); var k = H / 300f * (float)spec.Size;
        var day = spec.Hour is { } hour ? DayLight.At(hour) : (DayLight?)null;
        var wet = spec.Weather != Weather.None;
        var starLight = (day is { } d0 ? (float)d0.Stars : dark ? 1 : 0) * (wet ? 0.12f : 1);
        float Fade(float x, float y) => spec.Card ? 1 : Smooth(y / (H * 0.32f)) * (1 - Smooth((y - H * 0.62f) / (H * 0.38f))) * (0.55f + 0.45f * Smooth((x / W - 0.08f) / 0.42f));

        var columns = Math.Max(1, (int)W);
        var land = Land(spec, W, columns, 1, horizon, k, page, tint, dark);
        var shapes = Things(spec, W, horizon, k);
        bool InSky(float x, float y) => land.All(l => y < l.Top[Math.Clamp((int)x, 0, columns - 1)] - 3) && shapes.All(f => f(x, y, 1) <= 0);

        // the brightest of the stars that are really seen
        var stars = starLight < 0.15f ? [] : Stars(W, horizon, spec.Seed, spec.Kind).Select((s, i) => (s, i)).Where(a => a.s.Y > top + 4 && InSky(a.s.X, a.s.Y))
            .OrderByDescending(a => a.s.R * a.s.Light).Take(Math.Clamp((int)(W / 45), 8, 26))
            .Select(a => new SceneMotion.Spot(a.s.X, a.s.Y - top, a.s.R + 0.25f, Math.Min(1, 0.4f + a.s.Light) * starLight * Fade(a.s.X, a.s.Y), Hash(a.i, spec.Seed + 910))).ToArray();

        var glints = new List<SceneMotion.Spot>();
        if (spec.Kind is BookCategory.Gospels or BookCategory.Acts or BookCategory.Poetry)
        {
            var way = (float)Math.Clamp(spec.Progress, 0, 1);
            var sunX = Free(spec, W) * (W < 520 ? 0.68f + 0.22f * way : 0.5f + 0.4f * way);
            for (var i = 0; i < 40; i++)
            {
                var depth = 0.04f + 0.8f * Hash(i, spec.Seed + 921); var y = horizon + depth * (H - horizon);
                // most of them on the path of the light, some beside it
                var x = i % 4 == 0 ? Hash(i, spec.Seed + 922) * W : sunX + (Hash(i, spec.Seed + 922) - 0.5f) * 2.4f * (16 + 70 * depth) * k;
                if (x < 0 || x > W || y < top + 2 || shapes.Any(f => f(x, y, 1) > 0)) continue;
                glints.Add(new(x, y - top, (3 + 7 * depth) * k, (i % 4 == 0 ? 0.35f : 0.8f) * (wet ? 0.35f : 1) * Fade(x, y), Hash(i, spec.Seed + 923)));
            }
        }

        // clouds: near white by day, in the light of the sky at the other hours
        var cloudTint = new Rgb(255, 255, 255).To(day is { } d1 ? Rgb.Of(d1.Glow) : tint, 0.35f).To(day is { Land: > 0 } d2 ? Rgb.Of(d2.High) : page, day is { } d3 ? 0.55f * (float)Math.Min(1, d3.Land * 1.4) : 0.2f);
        if (wet) cloudTint = cloudTint.To(dark ? new Rgb(120, 132, 156) : new Rgb(150, 162, 182), 0.6f);
        var clouds = Enumerable.Range(0, W < 520 ? 3 : 4).Select(i =>
        {
            var width = (150 + 110 * Hash(i, spec.Seed + 931)) * k; var height = width * 0.30f;
            var y = Math.Max(top + 2, horizon * (0.16f + 0.30f * Hash(i, spec.Seed + 932)));
            var light = (dark ? wet ? 0.5f : 0.26f : 0.80f) * (spec.Card ? 1 : Smooth((y + height * 0.5f) / (H * 0.32f)));
            return new SceneMotion.Cloud(CloudPicture(spec.Seed + i * 7, cloudTint), W * ((i + 0.6f * Hash(i, spec.Seed + 933)) / 4), y - top, width, height, 3.0f + 3.5f * Hash(i, spec.Seed + 934), light);
        }).ToArray();
        return new(stars, [.. glints], clouds, dark || starLight > 0.3f ? Color.FromRgb(255, 250, 238) : Color.FromRgb(255, 252, 240)) { Fall = Falling(spec, W, H, top, horizon, k, dark, day, Fade) };
    }

    /// <summary>What falls or floats through the picture: rain or snow, else a few petals in spring, fireflies on a summer night, leaves in autumn.</summary>
    static SceneMotion.Falling? Falling(BookScene.Spec spec, float W, float H, float top, float horizon, float k, bool dark, DayLight? day, Func<float, float, float> fade)
    {
        var size = Math.Clamp(k, 0.8f, 2.4f);
        var night = day is { } d ? (float)d.Land / 0.55f : dark ? 1 : 0;
        SceneMotion.Bit[] Bits(int count, int salt) => [.. Enumerable.Range(0, count).Select(i => new SceneMotion.Bit(Hash(i, spec.Seed + salt), Hash(i, spec.Seed + salt + 1), Hash(i, spec.Seed + salt + 2), Hash(i, spec.Seed + salt + 3)))];
        float Seen(float x, float y) => fade(x, y + top);
        var area = W * (H - top) / (size * size);
        if (spec.Weather == Weather.Rain)
            return new(SceneMotion.FallKind.Rain, Bits((int)Math.Clamp(area / 1500, 30, 190), 941), size, dark || night > 0.5f ? [Color.FromRgb(196, 212, 238)] : [Color.FromRgb(74, 92, 124)], dark ? 0.42f : 0.40f, Seen);
        if (spec.Weather == Weather.Snow)
            return new(SceneMotion.FallKind.Snow, Bits((int)Math.Clamp(area / 1700, 26, 170), 945), size, [Color.FromRgb(255, 255, 255)], dark ? 0.72f : 0.95f, Seen);
        if (spec.Season is not { } season || spec.Kind == BookCategory.Revelation) return null;
        var few = (int)Math.Clamp(W / 130, 4, 11);
        if (season.Spring > 0.5f) return new(SceneMotion.FallKind.Petals, Bits(few, 951), size, [Color.FromRgb(246, 190, 205), Color.FromRgb(252, 224, 230)], dark ? 0.5f : 0.9f, Seen);
        if (season.Autumn > 0.5f) return new(SceneMotion.FallKind.Leaves, Bits(few, 955), size, [Color.FromRgb(201, 104, 44), Color.FromRgb(222, 158, 62), Color.FromRgb(158, 74, 44)], dark ? 0.7f : 0.85f, Seen);
        if (season.Summer > 0.5f && night > 0.5f) return new(SceneMotion.FallKind.Fireflies, Bits(few + 3, 959), size, [Color.FromRgb(236, 240, 140)], 0.9f, Seen) { Ground = horizon - top };
        return null;
    }

    /// <summary>One soft, long cloud.</summary>
    static Bitmap CloudPicture(int seed, Rgb color)
    {
        const int w = 260, h = 78;
        var px = new byte[w * h * 4];
        for (var row = 0; row < h; row++)
            for (var col = 0; col < w; col++)
            {
                var u = (col + 0.5f) / w * 2 - 1; var v = (row + 0.5f) / h;
                // a flat foot and a billowing top
                var top = 0.62f - (0.52f * (1 - u * u)) * (0.45f + 0.55f * Noise(col / 26f + 50, seed, 3));
                var body = Smooth((v - top) / 0.34f) * (1 - Smooth((v - 0.66f) / 0.30f)) * Smooth((1 - MathF.Abs(u)) * 2.6f);
                var grain = 0.55f + 0.45f * Noise(col / 17f + row / 9f + 90, seed + 9, 3);
                var a = Math.Clamp(body * grain, 0, 1); var p = (row * w + col) * 4;
                px[p] = (byte)(color.B * a); px[p + 1] = (byte)(color.G * a); px[p + 2] = (byte)(color.R * a); px[p + 3] = (byte)(255 * a);
            }
        return BookScene.ToBitmap(px, new PixelSize(w, h));
    }

    static byte Put(float v, float a, float noise, float max) => (byte)Math.Clamp(MathF.Round(v * a + noise), 0, max);

    static (float X, float Y, float R, float Light)[] Stars(float W, float horizon, int seed, BookCategory kind)
    {
        var count = (int)(W * horizon / (kind is BookCategory.MajorProphets or BookCategory.Law ? 1100 : 2000));
        return Enumerable.Range(0, count).Select(i =>
        {
            var big = Hash(i, seed + 903);
            return (Hash(i, seed + 900) * W, Hash(i, seed + 901) * horizon * 0.9f, 0.45f + 0.75f * big * big * big, 0.25f + 0.65f * Hash(i, seed + 902));
        }).ToArray();
    }

    /// <summary>The hills, from the far ones in the haze to the near ones.</summary>
    static Layer[] Land(BookScene.Spec spec, float W, int w, float s, float horizon, float k, Rgb page, Rgb tint, bool dark)
    {
        // (how high, how wide a hill is, how fine its ridge)
        (float Height, float Wide, int Fine)[] plan = spec.Kind switch
        {
            BookCategory.Law => [(64, 210, 5), (44, 150, 5), (22, 120, 4)],
            BookCategory.History => [(52, 230, 4), (34, 190, 3), (20, 260, 2)],
            BookCategory.Poetry => [(46, 200, 4), (24, 150, 4)],
            BookCategory.MajorProphets => [(74, 170, 5), (48, 130, 5), (24, 150, 4)],
            BookCategory.MinorProphets => [(40, 330, 1), (30, 260, 1), (18, 380, 1)],
            BookCategory.Gospels => [(50, 260, 3), (26, 190, 3)],
            BookCategory.Acts => [(26, 280, 3)],
            BookCategory.Paul => [(56, 240, 4), (30, 230, 2), (14, 300, 2)],
            BookCategory.Revelation => [(44, 280, 3), (22, 300, 2)],
            _ => [(52, 240, 3), (36, 200, 2), (20, 260, 2)],
        };
        // the season on the land: fresh green, ripe gold, copper, the pale blue of the cold; the color of the book stays the ground of it
        if (spec.Season is { } season && spec.Kind != BookCategory.Revelation)
            tint = tint.To(new Rgb(112, 172, 96), 0.62f * season.Spring).To(new Rgb(214, 176, 84), 0.55f * season.Summer).To(new Rgb(190, 96, 44), 0.72f * season.Autumn).To(new Rgb(150, 172, 204), 0.42f * season.Winter);
        var layers = new Layer[plan.Length];
        for (var i = 0; i < plan.Length; i++)
        {
            var (height, wide, fine) = plan[i];
            var top = new float[w];
            for (var col = 0; col < w; col++)
            {
                var x = (col + 0.5f) / s;
                var y = (Noise(x / (wide * k) + 11 * i, spec.Seed + 100 * i, fine) - 0.18f) * height * 1.35f * k;
                // Mount Sinai: one mountain that stands above the others
                if (spec.Kind == BookCategory.Law && i == 1)
                {
                    // (a broad massif with a shoulder on either side; one straight slope looked like a pyramid)
                    float Peak(float at, float half, float high) { var m = MathF.Abs(x - Free(spec, W) * 0.74f - at * k) / (half * k); return m >= 1 ? 0 : high * k * MathF.Pow(0.5f + 0.5f * MathF.Cos(MathF.PI * m), 0.8f); }
                    var rock = MathF.Abs(Noise(x / (46 * k), spec.Seed + 77, 5) - 0.5f) * 2;
                    var massif = MathF.Max(Peak(0, 150, 122), MathF.Max(Peak(-88, 110, 74), Peak(96, 130, 88)));
                    y = MathF.Max(y, massif * (1.08f - 0.42f * rock));
                }
                top[col] = horizon - Math.Max(0, y) + (i == plan.Length - 1 && plan.Length > 2 ? 6 * k : 0);
            }
            var near = plan.Length == 1 ? 0.5f : (float)i / (plan.Length - 1);
            // haze: far hills melt into the sky, near ones are deeper
            var more = spec.Season is null ? 0 : 0.08f;   // a little stronger, so that the season is seen
            var ridge = dark ? page.To(tint, 0.36f - 0.22f * near + more) : page.To(tint, 0.30f + 0.24f * near + more);
            var foot = dark ? page.To(tint, 0.24f - 0.18f * near) : page.To(tint, 0.18f + 0.12f * near);
            layers[i] = new Layer(top, ridge, foot);
        }
        return layers;
    }

    delegate float Shape(float x, float y, float scale);

    /// <summary>What stands in the landscape, as dark shapes against the light.</summary>
    static Shape[] Things(BookScene.Spec spec, float W, float horizon, float k)
    {
        static float Edge(float inside, float s) => Math.Clamp(inside * s + 0.5f, 0, 1);
        static float Box(float x, float y, float l, float t, float r, float b) => MathF.Min(MathF.Min(x - l, r - x), MathF.Min(y - t, b - y));
        var free = Free(spec, W);
        var at = free * 0.72f;
        switch (spec.Kind)
        {
            case BookCategory.History:   // a walled city with its towers
            {
                var ground = horizon + 4 * k;
                (float X, float Wide, float High)[] towers = [(-120, 18, 42), (-62, 14, 34), (-22, 22, 62), (26, 22, 62), (72, 14, 36), (124, 20, 46)];
                float Battlement(float x) => MathF.Abs(x / (4.2f * k)) % 2 < 1 ? 3.4f * k : 0;
                return
                [
                    (x, y, s) => MathF.Max(0, Edge(Box(x, y, at - 120 * k, ground - 24 * k - Battlement(x - at), at + 124 * k, ground + 60 * k), s)
                                              - Edge(9 * k - MathF.Sqrt((x - at - 2 * k) * (x - at - 2 * k) + MathF.Pow(MathF.Min(0, y - ground + 8 * k), 2)), s) * (y < ground + 3 * k ? 0.75f : 0)),
                    (x, y, s) =>
                    {
                        var best = -99f;
                        foreach (var (tx, wide, high) in towers)
                            best = MathF.Max(best, Box(x, y, at + (tx - wide / 2) * k, ground - high * k - Battlement(x - at - tx * k), at + (tx + wide / 2) * k, ground + 60 * k));
                        return Edge(best, s);
                    },
                ];
            }
            case BookCategory.Paul:   // the arches of a Roman aqueduct
            {
                var top = horizon - 40 * k; var step = 30 * k; var left = at - 6 * step; var right = W + step;
                return
                [
                    (x, y, s) =>
                    {
                        var body = Box(x, y, left, top, right, horizon + 40 * k);
                        if (body < -1) return 0;
                        var cell = ((x - left) % step + step) % step - step / 2;
                        var springs = top + 19 * k;   // where the round of the arch begins
                        var hole = y < springs ? 10.5f * k - MathF.Sqrt(cell * cell + (y - springs) * (y - springs)) : 10.5f * k - MathF.Abs(cell);
                        return Edge(MathF.Min(body, -hole), s);
                    },
                ];
            }
            case BookCategory.Acts:   // the ship on its way to Rome
            case BookCategory.Gospels:   // a fishing boat on the lake
            {
                var big = spec.Kind == BookCategory.Acts ? 1.55f : 0.8f;
                var bx = free * (spec.Kind == BookCategory.Acts ? 0.66f : 0.84f); var by = horizon + (spec.Kind == BookCategory.Acts ? 13 : 15) * k; var u = big * k;
                return
                [
                    (x, y, s) =>   // hull: a bowl cut off at the top, its ends drawn up
                    {
                        var hx = (x - bx) / u; var hy = (y - by) / u;
                        var deck = -7 - 0.0065f * hx * hx; var keel = 6 - 0.0125f * hx * hx;
                        return Edge(MathF.Min(MathF.Min(hy - deck, keel - hy), 33 - MathF.Abs(hx)) * u, s);
                    },
                    (x, y, s) => Edge(Box(x, y, bx - 1.1f * u, by - 62 * u, bx + 1.1f * u, by - 4 * u), s),
                    (x, y, s) =>   // the sail, filled by the wind
                    {
                        var v = (y - (by - 58 * u)) / (44 * u);
                        if (v is < -0.1f or > 1.1f) return 0;
                        var belly = 7 * MathF.Sin(MathF.PI * Math.Clamp(v, 0, 1));
                        return Edge(MathF.Min(MathF.Min(x - (bx - (17 + 5 * v - belly * 0.4f) * u), bx + (17 + 5 * v + belly) * u - x), MathF.Min(v, 1 - v) * 44 * u), s) * 0.93f;
                    },
                ];
            }
            case BookCategory.MinorProphets:   // the watchtower ("I will stand at my watch", Habakkuk 2)
            {
                var ground = horizon - 2 * k;
                return
                [
                    (x, y, s) => { var v = Math.Clamp((ground - y) / (58 * k), 0, 1); return Edge(MathF.Min(MathF.Min(y - (ground - 58 * k), ground + 40 * k - y), (13 - 4 * v) * k - MathF.Abs(x - at)), s); },
                    (x, y, s) => Edge(Box(x, y, at - 13 * k, ground - 64 * k - (MathF.Abs((x - at) / (4 * k)) % 2 < 1 ? 4 * k : 0), at + 13 * k, ground - 55 * k), s),
                ];
            }
            case BookCategory.Revelation:   // the city of light
            {
                var ground = horizon + 4 * k;
                // foursquare, with a high wall and its gates (Revelation 21:12-16): towers that rise in steps to the middle
                // (where from the middle, half its width, how high; both sides alike)
                (float X, float Half, float High)[] towers = [(0, 13, 66), (25, 9, 56), (46, 10, 45), (68, 8, 50), (90, 11, 34), (114, 8, 40), (142, 11, 30)];
                return
                [
                    (x, y, s) =>
                    {
                        var side = MathF.Abs(x - at);
                        var best = MathF.Min(MathF.Min(155 * k - side, y - (ground - 21 * k)), ground + 60 * k - y);
                        foreach (var (tx, half, high) in towers)
                        {
                            var off = MathF.Abs(side - tx * k);
                            best = MathF.Max(best, MathF.Min(half * k - off, y - (ground - high * k)));
                            best = MathF.Max(best, MathF.Min(half * 0.55f * k - off, y - (ground - (high + 7) * k)));   // a smaller storey on top
                        }
                        // the gates stand open
                        foreach (var gate in (ReadOnlySpan<float>)[0, 46, 90])
                        {
                            var off = MathF.Abs(side - gate * k); var arch = ground - 9 * k;
                            var hole = y < arch ? 4.6f * k - MathF.Sqrt(off * off + (y - arch) * (y - arch)) : 4.6f * k - off;
                            best = MathF.Min(best, -hole);
                        }
                        return Edge(best, s);
                    },
                ];
            }
            case BookCategory.General:   // cypresses on the hill
            case BookCategory.Other:
            {
                var trees = Enumerable.Range(0, 7).Select(i => (X: at + (i - 3) * 25 * k + (Hash(i, spec.Seed) - 0.5f) * 14 * k, High: (34 + 34 * Hash(i, spec.Seed + 1)) * k)).ToArray();
                return
                [
                    (x, y, s) =>
                    {
                        var best = -99f;
                        foreach (var (tx, high) in trees)
                        {
                            var foot = horizon + 6 * k; var v = (foot - y) / high;
                            if (v is < -0.4f or > 1.05f) continue;
                            var half = v < 0.08f ? 1.2f * k : high * 0.16f * MathF.Pow(MathF.Max(0, 1 - v), 0.62f) * MathF.Min(1, (v - 0.04f) * 9);
                            best = MathF.Max(best, half - MathF.Abs(x - tx));
                        }
                        return Edge(best, s);
                    },
                ];
            }
            default: return [];
        }
    }
}
