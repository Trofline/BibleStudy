using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// Choosing several entries with the mouse as on the Windows desktop: hold the button down on free space (below the rows, or beside the
/// name of a row) and pull a frame; every row the frame touches is chosen. No keys to know. With Ctrl or Shift held the frame adds to what is
/// chosen already. Pulling at the name of a row still moves it into a folder, as before. Near the upper or lower edge the list scrolls along.
/// A finger never draws a frame: on a phone it scrolls (choosing there goes through "Auswählen").
/// </summary>
public partial class MainWindow
{
    ScrollViewer _exScroll = null!;
    Panel _exBandHost = null!;          // the rows and what lies over them; the frame is measured in its coordinates, so scrolling keeps the start
    Border _exBand = null!;
    bool _exBandArmed, _exBanding;
    Point _exBandFrom;                  // in _exBandHost coordinates
    Point _exBandViewport;              // the last pointer position, in _exScroll coordinates (for scrolling along)
    List<ExItem> _exBandBase = [];      // what was chosen before the frame (with Ctrl/Shift), else nothing
    ExItem? _exBandPressed;             // the row the press started on (a click without pulling acts on it alone)
    DispatcherTimer? _exBandTimer;

    void BuildExplorerBand(ScrollViewer scroll, Panel host)
    {
        _exScroll = scroll; _exBandHost = host;
        // as on the desktop: a thin line in the accent color, the inside only tinted, so the names stay readable through it
        var tint = new Border { CornerRadius = new(2), Opacity = 0.16 };
        tint.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccent"));
        _exBand = new Border { BorderThickness = new(1), CornerRadius = new(3), IsVisible = false, IsHitTestVisible = false, Child = tint };
        _exBand.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsAccent"));
        host.Children.Add(new Canvas { IsHitTestVisible = false, Children = { _exBand } });

        // free space of the list (below the rows, the margins): the frame may start there
        scroll.PointerPressed += (_, e) =>
        {
            if (e.Handled || !(e.Source == scroll || e.Source == host || e.Source is StackPanel || e.Source is Avalonia.Controls.Presenters.ScrollContentPresenter)) return;
            ExBandArm(e, null);
        };
        host.PointerMoved += (_, e) => ExBandMove(e);
        host.PointerReleased += (_, e) => ExBandEnd(e);
        host.PointerCaptureLost += (_, _) => ExBandStop();
    }

    /// <summary>A press of the mouse that may become a frame; nothing happens before it moved a little.</summary>
    bool ExBandArm(PointerPressedEventArgs e, ExItem? onRow)
    {
        if (e.Pointer.Type == PointerType.Touch || _exInTrash || !e.GetCurrentPoint(_exBandHost).Properties.IsLeftButtonPressed) return false;
        var keep = e.KeyModifiers.HasFlag(Mods.Ctrl) || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _exBandBase = keep || _exPick ? _exSel.ToList() : [];   // while choosing ("Auswählen") a frame adds, as the ticks do
        _exBandPressed = onRow;
        _exBandFrom = e.GetPosition(_exBandHost);
        _exBandViewport = e.GetPosition(_exScroll);
        _exBandArmed = true; _exBanding = false;
        e.Pointer.Capture(_exBandHost);
        return true;
    }

