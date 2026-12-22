#if !MOBILE
using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The small see-through window that stays on the screen while the program closes, changes its files and starts again, so nobody wonders why it
/// went away. It has to outlive the program, so it is a process of its own: the same program started with <see cref="Argument"/>, which shows
/// nothing but this window and touches none of the user's data.
/// A small file in the temp folder connects the two: the notice makes it when it is on the screen, the new version deletes it when its window
/// is up (<see cref="End"/>), and the notice fades out. The installer (BibleStudy.Setup) shows a window of the same kind with the same file.
/// </summary>
static class UpdateWindow
{
    public const string Argument = "--update-notice";

    /// <summary>(Setup/Program.cs uses the same name.)</summary>
    static string Signal => Path.Combine(Path.GetTempPath(), "BibleStudy-update-notice-" + Environment.UserName);

    /// <summary>Starts the notice and returns when it is on the screen (or after a few seconds: the update never waits for it longer).</summary>
    /// <param name="exe">The program file that shows it; for a portable update the unpacked new one, so that no file of the program folder is in use.</param>
    public static async Task ShowAsync(string version, AppSettings st, string? exe = null)
    {
        try
        {
            End();
            if (Start(version, st, exe)) await ShownAsync();
        }
        catch (Exception ex) { ErrorLog.Write(ex); }   // the update goes on without it
    }

    /// <summary>Returns when a notice (this one or the one of the installer) is on the screen, at the latest after a few seconds.</summary>
    public static async Task ShownAsync()
    {
        for (var i = 0; i < 100 && !File.Exists(Signal); i++) await Task.Delay(50);
    }

    static bool Start(string version, AppSettings st, string? exe)
    {
        exe ??= Environment.ProcessPath;
        if (exe is null || Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) return false;
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        var dark = Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        foreach (var a in new[] { Argument, "--version", version, "--pid", Environment.ProcessId.ToString(), "--lang", Loc.Code, "--theme", dark ? "Dark" : "Light", "--logo", st.Logo, "--still", st.Animations ? "0" : "1" }) info.ArgumentList.Add(a);
        using var p = Process.Start(info);
        return p is not null;
    }

    /// <summary>The program is on the screen (again): a notice that is still there fades out.</summary>
    public static void End()
    {
        try { File.Delete(Signal); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* it goes by itself after a while */ }
    }

