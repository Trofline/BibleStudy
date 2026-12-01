using Avalonia.Controls;
using Avalonia.Layout;

namespace BibleStudy.App;

/// <summary>
/// Placeholders while something loads (design system): soft bars in the shape of what will come (a reference, two lines of text), gently
/// breathing (style "skeleton" in Design/Polish.axaml), instead of an empty area or a bare "loading" line.
/// </summary>
public static class Skeleton
{
    /// <summary><paramref name="count"/> rows shaped like a list of verses: a short bar for the reference, one or two lines of text.</summary>
    public static StackPanel Rows(int count = 7)
    {
        var panel = new StackPanel { Spacing = 18, Margin = new(4, 10, 12, 0), IsHitTestVisible = false };
        double[] widths = [0.92, 0.78, 0.86, 0.64, 0.9, 0.72, 0.82, 0.7];
        for (var i = 0; i < count; i++)
        {
            var row = new StackPanel { Spacing = 7 };
            row.Children.Add(Bar(84, 11));
            row.Children.Add(Bar(double.NaN, 10, widths[i % widths.Length]));
            if (i % 3 != 2) row.Children.Add(Bar(double.NaN, 10, widths[(i + 3) % widths.Length] * 0.7));
            panel.Children.Add(row);
        }
        return panel;
    }

    static Control Bar(double width, double height, double fraction = 1)
    {
        var bar = new Border { Classes = { "skeleton" }, Height = height, HorizontalAlignment = HorizontalAlignment.Left };
        if (!double.IsNaN(width)) { bar.Width = width; return bar; }
        // a share of the row's width: a grid with a star column for the bar and the rest
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{fraction.ToString(System.Globalization.CultureInfo.InvariantCulture)}*,{(1 - fraction).ToString(System.Globalization.CultureInfo.InvariantCulture)}*") };
        bar.HorizontalAlignment = HorizontalAlignment.Stretch;
        grid.Children.Add(bar);
        return grid;
    }
}
