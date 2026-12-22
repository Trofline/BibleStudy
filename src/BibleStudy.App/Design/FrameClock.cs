using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BibleStudy.App;

/// <summary>
/// The moment the frame being drawn now will reach the screen, on the grid of the screen's refreshes (vertical blank). Avalonia may draw
/// more frames than the screen shows (measured 462 per second on a 280 Hz screen): if a glide is computed for the moment each frame is drawn,
/// the frame the screen happens to show was taken at a random point inside its refresh, and the steps from refresh to refresh are uneven
/// (that reads as a low frame rate, however many frames are drawn). Computed for the refresh it will be shown in, every shown step is the
/// same size. Windows only (DwmGetCompositionTimingInfo); elsewhere, and when Windows cannot tell, the plain time.
/// Times are in the clock of <see cref="Stopwatch"/> (the performance counter, as Windows counts the refreshes).
/// </summary>
static class FrameClock
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct DwmTimingInfo
    {
        public uint cbSize;
        public uint RefreshNum, RefreshDen;
        public ulong qpcRefreshPeriod;
        public uint ComposeNum, ComposeDen;
        public ulong qpcVBlank, cRefresh;
        public uint cDXRefresh;
        public ulong qpcCompose, cFrame;
        public uint cDXPresent;
        public ulong cRefreshFrame, cFrameSubmitted;
        public uint cDXPresentSubmitted;
        public ulong cFrameConfirmed;
        public uint cDXPresentConfirmed;
        public ulong cRefreshConfirmed;
        public uint cDXRefreshConfirmed;
        public ulong cFramesLate;
        public uint cFramesOutstanding;
        public ulong cFrameDisplayed, qpcFrameDisplayed, cRefreshFrameDisplayed, cFrameComplete, qpcFrameComplete, cFramePending, qpcFramePending,
            cFramesDisplayed, cFramesComplete, cFramesPending, cFramesAvailable, cFramesDropped, cFramesMissed, cRefreshNextDisplayed,
            cRefreshNextPresented, cRefreshesDisplayed, cRefreshesPresented, cRefreshStarted, cPixelsReceived, cPixelsDrawn, cBuffersEmpty;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmGetCompositionTimingInfo(IntPtr hwnd, ref DwmTimingInfo info);

    static bool _broken = !OperatingSystem.IsWindows();
    static long _askedAt, _vblank, _period;
    static ulong _refreshes;

    /// <summary>Whether glides are computed for the refresh (BIBLESTUDY_VCLOCK=0 turns it off, to compare).</summary>
    public static bool On { get; set; } = Environment.GetEnvironmentVariable("BIBLESTUDY_VCLOCK") != "0";

    /// <summary>The refresh of the screen as Windows reports it (performance counter ticks; 0 if unknown), the last vertical blank, and the number of refreshes so far.</summary>
    public static (long Period, long VBlank, ulong Refreshes) Timing()
    {
        Ask(Stopwatch.GetTimestamp());
        return (_period, _vblank, _refreshes);
    }

    /// <summary>
    /// Phones: the time of the screen refresh the frame being made now belongs to, as the display reports it (Android: the Choreographer's
    /// frame time, set up in MainActivity; iPhone: the display link, AppDelegate). Avalonia hands animation frames the moment its UI thread got to them instead, which wanders by
    /// a few milliseconds; a glide timed by that moves unevenly at 120 Hz. Null when unknown.
    /// </summary>
    public static Func<TimeSpan?>? PlatformVsync { get; set; }

    /// <summary>The time a frame on a phone is computed for: the display's refresh when known, else the time Avalonia gave the frame.</summary>
    public static TimeSpan Phone(TimeSpan frame) => PlatformVsync?.Invoke() ?? frame;

    /// <summary>The time for an animation frame: the next vertical blank after now (or now, when off or unknown).</summary>
    public static TimeSpan Present()
    {
        var now = Stopwatch.GetTimestamp();
        if (On && Ask(now) && _period > 0)
        {
            // the refresh this frame lands in: the first vertical blank after now (the same for all frames drawn before it)
            var k = (long)Math.Floor((now - _vblank) / (double)_period) + 1;
            return Ticks(_vblank + k * _period);
        }
        return Ticks(now);
    }

    static TimeSpan Ticks(long qpc) => TimeSpan.FromSeconds(qpc / (double)Stopwatch.Frequency);

    static bool Ask(long now)
    {
        if (_broken) return false;
        // once per half millisecond is plenty (several glides ask in the same frame)
        if (_period > 0 && now - _askedAt < Stopwatch.Frequency / 2000) return true;
        try
        {
            var info = new DwmTimingInfo { cbSize = (uint)Marshal.SizeOf<DwmTimingInfo>() };
            if (DwmGetCompositionTimingInfo(IntPtr.Zero, ref info) != 0 || info.qpcRefreshPeriod == 0) return _period > 0;
            _askedAt = now; _vblank = (long)info.qpcVBlank; _period = (long)info.qpcRefreshPeriod; _refreshes = info.cRefresh;
            return true;
        }
        catch (Exception) { _broken = true; return false; }
    }
}