    /// <summary>The value after a name in the arguments, null when it is not there.</summary>
    static string? Value(string[] args, string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;

    /// <summary>The window of the notice, in the process of its own. What the arguments do not say comes from the settings (they are only read).</summary>
    public static Window Create(string[] args)
    {
        AppSettings? st = null;
        if (Value(args, "--lang") is null || Value(args, "--theme") is null)
            try { var path = Path.Combine(AppPaths.Root, "settings.json"); if (File.Exists(path)) st = AppSettings.Load(path); } catch { /* the look of the system */ }
        try { Loc.Use(Value(args, "--lang") ?? st?.Language ?? Loc.FromSystem()); } catch { Loc.Use(null); }
        Application.Current!.RequestedThemeVariant = (Value(args, "--theme") ?? st?.Theme) switch { "Light" => Avalonia.Styling.ThemeVariant.Light, "Dark" => Avalonia.Styling.ThemeVariant.Dark, _ => Avalonia.Styling.ThemeVariant.Default };
        int.TryParse(Value(args, "--pid"), out var pid);
        return new NoticeWindow(Value(args, "--version") ?? "", Value(args, "--logo") ?? st?.Logo ?? "Book", pid, animate: Value(args, "--still") is { } still ? still != "1" : st?.Animations ?? true);
    }

    internal sealed class NoticeWindow : Window
    {
        const double Shade = 26;
        readonly TextBlock _detail;
        readonly DateTime _started = DateTime.UtcNow;
        DateTime? _parentGone;
        bool _leaving, _signalled;

        public NoticeWindow(string version, string logo, int parent, bool animate)
        {
            Title = L("BibleStudy wird aktualisiert");
            Width = 430; SizeToContent = SizeToContent.Height; CanResize = false; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            WindowDecorations = WindowDecorations.None; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            Background = Brushes.Transparent;
            Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(280), Easing = new CubicEaseOut() }];

            using var s = AssetLoader.Open(new Uri("avares://BibleStudy.App/Assets/" + (logo == "Circle" ? "app-circle.png" : "app.png")));
            var picture = new Image { Source = Bitmap.DecodeToWidth(s, 120), Width = 50, Height = 50, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 0, 0) };
            var title = new TextBlock { Text = L("BibleStudy wird aktualisiert"), FontSize = 16.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            _detail = new TextBlock { Text = L("Das Programm schließt sich kurz und öffnet sich gleich von selbst wieder. Du musst nichts tun."), FontSize = 13, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
            var words = new StackPanel { Spacing = 4, Children = { title, _detail } };
            if (version.Length > 0) words.Children.Add(new TextBlock { Text = L("Version {0}", version), FontSize = 11.5, Opacity = 0.6, Margin = new(0, 2, 0, 0) });
            DockPanel.SetDock(picture, Dock.Left);

            var spot = new Border { Width = 110, Background = new SolidColorBrush(Color.Parse(Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "#7DB2F2" : "#2457A6")), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(2) };
            var track = new Border { Height = 4, CornerRadius = new(2), ClipToBounds = true, Margin = new(0, 14, 0, 0), Child = spot };
            track.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsBorder"));
            DockPanel.SetDock(track, Dock.Bottom);

            // see-through: the ground lets the desktop shine through a little, the words do not
            var ground = new Border { CornerRadius = new(20), BorderThickness = new(1), Opacity = 0.88 };
            ground.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface")); ground.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
            Content = new Border
            {
                Margin = new(Shade), CornerRadius = new(20), BoxShadow = BoxShadows.Parse("0 8 22 0 #55000000"),
                Child = new Panel { Children = { ground, new DockPanel { Margin = new(20, 18), HorizontalSpacing = 15, Children = { track, picture, words } } } },
            };

            Opened += (_, _) =>
            {
                try { File.WriteAllText(Signal, Environment.ProcessId.ToString()); _signalled = true; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                if (animate) Run(spot, track); else spot.Width = track.Bounds.Width;
                var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                watch.Tick += (_, _) => { if (Over(parent)) { watch.Stop(); Leave(); } };
                watch.Start();
            };
        }

        /// <summary>The new version is up, or something went wrong and nobody will say so any more.</summary>
        bool Over(int parent)
        {
            var age = DateTime.UtcNow - _started;
            if (age > TimeSpan.FromSeconds(25)) _detail.Text = L("Es dauert etwas länger als sonst. Bitte warte noch einen Moment.");
            if ((_signalled && !File.Exists(Signal)) || age > TimeSpan.FromSeconds(200)) return true;
            if (parent > 0 && _parentGone is null && !Lives(parent)) _parentGone = DateTime.UtcNow;
            return _parentGone is { } gone && DateTime.UtcNow - gone > TimeSpan.FromSeconds(60);
        }

        static bool Lives(int pid)
        {
            try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
        }

        void Leave()
        {
            if (_leaving) return;
            _leaving = true;
            End();
            // a moment longer than the new window needs to paint itself: there is never a time with nothing on the screen
            DispatcherTimer.RunOnce(() => Opacity = 0, TimeSpan.FromMilliseconds(350));
            DispatcherTimer.RunOnce(Close, TimeSpan.FromMilliseconds(680));
        }

        /// <summary>The light that runs along the line, on the render thread.</summary>
        static void Run(Border spot, Border track)
        {
            if (ElementComposition.GetElementVisual(spot) is not { } v) return;
            var a = v.Compositor.CreateVector3DKeyFrameAnimation();
            a.Duration = TimeSpan.FromSeconds(1.9); a.IterationBehavior = AnimationIterationBehavior.Forever;
            a.InsertKeyFrame(0f, new Vector3D(-spot.Width, 0, 0));
            a.InsertKeyFrame(1f, new Vector3D(track.Bounds.Width, 0, 0), new SineEaseInOut());
            v.StartAnimation("Translation", a);
        }
    }
}
#endif
