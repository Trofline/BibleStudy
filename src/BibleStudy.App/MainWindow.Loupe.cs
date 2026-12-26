using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// While a finger chooses words in the Bible text (a long press on a word, then moving on), a loupe above the thumb shows the text under it
/// larger, as on an iPhone: the thumb covers exactly the words it chooses. See <see cref="Loupe"/>.
/// </summary>
public partial class MainWindow
{
    Loupe? _loupe;

    void ShowLoupe(Point finger, double lift = 88)
    {
        try
        {
            if (OverlayLayer.GetOverlayLayer(ReaderScroll) is not { } layer) return;
            if (_loupe is null) _loupe = new Loupe();
            if (_loupe.Parent is Panel old && old != layer) old.Children.Remove(_loupe);
            if (_loupe.Parent is null) layer.Children.Add(_loupe);
            _loupe.Width = layer.Bounds.Width; _loupe.Height = layer.Bounds.Height;
            Canvas.SetLeft(_loupe, 0); Canvas.SetTop(_loupe, 0);
            if (!LoupeSpots(finger, out var at, out var focus)) return;
            _loupe.Lift = lift;
            var dark = ActualThemeVariant == ThemeVariant.Dark;
            _loupe.Show(ReaderScroll, Res("BsBackground"), dark, _settings.Animations, at, focus);
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

    void MoveLoupe(Point finger)
    {
        if (_loupe is not { IsShown: true } l || !LoupeSpots(finger, out var at, out var focus)) return;
        l.Move(at, focus);
    }

    void HideLoupe() => _loupe?.Hide();

    /// <summary>
    /// The finger in the loupe's space and the point of the text the loupe shows (in the reader's space): straight under the finger sideways,
    /// and in the middle of the line the finger chooses in, so the line sits still in the loupe while the finger wanders a little up and down.
    /// </summary>
    bool LoupeSpots(Point finger, out Point at, out Point focus)
    {
        at = default; focus = default;
        if (_loupe?.Parent is not Visual layer || this.TranslatePoint(finger, layer) is not { } a || this.TranslatePoint(finger, ReaderScroll) is not { } f) return false;
        at = a; focus = f;
        if (_drag is { } d && HeadAt(finger, d) is { } head && head.Cell.Tb.Tag is CellInfo info)
        {
            var tb = head.Cell.Tb;
            var caret = tb.TextLayout.HitTestTextPosition(TbAt(info, head.Raw));
            if (tb.TranslatePoint(new Point(caret.X, LettersMiddle(tb, caret)), ReaderScroll) is { } line && Math.Abs(line.Y - f.Y) < 60)
                focus = new Point(f.X, line.Y);
        }
        else if (LineUnder(finger) is double y) focus = new Point(f.X, y);
        return true;
    }

    /// <summary>The middle of the text line under a point of the window, in the reader's space (null when no verse text is there).</summary>
    double? LineUnder(Point p)
    {
        foreach (var c in _cells)
        {
            var tb = c.Tb;
            if (!tb.IsEffectivelyVisible || this.TranslatePoint(p, tb) is not { } local || !new Rect(tb.Bounds.Size).Contains(local)) continue;
            var caret = tb.TextLayout.HitTestTextPosition(tb.TextLayout.HitTestPoint(local).TextPosition);
            return tb.TranslatePoint(new Point(caret.X, LettersMiddle(tb, caret)), ReaderScroll)?.Y;
        }
        return null;
    }

    /// <summary>
    /// The middle of the letters of the line at <paramref name="caret"/>, in the space of the text: half a capital letter above the baseline.
    /// The middle of the line itself is not it: the first verse of a chapter has the air between its lines below the letters, and every font
    /// leaves another space above and below them.
    /// </summary>
    static double LettersMiddle(TextBlock tb, Rect caret)
    {
        double top = 0;
        foreach (var line in tb.TextLayout.TextLines)
        {
            if (caret.Y + 0.5 < top + line.Height) return top + line.Baseline - tb.FontSize * 0.34;   // capitals are 0.65 to 0.73 of the font size high
            top += line.Height;
        }
        return caret.Center.Y;
    }

    // ---- on a computer: a key turns the loupe on, then it follows the mouse over the text ---------------------------------------------

    /// <summary>The loupe at the mouse pointer is on (turned on and off with its key, see the shortcuts): it shows while the pointer is over the text.</summary>
    bool _hoverLoupe;
    Point? _hoverAt;

    void InitHoverLoupe()
    {
        ReaderScroll.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (e.Pointer.Type != Avalonia.Input.PointerType.Mouse) return;
            _hoverAt = e.GetPosition(this);   // kept also while it is off: turned on, it shows at once where the pointer is
            FollowHover();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        ReaderScroll.PointerExited += (_, _) => { _hoverAt = null; if (_hoverLoupe && _drag is null) HideLoupe(); };
        // the text scrolls under a pointer that stands still (wheel, keys): the loupe shows what is under it now
        ReaderScroll.ScrollChanged += (_, _) => { if (_hoverLoupe && _hoverAt is not null) FollowHover(); };
        ReaderHost.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && !ReaderHost.IsVisible && _hoverLoupe) HideLoupe(); };
    }

    void ToggleHoverLoupe()
    {
        _hoverLoupe = !_hoverLoupe;
        if (_hoverLoupe)
        {
            StatusText.Text = L("Lupe an · mit der Maus über den Text fahren");
            FollowHover();
        }
        else
        {
            StatusText.Text = L("Lupe aus");
            if (_drag is null) HideLoupe();
        }
    }

    void FollowHover()
    {
        if (!_hoverLoupe || _hoverAt is not { } p || _drag is not null || !ReaderHost.IsVisible) return;
        if (_loupe is { IsShown: true }) MoveLoupe(p);
        else ShowLoupe(p, 62);
    }
}
