using Avalonia;
using Avalonia.Controls;

namespace BibleStudy.App;

/// <summary>
/// Tiles of equal width that fill the row, and one opened card as wide as all of them below the row of its tile. Inside a right-to-left
/// flow the rows run from right to left.
/// </summary>
public sealed class LetterGrid : Panel
{
    public double Gap { get; init; } = 8;
    public double MinTile { get; init; } = 76;

    Control? _card;
    int _at;

    /// <summary>Opens the card below the tile number <paramref name="at"/>; null closes it.</summary>
    public void Open(Control? card, int at)
    {
        if (_card is not null) Children.Remove(_card);
        _card = card; _at = at;
        if (card is not null) Children.Add(card);
    }

    (int Columns, double Tile) Fit(double width)
    {
        var columns = Math.Max(1, (int)((width + Gap) / (MinTile + Gap)));
        return (columns, Math.Max(0, (width + Gap) / columns - Gap));
    }

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? 4 * (MinTile + Gap) - Gap : available.Width;
        var (_, tile) = Fit(width);
        foreach (var c in Children) c.Measure(new Size(c == _card ? width : tile, double.PositiveInfinity));
        return new Size(width, Place(width, null));
    }

    protected override Size ArrangeOverride(Size final)
    {
        Place(final.Width, (c, r) => c.Arrange(r));
        return final;
    }

    /// <summary>Goes through the rows; the height of all of them.</summary>
    double Place(double width, Action<Control, Rect>? put)
    {
        var (columns, tile) = Fit(width);
        var tiles = Children.Where(c => c != _card).ToList();
        double y = 0;
        for (var i = 0; i < tiles.Count; i += columns)
        {
            var row = tiles.Skip(i).Take(columns).ToList();
            var height = row.Max(c => c.DesiredSize.Height);
            for (var k = 0; k < row.Count; k++) put?.Invoke(row[k], new Rect(k * (tile + Gap), y, tile, height));
            y += height + Gap;
            if (_card is null || _at < i || _at >= i + columns) continue;
            put?.Invoke(_card, new Rect(0, y, width, _card.DesiredSize.Height));
            y += _card.DesiredSize.Height + Gap;
        }
        return Math.Max(0, y - Gap);
    }
}
