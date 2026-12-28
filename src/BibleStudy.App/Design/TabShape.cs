using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The ground of a tab in the tab strip. The open tab stands on the page below: rounded at the top, its feet flow out into the line under the
/// strip, a line in the accent color at its top. The others are lower and stand behind it. Nothing in the reading toolbar has this shape, so
/// tabs and tools are told apart at first sight (testers took the tabs for one more row of tools).
/// </summary>
public sealed class TabShape : Control
{
    /// <summary>How far the feet of the open tab reach out to both sides.</summary>
    const double Foot = 8;
    const double Round = 9;

    public static readonly StyledProperty<bool> OpenProperty = AvaloniaProperty.Register<TabShape, bool>(nameof(Open));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<TabShape, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<TabShape, IBrush?>(nameof(Line));
    public static readonly StyledProperty<IBrush?> AccentProperty = AvaloniaProperty.Register<TabShape, IBrush?>(nameof(Accent));

    static TabShape() => AffectsRender<TabShape>(OpenProperty, FillProperty, LineProperty, AccentProperty);

    public bool Open { get => GetValue(OpenProperty); set => SetValue(OpenProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public IBrush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 2 * Round || h < Round + Foot) return;
        if (!Open)
        {
            // ends on the line under the strip
            context.DrawRectangle(Fill, null, new RoundedRect(new Rect(0, 0, w, h - 1), Round, Round, 0, 0));
            return;
        }
        context.DrawGeometry(Fill, null, Outline(w, h, 0, closed: true));
        if (Line is { } line) context.DrawGeometry(null, new Pen(line, 1), Outline(w, h, 0.5, closed: false));
        if (Accent is { } accent)
            context.DrawLine(new Pen(accent, 2.5, lineCap: PenLineCap.Round), new Point(Round + 5, 1.75), new Point(w - Round - 5, 1.75));
    }

    static StreamGeometry Outline(double w, double h, double inset, bool closed)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        double left = inset, right = w - inset, top = inset, bottom = h - inset;
        var round = new Size(Round, Round); var foot = new Size(Foot, Foot);
        c.BeginFigure(new Point(left - Foot, bottom), closed);
        c.ArcTo(new Point(left, bottom - Foot), foot, 0, false, SweepDirection.CounterClockwise);
        c.LineTo(new Point(left, top + Round));
        c.ArcTo(new Point(left + Round, top), round, 0, false, SweepDirection.Clockwise);
        c.LineTo(new Point(right - Round, top));
        c.ArcTo(new Point(right, top + Round), round, 0, false, SweepDirection.Clockwise);
        c.LineTo(new Point(right, bottom - Foot));
        c.ArcTo(new Point(right + Foot, bottom), foot, 0, false, SweepDirection.CounterClockwise);
        c.EndFigure(closed);
        return g;
    }
}
