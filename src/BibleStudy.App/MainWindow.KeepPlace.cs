using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The text at the top of the page stays there when the page is laid out differently: one more column, other columns, another translation, a larger
/// font, a wider window, the side panel. The scroll position alone (so many pixels from the top) then means another verse, so the verse is kept.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// What stands at the top edge: a verse and how far into it the edge lies, in pixels (negative: above it, in a heading) and as a share of its height.
    /// Verse 0: still above the first verse; -1: not known, the scroll position alone counts.
    /// </summary>
    readonly record struct TopPlace(int Verse, double Pixels, double Share, double Offset);

    TopPlace? _mainPlace;      // of the text that scrolls as a whole, as the user scrolled it
    double _mainPlaceWidth = double.NaN, _mainPlaceSet = double.NaN;

    static double TopIn(Panel panel, Border box) => box.Bounds.Y + panel.Margin.Top;

    static TopPlace PlaceAt(double offset, Panel panel, Dictionary<int, Border> boxes)
    {
        if (boxes.Count == 0 || boxes.First().Value.Bounds.Height <= 0) return new(-1, 0, 0, offset);   // drawn, but not laid out yet
        var first = true;
        foreach (var (n, box) in boxes)   // in the order of the page
        {
            var y = TopIn(panel, box);
            if (first && offset < y) return new(0, 0, 0, offset);
            first = false;
            if (y + box.Bounds.Height > offset) return new(n, offset - y, box.Bounds.Height > 0 ? Math.Max(0, offset - y) / box.Bounds.Height : 0, offset);
        }
        return new(-1, 0, 0, offset);   // below the last verse
    }

    static double OffsetOf(TopPlace place, Panel panel, Dictionary<int, Border> boxes)
    {
        if (boxes.Count == 0 || place.Verse < 0) return place.Offset;
        if (place.Verse == 0) return Math.Min(place.Offset, TopIn(panel, boxes.First().Value));
        // a translation can lack the verse: the next one it has
        var (n, box) = boxes.TryGetValue(place.Verse, out var same) ? new KeyValuePair<int, Border>(place.Verse, same) : boxes.FirstOrDefault(b => b.Key > place.Verse, boxes.Last());
        var y = TopIn(panel, box);
        return n != place.Verse ? y : Math.Max(0, y + (place.Pixels < 0 ? place.Pixels : place.Share * box.Bounds.Height));
    }

    /// <summary>The top place of a column that scrolls on its own.</summary>
    TopPlace? ColumnPlace(int col) => col < _colScrolls.Count && _colScrolls[col].Content is Panel panel ? PlaceAt(_colScrolls[col].Offset.Y, panel, BoxesOf(col)) : null;

    /// <summary>Where the text is to be put as soon as it is laid out; drawn once more before that, it is still meant to go there.</summary>
    sealed record PendingPlaces(TopPlace Main, Dictionary<(string Id, string? Passage, int Nth), TopPlace> Columns);
    PendingPlaces? _pendingPlaces;

    TopPlace? PlaceNow() => _pendingPlaces is { } p ? p.Main : _independent ? ColumnPlace(0) : PlaceAt(ReaderScroll.Offset.Y, ReaderPanel, _verseBoxes);

    /// <summary>Scrolls the text (and the columns that go with it) to a place, once it has been laid out.</summary>
    void ShowPlaceAtTop(TopPlace place)
    {
        if (!_independent) { ReaderScroll.Offset = new Vector(ReaderScroll.Offset.X, OffsetOf(place, ReaderPanel, _verseBoxes)); return; }
        for (var col = 0; col < _colScrolls.Count; col++) if (!IsForeign(col)) ShowColumnPlace(col, place);
    }

    void ShowColumnPlace(int col, TopPlace place)
    {
        if (_colScrolls[col].Content is Panel panel) _colScrolls[col].Offset = new Vector(0, OffsetOf(place, panel, BoxesOf(col)));
    }

    /// <summary>
    /// Before the chapter is drawn again: notes where every column stands. The result puts them back there after the layout. A column that shows another
    /// passage than before starts at its top; one that is new goes with the main text.
    /// </summary>
    Action NotePlaces()
    {
        var places = _pendingPlaces;
        if (places is null)
        {
            if (PlaceNow() is not { } main) return () => { };
            places = new(main, []);
            if (_independent) for (var col = 0; col < _colScrolls.Count; col++) if (ColumnPlace(col) is { } place) places.Columns[ColumnKey(col)] = place;
        }
        return () => PutBack(places);
    }

    (string, string?, int) ColumnKey(int col) => (_colIds[col], _colPassage.ElementAtOrDefault(col), Enumerable.Range(0, col).Count(k => _colIds[k] == _colIds[col] && _colPassage.ElementAtOrDefault(k) == _colPassage.ElementAtOrDefault(col)));

    void PutBack(PendingPlaces places)
    {
        _pendingPlaces = places;
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(_pendingPlaces, places)) return;   // another chapter, or drawn again, since
            _pendingPlaces = null;
            if (!_independent) { ShowPlaceAtTop(places.Main); return; }
            for (var col = 0; col < _colScrolls.Count; col++)
            {
                if (col > 0 && places.Columns.TryGetValue(ColumnKey(col), out var own) && !ScrollsAlong(col)) ShowColumnPlace(col, own);
                else if (!IsForeign(col)) ShowColumnPlace(col, places.Main);
            }
        }, DispatcherPriority.Background);
    }

    /// <summary>The page became wider or narrower (the window, the side panel, the width of the text): its lines break anew, the verse at the top stays.</summary>
    void InitKeepPlace() => ReaderScroll.ScrollChanged += (_, _) =>
    {
        if (_independent || _verseBoxes.Count == 0) { _mainPlace = null; return; }
        var width = ReaderPanel.Bounds.Width;
        if (_mainPlace is { } place && width != _mainPlaceWidth)
        {
            _mainPlaceWidth = width;
            ShowPlaceAtTop(place);
            _mainPlaceSet = ReaderScroll.Offset.Y;
            return;
        }
        _mainPlaceWidth = width;
        // where this put the page itself is no new place: the small losses of rounding would add up while a window is dragged
        if (Math.Abs(ReaderScroll.Offset.Y - _mainPlaceSet) < 1 && _mainPlace is not null) return;
        _mainPlaceSet = double.NaN;
        _mainPlace = PlaceAt(ReaderScroll.Offset.Y, ReaderPanel, _verseBoxes);
    };
}
