using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>A few sparks of light that rise once and go out (a book is read to its end); afterwards nothing is drawn any more.</summary>
sealed class Sparks : Control
{
    const double Length = 3.2;   // seconds until the last one is out
    const int Count = 34;

    readonly record struct Spark(double X, double Start, double Life, double Rise, double Sway, double Size, bool Warm);

    readonly Spark[] _sparks;
    readonly Color _tint;
    TimeSpan? _first;
    double _at;

    public Sparks(Color tint)
    {
        _tint = tint;
        IsHitTestVisible = false;
        var r = new Random(7);
        _sparks = Enumerable.Range(0, Count).Select(_ => new Spark(r.NextDouble(), r.NextDouble() * 1.4, 1 + r.NextDouble() * 0.8, 0.5 + r.NextDouble() * 0.5, (r.NextDouble() - 0.5) * 26, 1 + r.NextDouble() * 1.8, r.NextDouble() < 0.65)).ToArray();
        AttachedToVisualTree += (_, _) => Motion.NextFrame(this, Frame);
    }

    void Frame(TimeSpan now)
    {
        _first ??= now;
        _at = (now - _first.Value).TotalSeconds / Motion.SlowMo;
        InvalidateVisual();
        if (_at < Length && TopLevel.GetTopLevel(this) is not null) Motion.NextFrame(this, Frame);
    }

    public override void Render(DrawingContext context)
    {
        if (_at >= Length) return;
        foreach (var s in _sparks)
        {
            var t = (_at - s.Start) / s.Life;
            if (t is <= 0 or >= 1) continue;
            var x = s.X * Bounds.Width + Motion.A(s.Sway) * Math.Sin(t * 5);
            var y = Bounds.Height * (0.92 - Motion.A(s.Rise) * (1 - (1 - t) * (1 - t)));
            var light = Math.Sin(Math.PI * t);
            var color = s.Warm ? Color.FromRgb(255, 226, 160) : _tint;
            context.DrawEllipse(new SolidColorBrush(color, 0.22 * light), null, new Point(x, y), s.Size * 3, s.Size * 3);
            context.DrawEllipse(new SolidColorBrush(color, 0.95 * light), null, new Point(x, y), s.Size, s.Size);
        }
    }
}
