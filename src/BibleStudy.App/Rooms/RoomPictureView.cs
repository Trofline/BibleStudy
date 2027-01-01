using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using BibleStudy.Core.Rooms;
using SkiaSharp;
using Vector = Avalonia.Vector;

namespace BibleStudy.App;

/// <summary>
/// One picture of a place (<see cref="RoomPicture"/>): painted from the building itself, with the names of what is seen and the measures of the Bible
/// drawn over it in the language of the program. The wheel or two fingers bring it nearer, dragging moves it, a double click shows all of it again.
/// </summary>
public sealed class RoomPictureView : Control
{
    readonly RoomBrush _brush = new();
    Room? _room; RoomPicture? _picture; (string Word, Vector3 At)[] _marks = []; (string Word, Vector3 From, Vector3 To)[] _sizes = [];
    double _zoom = 1; Vector _off; bool _words = true;
    readonly Dictionary<IPointer, Point> _fingers = []; Point _pressed;

    public RoomPictureView() => ClipToBounds = true;

    /// <summary>The names and measures.</summary>
    public bool Words { get => _words; set { _words = value; InvalidateVisual(); } }
    internal double Zoom => _zoom;
    internal RoomPicture? Shown => _picture;

    public void Show(Room? room, RoomInfo? place, RoomPicture? picture)
    {
        (_room, _picture, _zoom, _off) = (room, picture, 1, default); _fingers.Clear();
        _marks = place is null || picture is null ? [] : [.. picture.Marks.Select(m => (RoomPictures.Word(place, m.Word), m.At))];
        _sizes = place is null || picture is null ? [] : [.. picture.Sizes.Select(s => (RoomPictures.Measure(place.Id, s.Cubits), s.From, s.To))];
        InvalidateVisual();
    }

    /// <summary>A picture to save, two pixels to a point.</summary>
    internal static RenderTargetBitmap Paint(Room room, RoomInfo place, RoomPicture picture, bool words)
    {
        var size = new Size(1280, picture.Plan ? Math.Clamp(1280 * picture.High / picture.Wide, 480, 1280) : 800);
        var view = new RoomPictureView { Words = words, Width = size.Width, Height = size.Height }; view._brush.Whole = true; view.Show(room, place, picture); view.Measure(size); view.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap(new PixelSize((int)size.Width * 2, (int)size.Height * 2), new Vector(192, 192)); bitmap.Render(view); return bitmap;
    }

    // ---- nearer and aside -------------------------------------------------------------------------------------------------

    /// <summary>Nearer or farther; what lies under <paramref name="at"/> stays there.</summary>
    internal void Near(double factor, Point at)
    {
        var zoom = Math.Clamp(_zoom * factor, 1, 8); factor = zoom / _zoom; var from = at - new Point(Bounds.Width / 2, Bounds.Height / 2);
        _off = from - (from - _off) * factor; _zoom = zoom; Hold();
    }

