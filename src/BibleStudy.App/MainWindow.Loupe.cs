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

    void ShowLoupe(Point finger)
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
            if (tb.TranslatePoint(new Point(caret.X, caret.Y + caret.Height / 2), ReaderScroll) is { } line && Math.Abs(line.Y - f.Y) < 60)
                focus = new Point(f.X, line.Y);
        }
        return true;
    }
}
