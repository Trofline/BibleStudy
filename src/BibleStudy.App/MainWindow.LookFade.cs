using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Light to dark (and one mood of the page to another) without a hard cut: a picture of the window as it was lies over it while everything below
/// takes its new colors, and then fades away.
/// </summary>
public partial class MainWindow
{
    Image? _lookVeil;
    bool _lookChanging;

    void FadeLook(Action change)
    {
        // (a change inside a change, such as a mood that also turns the theme, is one step)
        if (_lookChanging || !_settings.Animations || !IsVisible || !IsLoaded || !EnsureNoticeHost() || _noticeHost is not { Bounds: { Width: >= 1, Height: >= 1 } } host) { change(); return; }
        RenderTargetBitmap? shot = null;
        try
        {
            var k = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            shot = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(host.Bounds.Width * k), (int)Math.Ceiling(host.Bounds.Height * k)), new Vector(96 * k, 96 * k));
            shot.Render(host);
        }
        catch (Exception ex) { ErrorLog.Write(ex); shot?.Dispose(); change(); return; }   // no picture: the look simply changes at once

        RemoveLookVeil();   // pressed again while fading: the new picture already holds what was left of the old one
        var veil = _lookVeil = new Image { Source = shot, Stretch = Stretch.Fill, IsHitTestVisible = false, ZIndex = 5000 };
        if (!AppPlatform.IsMobile) LiquidGlassAvaloniaUI.LiquidGlassBackdrop.SetIsExcludedFromCapture(veil, true);
        if (host is Grid g) { Grid.SetRowSpan(veil, Math.Max(1, g.RowDefinitions.Count)); Grid.SetColumnSpan(veil, Math.Max(1, g.ColumnDefinitions.Count)); }
        host.Children.Add(veil);
        _lookChanging = true;
        try { change(); } finally { _lookChanging = false; }
        // the chapter is drawn anew right after the change; the veil waits that moment
        DispatcherTimer.RunOnce(() =>
        {
            if (!ReferenceEquals(_lookVeil, veil)) return;
            Motion.Run(veil, 460, t => veil.Opacity = 1 - t, () => { if (ReferenceEquals(_lookVeil, veil)) RemoveLookVeil(); });
        }, Motion.Ms(90));
        // whatever happens to the frames (the window is minimized …), a picture never stays over the program
        DispatcherTimer.RunOnce(() => { if (ReferenceEquals(_lookVeil, veil)) RemoveLookVeil(); }, Motion.Ms(1500));
    }

    void RemoveLookVeil()
    {
        if (_lookVeil is not { } veil) return;
        _lookVeil = null;
        (veil.Parent as Panel)?.Children.Remove(veil);
        var picture = veil.Source as IDisposable;
        veil.Source = null;
        DispatcherTimer.RunOnce(() => picture?.Dispose(), TimeSpan.FromMilliseconds(500));   // the last frame may still be drawing it
    }
}
