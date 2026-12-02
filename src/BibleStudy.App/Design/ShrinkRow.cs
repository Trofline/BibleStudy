using Avalonia;
using Avalonia.Controls;

namespace BibleStudy.App;

/// <summary>
/// A row of tabs that never cuts one off: while they fit, each is as wide as it wants; when they do not, the wide ones give up width
/// (their titles end in "…") until all fit, the chosen one keeping a little more. Used by the conversations of the AI panel.
/// </summary>
public sealed class ShrinkRow : Panel
{
    public double Spacing { get; set; } = 2;

    /// <summary>The widths the children get in the current layout.</summary>
    double[] _widths = [];

    protected override Size MeasureOverride(Size available)
    {
        var kids = Children.Where(c => c.IsVisible).ToList();
        var height = 0.0;
        var wants = new double[kids.Count];
        for (var i = 0; i < kids.Count; i++)
        {
            kids[i].Measure(new Size(double.PositiveInfinity, available.Height));
            wants[i] = kids[i].DesiredSize.Width;
        }
        var room = Math.Max(0, available.Width - Spacing * Math.Max(0, kids.Count - 1));
        _widths = Fit(wants, room);
        for (var i = 0; i < kids.Count; i++)
        {
            kids[i].Measure(new Size(_widths[i], available.Height));
            height = Math.Max(height, kids[i].DesiredSize.Height);
        }
        return new Size(_widths.Sum() + Spacing * Math.Max(0, kids.Count - 1), height);
    }

    /// <summary>Water-filling: the narrowest keep their width, the rest share what is left equally.</summary>
    static double[] Fit(double[] wants, double room)
    {
        if (double.IsInfinity(room) || wants.Sum() <= room) return wants;
        var order = Enumerable.Range(0, wants.Length).OrderBy(i => wants[i]).ToList();
        var result = new double[wants.Length];
        var left = room;
        for (var k = 0; k < order.Count; k++)
        {
            var share = left / (order.Count - k);
            var i = order[k];
            result[i] = Math.Min(wants[i], share);
            left -= result[i];
        }
        return result;
    }

    protected override Size ArrangeOverride(Size final)
    {
        var x = 0.0;
        var i = 0;
        foreach (var c in Children.Where(c => c.IsVisible))
        {
            var w = i < _widths.Length ? _widths[i] : c.DesiredSize.Width;
            c.Arrange(new Rect(x, 0, w, final.Height));
            x += w + Spacing;
            i++;
        }
        return final;
    }
}
