using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Minimizing fades the window out (it sinks a little on the way), and coming back it fades in again. The button of the title bar, a click on the
/// taskbar and Win+Down all go this way. macOS has its own way of putting windows into the Dock, there nothing is added.
/// </summary>
public partial class MainWindow
{
#if MOBILE
    void InitMinimize() { }
#else
    const uint WM_SYSCOMMAND = 0x0112;
    const long SC_MINIMIZE = 0xF020;

    bool _minimizing;
    int _minimizeRun;

    void InitMinimize()
    {
        MinBtn.Click += (_, _) => _ = MinimizeSoftlyAsync();
        if (OperatingSystem.IsWindows()) Win32Properties.AddWndProcHookCallback(this, MinimizeHook);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && e.OldValue is WindowState.Minimized && e.NewValue is not WindowState.Minimized) _ = ComeBackSoftlyAsync();
        };
    }

    /// <summary>Windows asks for minimizing (taskbar, Win+Down, the menu of the window): first the fade, then the window goes.</summary>
    IntPtr MinimizeHook(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_SYSCOMMAND || (wParam.ToInt64() & 0xFFF0) != SC_MINIMIZE || !FadesOnMinimize) return IntPtr.Zero;
        handled = true;
        Dispatcher.UIThread.Post(() => _ = MinimizeSoftlyAsync());
        return IntPtr.Zero;
    }

    bool FadesOnMinimize => _settings.Animations && !OperatingSystem.IsMacOS() && !_closeAnimating && IsVisible;

    async Task MinimizeSoftlyAsync()
    {
        if (_minimizing || WindowState == WindowState.Minimized) return;
        if (!FadesOnMinimize || Content is not Control root) { WindowState = WindowState.Minimized; return; }
        _minimizing = true;
        var run = ++_minimizeRun;
        try
        {
            root.Transitions = null;
            root.RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative);
            await RunFramesAsync(200, t =>
            {
                var move = t * t * (3 - 2 * t);
                var scale = 1 - Motion.A(0.05) * move;
                root.RenderTransform = new TransformGroup { Children = { new ScaleTransform(scale, scale), new TranslateTransform(0, Motion.A(16) * move) } };
                root.Opacity = 1 - move;
                Opacity = 1 - move * move;
            });
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
        finally { _minimizing = false; }
        WindowState = WindowState.Minimized;
        // the look comes back only when the system has put the window away (else it would flash up); in any case it does come back
        await Task.Delay(350);
        if (run == _minimizeRun) ResetAfterCloseAnimation();
    }

    async Task ComeBackSoftlyAsync()
    {
        var run = ++_minimizeRun;
        ResetAfterCloseAnimation();
        if (!FadesOnMinimize || Content is not Control root) return;
        try
        {
            root.RenderTransformOrigin = RelativePoint.Center;
            await RunFramesAsync(200, t =>
            {
                if (run != _minimizeRun) return;
                var e = 1 - Math.Pow(1 - t, 3);
                var scale = 1 - Motion.A(0.03) * (1 - e);
                root.RenderTransform = new ScaleTransform(scale, scale);
                root.Opacity = Opacity = e;
            });
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
        finally { if (run == _minimizeRun) ResetAfterCloseAnimation(); }
    }
#endif
}
