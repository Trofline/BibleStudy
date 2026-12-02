namespace BibleStudy.Core.Collab.Media;

/// <summary>
/// One screen of the computer that can be shared: its place and size on the desktop in real pixels (as the system counts them, the main
/// screen starts at 0,0; a screen left of it has a negative X) and, on the Mac, the number AVFoundation gives it ("Capture screen 1").
/// </summary>
public sealed record ScreenSource(int Number, int X, int Y, int Width, int Height, bool Primary = false, string? Device = null)
{
    /// <summary>The input arguments for FFmpeg that read exactly this screen (null: the whole desktop, as before).</summary>
    public static IEnumerable<string> Input(ScreenSource? s, string rate, string? macDevice, string? display)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (OperatingSystem.IsWindows())
        {
            // gdigrab counts from the top left of the main screen, in real pixels (FFmpeg is DPI aware since 5.1)
            if (s is null) return ["-f", "gdigrab", "-framerate", rate, "-draw_mouse", "1", "-i", "desktop"];
            return ["-f", "gdigrab", "-framerate", rate, "-draw_mouse", "1",
                "-offset_x", s.X.ToString(inv), "-offset_y", s.Y.ToString(inv), "-video_size", $"{Even(s.Width)}x{Even(s.Height)}", "-i", "desktop"];
        }
        if (OperatingSystem.IsMacOS())
            return ["-f", "avfoundation", "-framerate", rate, "-capture_cursor", "1", "-i", (s?.Device ?? macDevice ?? "1") + ":none"];
        var d = display is { Length: > 0 } ? display : ":0";
        if (s is null) return ["-f", "x11grab", "-framerate", rate, "-draw_mouse", "1", "-i", d];
        return ["-f", "x11grab", "-framerate", rate, "-draw_mouse", "1", "-video_size", $"{Even(s.Width)}x{Even(s.Height)}",
            "-i", $"{d}+{s.X.ToString(inv)},{s.Y.ToString(inv)}"];
    }

    static int Even(int v) => Math.Max(2, v / 2 * 2);
}