    void Hold()
    {
        double x = Bounds.Width / 2 * (_zoom - 1), y = Bounds.Height / 2 * (_zoom - 1);
        _off = new(Math.Clamp(_off.X, -x, x), Math.Clamp(_off.Y, -y, y)); InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { base.OnPointerWheelChanged(e); Near(Math.Pow(1.2, e.Delta.Y), e.GetPosition(this)); e.Handled = true; }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressed = e.GetPosition(this); if (e.ClickCount == 2) { if (_zoom > 1.01) { _zoom = 1; Hold(); } else Near(2.5, _pressed); }
        _fingers[e.Pointer] = _pressed; e.Pointer.Capture(this); e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); if (!_fingers.TryGetValue(e.Pointer, out var from)) return;
        var p = e.GetPosition(this);
        if (_fingers.Count == 2)
        {
            var other = _fingers.First(f => f.Key != e.Pointer).Value; double before = Length(from - other), now = Length(p - other);
            if (before > 8) Near(now / before, other);
        }
        else { _off += p - from; Hold(); }
        _fingers[e.Pointer] = p;
        static double Length(Point d) => Math.Sqrt(d.X * d.X + d.Y * d.Y);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); if (_fingers.Remove(e.Pointer)) { e.Pointer.Capture(null); InvalidateVisual(); } }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); if (_fingers.Remove(e.Pointer)) InvalidateVisual(); }

    // ---- the picture ------------------------------------------------------------------------------------------------------

    /// <summary>The eye for a picture in a frame of this size; a wide plan stands upright in a narrow frame (west is up then).</summary>
    internal static RoomEye EyeOf(RoomPicture p, double width, double height, double zoom = 1, Vector off = default)
    {
        var d = p.At - p.Eye; var far = d.Length(); double wide = p.Wide, high = p.High; float yaw, pitch;
        if (p.Plan) { pitch = -90; yaw = height > width && wide > high * 1.2 ? 270 : 0; if (yaw != 0) (wide, high) = (high, wide); }
        else { yaw = MathF.Atan2(d.X, -d.Z) * 180 / MathF.PI; pitch = MathF.Asin(d.Y / far) * 180 / MathF.PI; }
        return new RoomEye(p.Eye, yaw, pitch, (float)(far * Math.Min(width / wide, height / high) * zoom), new SKPoint((float)(width / 2 + off.X), (float)(height / 2 + off.Y)));
    }

    static readonly ImmutableSolidColorBrush Night = new(Color.Parse("#0E141C"), 0.78), Gold = new(Color.Parse("#FFD27A")), Dark = new(Color.Parse("#1B1510"), 0.85);
    static readonly ImmutablePen Lead = new(new ImmutableSolidColorBrush(Color.Parse("#FFF3D8"), 0.95), 1.3), Under = new(new ImmutableSolidColorBrush(Color.Parse("#0E141C"), 0.55), 3.2), Rule = new(Gold, 1.8), RuleUnder = new(new ImmutableSolidColorBrush(Color.Parse("#0E141C"), 0.7), 4);

    public override void Render(DrawingContext context)
    {
        var all = new Rect(Bounds.Size); context.FillRectangle(Brushes.Transparent, all);
        if (_room is not { } room || _picture is not { } p || all.Width < 10 || all.Height < 10) return;
        var eye = EyeOf(p, all.Width, all.Height, _zoom, _off);
        context.Custom(new RoomGround(all, _brush, new RoomShot(room, eye, 1.3f, -1, p.NoRoof, p.Open ? 1 : 0, _fingers.Count > 0, p.Cuts, p.Plan)));
        if (!_words) return;

        var font = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        FormattedText Text(string text, IBrush brush) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 12, brush);
        Point? On(Vector3 v) => eye.See(v) is { } s ? new Point(s.Point.X, s.Point.Y) : null;
        var room4 = all.Deflate(4); var taken = new List<Rect>();
        if (p.Plan) taken.Add(North(context, all, eye.Yaw, Text));

        // the measures: a line with an end on each side and its number in the middle
        foreach (var (word, from, to) in _sizes)
        {
            if (On(from) is not { } a || On(to) is not { } b) continue;
            var way = b - a; var long_ = Math.Sqrt(way.X * way.X + way.Y * way.Y); if (long_ < 12) continue;
            var side = new Vector(-way.Y / long_ * 5, way.X / long_ * 5);
            foreach (var pen in new[] { RuleUnder, Rule }) { context.DrawLine(pen, a, b); context.DrawLine(pen, a - side, a + side); context.DrawLine(pen, b - side, b + side); }
            var t = Text(word, Gold); double w = t.Width + 14, h = t.Height + 4;
            var box = new[] { 0.5, 0.3, 0.7, 0.15, 0.85 }.Select(k => a + way * k).Select(m => new Rect(m.X - w / 2, m.Y - h / 2, w, h)).FirstOrDefault(r => room4.Contains(r) && !taken.Any(o => o.Intersects(r)));
            if (box == default) continue;
            taken.Add(box); context.DrawRectangle(Dark, null, new RoundedRect(box, h / 2)); context.DrawText(t, new Point(box.X + 7, box.Y + 2));
        }

        // the names: beside their thing where there is room, else farther off with a line to it
        var spots = _marks.Select(m => (m.Word, At: On(m.At))).Where(m => m.At is { } q && all.Contains(q)).Select(m => (m.Word, At: m.At!.Value)).ToList();
        taken.AddRange(spots.Select(s => new Rect(s.At.X - 5, s.At.Y - 5, 10, 10)));
        var labels = new List<(FormattedText Text, Rect Box, Point At)>();
        foreach (var (word, at) in spots)
        {
            var t = Text(word, Brushes.White); double w = t.Width + 14, h = t.Height + 5;
            foreach (var far in new[] { 12.0, 24, 40, 60, 84, 112, 144 })
            {
                Point[] middles = [new(at.X + far + w / 2, at.Y), new(at.X - far - w / 2, at.Y), new(at.X, at.Y - far - h / 2), new(at.X, at.Y + far + h / 2),
                    new(at.X + far * 0.7 + w / 2, at.Y - far * 0.7 - h / 2), new(at.X - far * 0.7 - w / 2, at.Y - far * 0.7 - h / 2), new(at.X + far * 0.7 + w / 2, at.Y + far * 0.7 + h / 2), new(at.X - far * 0.7 - w / 2, at.Y + far * 0.7 + h / 2)];
                var box = middles.Select(m => new Rect(m.X - w / 2, m.Y - h / 2, w, h)).FirstOrDefault(r => room4.Contains(r) && !taken.Any(o => o.Intersects(r)));
                if (box == default) continue;
                taken.Add(box.Inflate(2)); labels.Add((t, box, at)); break;
            }
        }
        foreach (var pen in new[] { Under, Lead }) foreach (var (_, box, at) in labels) context.DrawLine(pen, at, new Point(Math.Clamp(at.X, box.X + 6, box.Right - 6), Math.Clamp(at.Y, box.Y, box.Bottom)));
        foreach (var (_, at) in spots) context.DrawEllipse(Gold, Under, at, 3.5, 3.5);
        foreach (var (t, box, _) in labels) { context.DrawRectangle(Night, null, new RoundedRect(box, box.Height / 2)); context.DrawText(t, new Point(box.X + 7, box.Y + 2.5)); }
    }

    /// <summary>The arrow to the north in a plan.</summary>
    static Rect North(DrawingContext context, Rect all, float yaw, Func<string, IBrush, FormattedText> text)
    {
        var at = new Point(all.Right - 26, all.Y + 26); var way = yaw == 0 ? new Vector(0, -1) : new Vector(1, 0); var side = new Vector(-way.Y, way.X);
        context.DrawEllipse(Night, null, at, 18, 18); var n = text("N", Brushes.White); var foot = at - way * 7; context.DrawText(n, new Point(foot.X - n.Width / 2, foot.Y - n.Height / 2));
        var tip = new StreamGeometry(); using (var g = tip.Open()) { g.BeginFigure(at + way * 14, true); g.LineTo(at + way * 4 + side * 6); g.LineTo(at + way * 4 - side * 6); g.EndFigure(true); }
        context.DrawGeometry(Gold, null, tip); return new Rect(at.X - 20, at.Y - 20, 40, 40);
    }
}