    void ExBandMove(PointerEventArgs e)
    {
        if (!_exBandArmed) return;
        _exBandViewport = e.GetPosition(_exScroll);
        var p = e.GetPosition(_exBandHost);
        if (!_exBanding)
        {
            if (Math.Abs(p.X - _exBandFrom.X) + Math.Abs(p.Y - _exBandFrom.Y) < 6) return;   // a click must not become a frame
            _exBanding = true;
            _exBand.IsVisible = true;
            _exBandTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Input, (_, _) => ExBandScrollAlong());
            _exBandTimer.Start();
        }
        ExBandUpdate(p);
    }

    /// <summary>Draws the frame from its start to <paramref name="to"/> and chooses every row it touches.</summary>
    void ExBandUpdate(Point to)
    {
        var w = Math.Max(0, _exBandHost.Bounds.Width);
        var x1 = Math.Clamp(Math.Min(_exBandFrom.X, to.X), 0, w); var x2 = Math.Clamp(Math.Max(_exBandFrom.X, to.X), 0, w);
        var y1 = Math.Max(0, Math.Min(_exBandFrom.Y, to.Y)); var y2 = Math.Max(_exBandFrom.Y, to.Y);   // below the last row the frame may go on (the free space there)
        var rect = new Rect(x1, y1, Math.Max(0, x2 - x1), Math.Max(0, y2 - y1));
        Canvas.SetLeft(_exBand, rect.X); Canvas.SetTop(_exBand, rect.Y);
        _exBand.Width = rect.Width; _exBand.Height = rect.Height;

        // the rows only stand one below the other: their height decides (as in the Explorer, the frame need not reach the text)
        var hit = new List<ExItem>();
        for (var i = 0; i < _exList.Children.Count && i < _exRows.Count; i++)
        {
            var row = _exList.Children[i];
            if (row.TranslatePoint(default, _exBandHost) is not { } tl) continue;
            if (tl.Y + row.Bounds.Height > rect.Top && tl.Y < rect.Bottom && rect.Height > 0) hit.Add(_exRows[i]);
        }
        var chosen = _exBandBase.Where(b => !hit.Any(h => SameItem(h, b))).Concat(hit).ToList();
        if (chosen.Count == _exSel.Count && chosen.All(c => _exSel.Any(s => SameItem(s, c)))) return;
        _exSel.Clear(); _exSel.AddRange(chosen);
        if (hit.Count > 0) _exAnchor = hit[0];
        ExShowSelection();
    }

    /// <summary>Holding the frame above or below the list scrolls it, faster the further out the pointer is.</summary>
    void ExBandScrollAlong()
    {
        if (!_exBanding) { _exBandTimer?.Stop(); return; }
        var h = _exScroll.Viewport.Height;
        var y = _exBandViewport.Y;
        double step = y < 12 ? -Math.Min(40, 4 + (12 - y) / 2) : y > h - 12 ? Math.Min(40, 4 + (y - h + 12) / 2) : 0;
        if (step == 0) return;
        var max = Math.Max(0, _exScroll.Extent.Height - h);
        var off = Math.Clamp(_exScroll.Offset.Y + step, 0, max);
        if (Math.Abs(off - _exScroll.Offset.Y) < 0.5) return;
        _exScroll.Offset = new Vector(_exScroll.Offset.X, off);
        if (_exScroll.TranslatePoint(_exBandViewport, _exBandHost) is { } p) ExBandUpdate(p);
    }

    void ExBandEnd(PointerReleasedEventArgs e)
    {
        if (!_exBandArmed) return;
        var wasBanding = _exBanding; var pressed = _exBandPressed;
        e.Pointer.Capture(null);
        ExBandStop();
        if (wasBanding) return;
        // only a click: on a row it chooses that row alone (the press did that already, unless several were chosen); on free space nothing is chosen
        if (e.KeyModifiers.HasFlag(Mods.Ctrl) || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        if (pressed is not null) { if (_exSel.Count > 1) { _exSel.Clear(); _exSel.Add(pressed); ExShowSelection(); } }
        else if (_exSel.Count > 0) { _exSel.Clear(); ExShowSelection(); }
    }

    void ExBandStop()
    {
        _exBandArmed = false; _exBanding = false; _exBandPressed = null;
        _exBandTimer?.Stop();
        if (_exBand is not null) _exBand.IsVisible = false;
    }

    /// <summary>Whether a press on a row hit its name or its sign (that pulls the row into a folder) or the space beside them (that draws a frame).</summary>
    static bool ExOnName(PointerPressedEventArgs e, Control row)
    {
        for (var v = e.Source as Visual; v is not null && v != row; v = v.GetVisualParent())
            if (v is Control { Name: "exName" or "exLead" }) return true;
        return false;
    }
}
