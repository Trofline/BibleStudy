using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace BibleStudy.App;

/// <summary>
/// A generation of the family tree: persons of the same width in centered rows, as many side by side as fit, and the branches that lead to them.
/// The trunk comes in at the top in the middle and runs down behind the persons (or between them, <see cref="Through"/>); before each row the branches leave it.
/// </summary>
public sealed class FamilyBranches : Panel
{
    /// <summary>The trunk goes on below the last row (brothers and sisters: it leads to the chosen person under them) and is golden.</summary>
    public bool Through { get; init; }

    const double Gap = 12;
    double _row, _wide;   // the room between two rows, the width of a person
    int _across = 1;

    readonly Lines _lines;   // the first child, under the persons

    public FamilyBranches() => Children.Add(_lines = new Lines(this));

    public void Add(Control person) => Children.Add(person);

    List<Control> People => [.. Children.Where(c => c != _lines)];

    protected override Size MeasureOverride(Size available)
    {
        var wide = double.IsFinite(available.Width) ? available.Width : 800; var people = People; var n = people.Count;
        var narrow = wide < 600;
        _row = narrow ? 24 : 32;
        // on a phone always two side by side; else as many as fit, spread evenly over the rows (7 become 4 and 3, not 6 and 1)
        var fit = narrow ? 2 : Math.Max(2, (int)((wide + Gap) / (184 + Gap)));
        _wide = narrow ? (wide - Gap) / 2 : 184;
        if (Through) fit -= fit % 2;
        var rows = (int)Math.Ceiling(n / (double)fit);
        _across = rows == 0 ? 1 : (int)Math.Ceiling(n / (double)rows);
        if (Through) _across += _across % 2;   // the trunk needs a free way down the middle
        double height = 0;
        foreach (var c in people) { c.Measure(new Size(_wide, double.PositiveInfinity)); height = Math.Max(height, c.DesiredSize.Height); }
        _lines.Measure(default);
        return new Size(wide, rows * (height + _row) + (Through ? _row : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var people = People; var height = people.Count == 0 ? 0 : people.Max(c => c.DesiredSize.Height);
        for (var i = 0; i < people.Count; i += _across)
        {
            var here = Math.Min(_across, people.Count - i);
            // where the trunk runs on, an odd number stands one more to the left: behind a person it would look as if it led to them
            var x = Through ? final.Width / 2 + Gap / 2 - (here + 1) / 2 * (_wide + Gap) : (final.Width - here * _wide - (here - 1) * Gap) / 2; var y = i / _across * (height + _row) + _row;
            for (var k = 0; k < here; k++) people[i + k].Arrange(new Rect(x + k * (_wide + Gap), y, _wide, height));
        }
        _lines.Arrange(new Rect(final)); _lines.InvalidateVisual();
        return final;
    }

    sealed class Lines : Control
    {
        readonly FamilyBranches of;

        public Lines(FamilyBranches branches) { of = branches; IsHitTestVisible = false; ActualThemeVariantChanged += (_, _) => InvalidateVisual(); }

        public override void Render(DrawingContext context)
        {
            var people = of.People;
            if (people.Count == 0) return;
            var mid = Bounds.Width / 2; var last = people[^1].Bounds; var between = of._row;
            var line = new ImmutablePen(new ImmutableSolidColorBrush(FamilyLook.Color(this, "BsMuted"), 0.5), 1.5, null, PenLineCap.Round);
            context.DrawLine(line, new Point(mid, 0), new Point(mid, Math.Max(0, last.Top - between)));
            foreach (var c in people)
            {
                var to = new Point(c.Bounds.Center.X, c.Bounds.Top); var from = new Point(mid, to.Y - between);
                if (Math.Abs(to.X - mid) < 1) { context.DrawLine(line, from, to); continue; }
                // out of the trunk, along between the rows, down into the person: round corners
                var side = Math.Sign(to.X - mid); var r = Math.Min(between / 2, Math.Abs(to.X - mid) / 2); var y = from.Y + between / 2;
                var g = new StreamGeometry();
                using (var p = g.Open())
                {
                    p.BeginFigure(from, false);
                    p.LineTo(new Point(mid, y - r)); p.QuadraticBezierTo(new Point(mid, y), new Point(mid + side * r, y));
                    p.LineTo(new Point(to.X - side * r, y)); p.QuadraticBezierTo(new Point(to.X, y), new Point(to.X, y + r));
                    p.LineTo(to); p.EndFigure(false);
                }
                context.DrawGeometry(null, line, g);
            }
            if (of.Through) FamilyLook.Thread(this, context, mid, 0, Bounds.Height);
        }
    }
}

/// <summary>A piece of the golden thread between two generations.</summary>
public sealed class FamilyThread : Control
{
    /// <summary>False: a thin grey branch (from the person down to the children).</summary>
    public bool Golden { get; init; } = true;

    public FamilyThread() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        if (Golden) { FamilyLook.Thread(this, context, Bounds.Width / 2, 0, Bounds.Height); return; }
        context.DrawLine(new ImmutablePen(new ImmutableSolidColorBrush(FamilyLook.Color(this, "BsMuted"), 0.5), 1.5), new Point(Bounds.Width / 2, 0), new Point(Bounds.Width / 2, Bounds.Height));
    }
}

/// <summary>The colors of the family tree, the same as in the line from Adam to Jesus: gold for the chosen line, blue for men, rose for women.</summary>
static class FamilyLook
{
    public static bool Dark(Control c) => c.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
    public static Color Gold(Control c) => Avalonia.Media.Color.Parse(Dark(c) ? "#F2C063" : "#C98A1B");
    public static Color Hue(Control c, string gender) => gender switch
    {
        "Female" => Avalonia.Media.Color.Parse(Dark(c) ? "#E79AB4" : "#B4496F"),
        "Male" => Avalonia.Media.Color.Parse(Dark(c) ? "#7FB0F0" : "#2F68B8"),
        _ => Color(c, "BsMuted"),
    };
    public static Color Color(Control c, string key) => c.TryFindResource(key, c.ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color : Colors.Gray;

    public static void Thread(Control c, DrawingContext context, double x, double top, double bottom)
    {
        var gold = Gold(c);
        foreach (var (wide, alpha) in new[] { (9.0, 0.12), (5.0, 0.22), (2.4, 1.0) })
            context.DrawLine(new ImmutablePen(new ImmutableSolidColorBrush(gold, alpha), wide), new Point(x, top), new Point(x, bottom));
    }
}
