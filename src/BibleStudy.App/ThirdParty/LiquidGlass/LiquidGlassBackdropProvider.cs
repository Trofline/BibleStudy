using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;

namespace LiquidGlassAvaloniaUI
{
    internal static class LiquidGlassBackdropProvider
    {
        // Target capture rate while visuals are being rendered. (Avoids constant polling when idle.)
        // (BibleStudy: no pause between captures by default. Measured on a 280 Hz monitor, the 33 ms pause let the window draw only
        // 40 to 70 frames a second while text moved under the glass, without it more than 280. BIBLESTUDY_GLASSCAP=<ms> sets one, for measuring.)
        private static readonly long s_minCaptureIntervalTicks = TimeSpan.FromMilliseconds(
            double.TryParse(Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSCAP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var capMs) && capMs >= 0 ? capMs : 0).Ticks;

        private sealed class BackdropState
        {
            public bool CaptureQueued;
            public LiquidGlassBackdropSnapshot? Snapshot;
            public ulong SnapshotHash;
            public PixelSize SnapshotPixelSize;
            public PixelPoint SnapshotOriginInPixels;
            public double SnapshotScaling;
            public long LastCaptureTicksUtc;
            public bool HasLastClipRect;
            public Rect LastClipRect;
            public bool ForcePublishNextCapture;
            public bool HasSubscriberOnlyDirtyRect;
            public Rect SubscriberOnlyDirtyRect;
            public long SubscriberOnlyDirtyTicksUtc;
            public List<WeakReference<Control>> Subscribers { get; } = new();

            public RenderTargetBitmap? ScratchBitmap;

            // BibleStudy: the pixels per point the backdrop is drawn with, and what drawing it cost lately (see CaptureScaling)
            public double CaptureScaling;
            public double CaptureScalingFor;
            public double CaptureCostMs;
            public int CaptureSamples;

            public object? Renderer;
            public EventInfo? SceneInvalidatedEvent;
            public Delegate? SceneInvalidatedDelegate;
        }

        private static readonly ConditionalWeakTable<TopLevel, BackdropState> s_states = new();
        private static int s_captureDepth;
        private static PropertyInfo? s_topLevelRendererProperty;
        private static PropertyInfo? s_dirtyRectProperty;

        public static bool IsCapturing
        {
            get => s_captureDepth > 0;
        }

        public static LiquidGlassBackdropSnapshot? TryGetSnapshot(Control control)
        {
            TopLevel? topLevel = TopLevel.GetTopLevel(control);
            if (topLevel is null)
                return null;

            return s_states.TryGetValue(topLevel, out BackdropState? state)
                ? System.Threading.Volatile.Read(ref state.Snapshot)
                : null;
        }

        public static void EnsureSnapshot(Control control)
        {
            TopLevel? topLevel = TopLevel.GetTopLevel(control);
            if (topLevel is null)
                return;

            BackdropState? state = s_states.GetOrCreateValue(topLevel);
            TrackSubscriber(state, control);
            CleanupSubscribers(state);
            EnsureRendererSubscription(topLevel, state);

            double scaling = topLevel.RenderScaling;

            bool shouldCapture =
                state.Snapshot is null
                || !state.SnapshotScaling.Equals(scaling);

            if (shouldCapture)
                QueueCapture(topLevel, state);
        }

        public static void NotifySubscriberOnlyInvalidation(Control control)
        {
            TopLevel? topLevel = TopLevel.GetTopLevel(control);
            if (topLevel is null)
                return;

            if (!s_states.TryGetValue(topLevel, out BackdropState? state))
                return;

            if (!TryCalculateControlVisualBounds(control, topLevel, out Rect bounds))
                return;

            bounds = bounds.Inflate(4.0);
            long nowTicks = DateTime.UtcNow.Ticks;
            if (state.HasSubscriberOnlyDirtyRect && nowTicks - state.SubscriberOnlyDirtyTicksUtc < TimeSpan.FromMilliseconds(100).Ticks)
                state.SubscriberOnlyDirtyRect = state.SubscriberOnlyDirtyRect.Union(bounds);
            else
                state.SubscriberOnlyDirtyRect = bounds;

            state.HasSubscriberOnlyDirtyRect = true;
            state.SubscriberOnlyDirtyTicksUtc = nowTicks;
        }

        /// <summary>
        /// BibleStudy: the scaling the backdrop is drawn with. The backdrop is drawn on the CPU (a RenderTargetBitmap), on the UI thread, in every
        /// frame in which anything under the glass moves. A phone has 2.5 to 3.5 screen pixels per point: measured at the size of a Galaxy
        /// (412 × 915 points, scaling 2.625) one capture of the reading bar took 7 ms while the text scrolled and up to 18 ms while a sheet
        /// opened, on a fast desktop CPU. A fast phone keeps up, an older one (a friend's Galaxy, two or three years old) dropped every
        /// animation to a few frames a second.
        /// So the time of each capture is measured: while it stays within <see cref="CaptureBudgetMs"/>, every pixel is drawn (fast devices
        /// look as before); when it takes longer, the backdrop is drawn with fewer pixels, step by step (the cost shrinks with the square),
        /// down to one pixel per point, and goes back up when there is time again. The glass blurs and frosts its backdrop, so the fewer
        /// pixels hardly show. BIBLESTUDY_GLASSSCALE=&lt;n&gt; fixes the most pixels per point instead (to compare); 0 = always every pixel.
        /// </summary>
        private static double CaptureScaling(BackdropState state, double scaling)
        {
            if (s_fixedCaptureScaling is { } fixedCap)
                return fixedCap <= 0 || scaling <= fixedCap ? scaling : fixedCap;
            if (state.CaptureScaling <= 0 || state.CaptureScalingFor != scaling)
            {
                state.CaptureScaling = scaling;
                state.CaptureScalingFor = scaling;
                state.CaptureCostMs = 0;
                state.CaptureSamples = 0;
            }
            return state.CaptureScaling;
        }

        /// <summary>BibleStudy: what a capture may cost on the UI thread before the backdrop is drawn with fewer pixels (a frame at 120 Hz is 8.3 ms).</summary>
        internal static double CaptureBudgetMs = BibleStudy.App.AppPlatform.IsMobile ? 3.0 : 5.0;

        // BibleStudy: a phone at 120 Hz has 8.3 ms per frame; when even one pixel per point costs more than the budget (seen in the emulator:
        // ~4 ms), the backdrop may go down to 0.6 px per point (the glass blurs it anyway). Only where the budget is exceeded: fast devices keep every pixel.
        private static readonly double MinCaptureScaling = BibleStudy.App.AppPlatform.IsMobile ? 0.6 : 1.0;
        private const double CaptureScalingStep = 0.8;

        /// <summary>BibleStudy: takes the time of one capture that drew the backdrop and moves the scaling of the next ones (see CaptureScaling).</summary>
        private static void RecordCaptureCost(BackdropState state, double scaling, double ms)
        {
            if (s_fixedCaptureScaling is not null) return;
            // (a running mean of the last few captures: one slow frame, a garbage collection, does not change anything)
            state.CaptureCostMs = state.CaptureSamples == 0 ? ms : state.CaptureCostMs * 0.75 + ms * 0.25;
            state.CaptureSamples++;
            double current = state.CaptureScaling;
            if (state.CaptureSamples >= 4 && state.CaptureCostMs > CaptureBudgetMs && current > MinCaptureScaling)
            {
                // the pixels needed to fit the budget, at least one step down
                double fit = current * Math.Sqrt(CaptureBudgetMs / state.CaptureCostMs);
                SetCaptureScaling(state, Math.Max(MinCaptureScaling, Math.Min(current * CaptureScalingStep, fit)));
            }
            else if (state.CaptureSamples >= 60 && state.CaptureCostMs < CaptureBudgetMs * 0.3 && current < scaling)
            {
                // a step up costs 1/0.8² = 1.56 times as much: from below 30 % of the budget it stays below it
                SetCaptureScaling(state, Math.Min(scaling, current / CaptureScalingStep));
            }
        }

        private static void SetCaptureScaling(BackdropState state, double value)
        {
            state.CaptureScaling = value;
            state.CaptureCostMs = 0;
            state.CaptureSamples = 0;
            Console.WriteLine($"[glassdiag] backdrop drawn at {value:0.00} pixels per point");
        }

        private static readonly double? s_fixedCaptureScaling =
            double.TryParse(Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSSCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cs) && cs >= 0
                ? cs
                : null;

        /// <summary>BibleStudy (measuring): the pixels per point the backdrop of <paramref name="topLevel"/> is drawn with now (0 = not yet).</summary>
        public static double CurrentCaptureScaling(TopLevel topLevel) => s_states.TryGetValue(topLevel, out var st) ? st.CaptureScaling : 0;

        private static void CleanupSubscribers(BackdropState state)
        {
            for (int i = state.Subscribers.Count - 1; i >= 0; i--)
            {
                if (!state.Subscribers[i].TryGetTarget(out _))
                    state.Subscribers.RemoveAt(i);
            }
        }

        private static void QueueCapture(TopLevel topLevel, BackdropState state)
        {
            LiquidGlassDiagnostics.RecordCaptureQueueRequest();

            if (state.CaptureQueued)
            {
                LiquidGlassDiagnostics.RecordCaptureQueueCoalesced();
                return;
            }

            state.CaptureQueued = true;

            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(() => ScheduleCaptureOnNextFrame(topLevel, state), DispatcherPriority.Background);
                return;
            }

            ScheduleCaptureOnNextFrame(topLevel, state);
        }

        private static void ScheduleCaptureOnNextFrame(TopLevel topLevel, BackdropState state)
        {
            topLevel.RequestAnimationFrame(_ =>
            {
                state.CaptureQueued = false;
                Capture(topLevel, state);
            });
        }

        /// <summary>BibleStudy (frame probe): how many captures ran and how long they took, in total.</summary>
        static bool s_captureFailureLogged;
        public static int ProbeCaptures;
        public static double ProbeCaptureMs;
        public static int ProbeRedraws, ProbeKept;
        /// <summary>BibleStudy (frame probe): of the capture time, drawing the visuals and copying/hashing the pixels; the last clip and its parts.</summary>
        public static double ProbeDrawMs, ProbeCopyMs;
        public static string ProbeClip = "";

        private static void Capture(TopLevel topLevel, BackdropState state)
        {
            long probeStart = System.Diagnostics.Stopwatch.GetTimestamp();
            try { CaptureCore(topLevel, state); }
            catch (Exception ex)
            {
                // BibleStudy: a capture that fails (seen on the iPhone: the glass never got its backdrop) is written to errors.log once,
                // so it can be found; the glass then stays dense frosted glass (LiquidGlassDrawOperation.DrawBackdropNotReady)
                Console.WriteLine("[glassdiag] capture failed: " + ex);
                if (!s_captureFailureLogged) { s_captureFailureLogged = true; BibleStudy.App.ErrorLog.Write(new InvalidOperationException("Liquid glass: capturing the backdrop failed", ex)); }
            }
            finally { ProbeCaptures++; ProbeCaptureMs += System.Diagnostics.Stopwatch.GetElapsedTime(probeStart).TotalMilliseconds; }
        }

        private static void CaptureCore(TopLevel topLevel, BackdropState state)
        {
            if (IsCapturing)
            {
                LiquidGlassDiagnostics.RecordCaptureSkippedReentrant();
                return;
            }

            LiquidGlassDiagnostics.RecordCaptureStarted();

            CleanupSubscribers(state);
            if (state.Subscribers.Count == 0)
            {
                LiquidGlassDiagnostics.RecordCaptureSkippedNoSubscribers();
                DetachRendererSubscription(state);
                DisposeAllSnapshots(state);
                state.ScratchBitmap?.Dispose();
                state.ScratchBitmap = null;
                return;
            }

            double scaling = topLevel.RenderScaling;
            BackdropClip clip = CalculateBackdropClip(topLevel, state, scaling);
            if (clip.DipRect.Width <= 0 || clip.DipRect.Height <= 0)
            {
                LiquidGlassDiagnostics.RecordCaptureSkippedEmptyClip();
                return;
            }

            // BibleStudy: the backdrop may be drawn with fewer pixels than the screen has (phones, see CaptureScaling); the snapshot then
            // covers the same place on the screen, each of its pixels standing for deviceScale screen pixels
            double captureScaling = Math.Min(CaptureScaling(state, scaling), PixelsNeeded(topLevel, state, scaling));
            long costStart = System.Diagnostics.Stopwatch.GetTimestamp();
            double deviceScale = scaling / captureScaling;
            PixelSize pixelSize = deviceScale == 1.0
                ? clip.PixelRect.Size
                : new PixelSize(Math.Max(1, (int)Math.Ceiling(clip.PixelRect.Width / deviceScale)), Math.Max(1, (int)Math.Ceiling(clip.PixelRect.Height / deviceScale)));
            state.LastClipRect = clip.DipRect;
            state.HasLastClipRect = true;

            s_captureDepth++;
            try
            {
                Vector dpi = new(96 * captureScaling, 96 * captureScaling);
                if (state.ScratchBitmap is null || state.ScratchBitmap.PixelSize != pixelSize || state.ScratchBitmap.Dpi != dpi || !state.SnapshotScaling.Equals(scaling))
                {
                    state.ScratchBitmap?.Dispose();
                    state.ScratchBitmap = new RenderTargetBitmap(pixelSize, dpi);
                    LiquidGlassDiagnostics.RecordScratchBitmapRecreated();
                }

                long nowTicks = DateTime.UtcNow.Ticks;
                HashSet<Visual> excludedRoots = GetExcludedRoots(topLevel, state);
                long drawStart = System.Diagnostics.Stopwatch.GetTimestamp();
                LiquidGlassVisualRenderer.Scaling = captureScaling;
                RenderVisualWithClip(state.ScratchBitmap, topLevel, clip.DipRect, excludedRoots, clip.Parts);
                ProbeDrawMs += System.Diagnostics.Stopwatch.GetElapsedTime(drawStart).TotalMilliseconds;
                ProbeClip = $"{clip.PixelRect.Width}x{clip.PixelRect.Height} px at {captureScaling:0.##}, parts {string.Join(" ", (clip.Parts ?? []).Select(r => $"{r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}"))}";

                PixelPoint originInPixels = clip.PixelRect.Position;

                LiquidGlassBackdropSnapshot? currentSnapshot = System.Threading.Volatile.Read(ref state.Snapshot);
                bool isSameConfig =
                    currentSnapshot is not null
                    && state.SnapshotScaling.Equals(scaling)
                    && state.SnapshotPixelSize == pixelSize
                    && state.SnapshotOriginInPixels == originInPixels;

                bool forcePublish = state.ForcePublishNextCapture;
                state.ForcePublishNextCapture = false;

                long copyStart = System.Diagnostics.Stopwatch.GetTimestamp();
                (SKImage? snapshotImage, ulong hash) = CreateSkImageWithHash(state.ScratchBitmap, isSameConfig && !forcePublish, state.SnapshotHash);
                ProbeCopyMs += System.Diagnostics.Stopwatch.GetElapsedTime(copyStart).TotalMilliseconds;
                RecordCaptureCost(state, scaling, System.Diagnostics.Stopwatch.GetElapsedTime(costStart).TotalMilliseconds);

                if (!forcePublish && isSameConfig && state.SnapshotHash == hash)
                {
                    state.LastCaptureTicksUtc = nowTicks;
                    LiquidGlassDiagnostics.RecordCaptureSkippedByHash();
                    return;
                }

                if (snapshotImage is null)
                    return;

                LiquidGlassBackdropSnapshot snapshot = new(snapshotImage, originInPixels, pixelSize, captureScaling, deviceScale);
                state.SnapshotHash = hash;
                state.SnapshotPixelSize = pixelSize;
                state.SnapshotOriginInPixels = originInPixels;
                state.SnapshotScaling = scaling;
                state.LastCaptureTicksUtc = nowTicks;

                // Publish the new snapshot before disposing the old one. Disposing first can leave a short
                // window where the render thread observes a disposed snapshot and falls back to a white fill.
                System.Threading.Volatile.Write(ref state.Snapshot, snapshot);
                currentSnapshot?.RequestDispose();
                LiquidGlassDiagnostics.RecordCapturePublished();
            }
            finally
            {
                s_captureDepth--;
            }

            InvalidateChangedSubscribers(topLevel, state);
        }

        // BibleStudy: what each piece of glass saw in the last snapshot it was drawn with (its place and a hash of the pixels behind it)
        private static readonly ConditionalWeakTable<Control, StrongBox<ulong>> s_seen = new();

        /// <summary>
        /// BibleStudy: a new snapshot is taken whenever anything under any glass changes (text scrolling under the reading bar), but only the
        /// pieces of glass whose own part of it changed need to draw again. The rest keep the picture they drew (the same pixels), so the
        /// top bar does not run its whole glass pipeline (blur, lens, rim, shadow) in every frame while the reader scrolls.
        /// BIBLESTUDY_GLASSALL=1 draws every piece again, as before (to compare).
        /// </summary>
        private static void InvalidateChangedSubscribers(TopLevel topLevel, BackdropState state)
        {
            LiquidGlassBackdropSnapshot? snapshot = System.Threading.Volatile.Read(ref state.Snapshot);
            if (s_invalidateAll || snapshot is null) { InvalidateSubscribers(state); return; }
            SKPixmap? pixmap = null;
            try { pixmap = snapshot.Image.PeekPixels(); } catch { }
            if (pixmap is null) { InvalidateSubscribers(state); return; }
            using (pixmap)
            {
                for (int i = state.Subscribers.Count - 1; i >= 0; i--)
                {
                    if (!state.Subscribers[i].TryGetTarget(out Control? control))
                    {
                        state.Subscribers.RemoveAt(i);
                        continue;
                    }
                    ulong hash = TryCalculateControlBackdropBounds(control, topLevel, out Rect bounds)
                        ? RegionHash(pixmap, bounds, snapshot.Scaling, snapshot.OriginInPixels.X / snapshot.DeviceScale, snapshot.OriginInPixels.Y / snapshot.DeviceScale)
                        : 0;
                    // hash 0: the glass has no place on the screen (hidden, not laid out yet, a sheet that is closed). It is told once and then
                    // left alone: telling it in every capture made it ask for a frame, which asked for a capture, which told it again, so the
                    // phone (whose sheets keep glass that is not shown) drew the whole window in every frame while nobody touched it.
                    StrongBox<ulong> seen = s_seen.GetValue(control, _ => new StrongBox<ulong>(1));
                    if (seen.Value == hash)
                    {
                        ProbeKept++;
                        continue;
                    }
                    ProbeRedraws++;
                    seen.Value = hash;
                    control.InvalidateVisual();
                    LiquidGlassDiagnostics.RecordSubscriberInvalidation();
                }
            }
        }

        private static readonly bool s_invalidateAll = Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSALL") == "1";

        /// <summary>A hash of the snapshot pixels inside <paramref name="bounds"/> (and of the place itself); 0 if it cannot tell.</summary>
        private static unsafe ulong RegionHash(SKPixmap pixmap, Rect bounds, double scaling, double originX, double originY)
        {
            // (in the pixels of the snapshot: scaling is its own, the origin the place of the snapshot on the screen in its pixels)
            int left = (int)Math.Floor(bounds.X * scaling - originX), top = (int)Math.Floor(bounds.Y * scaling - originY);
            int right = (int)Math.Ceiling(bounds.Right * scaling - originX), bottom = (int)Math.Ceiling(bounds.Bottom * scaling - originY);
            ulong h = 14695981039346656037UL;
            static ulong Mix(ulong h, ulong v) { h ^= v; h *= 0x100000001B3UL; return h ^ (h >> 29); }
            h = Mix(h, (ulong)(uint)left | ((ulong)(uint)top << 32));
            h = Mix(h, (ulong)(uint)right | ((ulong)(uint)bottom << 32));
            h = Mix(h, (ulong)BitConverter.DoubleToInt64Bits(bounds.Width * 1000 + bounds.Height));
            int x0 = Math.Max(0, left), y0 = Math.Max(0, top), x1 = Math.Min(pixmap.Width, right), y1 = Math.Min(pixmap.Height, bottom);
            if (x1 <= x0 || y1 <= y0 || pixmap.BytesPerPixel != 4) return h == 0 ? 1 : h;
            byte* basePtr = (byte*)pixmap.GetPixels();
            if (basePtr == null) return 0;
            int rowBytes = pixmap.RowBytes;
            // (four independent lanes: one chain of multiplications waited for each step before; this runs over every piece of glass in
            // every capture while text scrolls under it)
            ulong a = h, b = h ^ 0x9E3779B97F4A7C15UL, c = h ^ 0xC2B2AE3D27D4EB4FUL, d = h ^ 0x165667B19E3779F9UL;
            for (int y = y0; y < y1; y++)
            {
                ulong* row = (ulong*)((uint*)(basePtr + (long)y * rowBytes) + x0);
                int n = x1 - x0, pairs = n >> 1, k = 0;
                for (; k + 3 < pairs; k += 4)
                {
                    a = Mix(a, row[k]); b = Mix(b, row[k + 1]); c = Mix(c, row[k + 2]); d = Mix(d, row[k + 3]);
                }
                for (; k < pairs; k++) a = Mix(a, row[k]);
                if ((n & 1) != 0) b = Mix(b, ((uint*)row)[n - 1]);
                c = Mix(c, (ulong)y);
            }
            h = Mix(Mix(Mix(Mix(h, a), b), c), d);
            return h == 0 ? 1 : h;
        }

        private static void EnsureRendererSubscription(TopLevel topLevel, BackdropState state)
        {
            if (state.SceneInvalidatedDelegate is not null)
                return;

            object? renderer = GetRenderer(topLevel);
            if (renderer is null)
                return;

            EventInfo? evt = renderer.GetType().GetEvent("SceneInvalidated", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (evt is null)
                return;

            EventHandler<SceneInvalidatedEventArgs> handler = (_, args) =>
            {
                LiquidGlassDiagnostics.RecordRendererInvalidation();

                if (IsCapturing)
                    return;

                if (!topLevel.IsVisible)
                    return;

                bool hasDirtyRect = TryGetDirtyRect(args, out Rect dirtyRect);
                if (hasDirtyRect)
                    LiquidGlassDiagnostics.RecordDirtyRectAvailable();
                else
                    LiquidGlassDiagnostics.RecordDirtyRectUnavailable();

                Dispatcher.UIThread.Post(() =>
                {
                    if (IsCapturing)
                        return;

                    if (!topLevel.IsVisible)
                        return;

                    if (!s_states.TryGetValue(topLevel, out BackdropState? current) || !ReferenceEquals(current, state))
                        return;

                    CleanupSubscribers(state);
                    if (state.Subscribers.Count == 0)
                    {
                        DetachRendererSubscription(state);
                        DisposeAllSnapshots(state);
                        state.ScratchBitmap?.Dispose();
                        state.ScratchBitmap = null;
                        return;
                    }

                    // If the required clip (inflated by blur/refraction) grows beyond the last capture,
                    // don't wait for the cadence timer — otherwise interactive slider drags can render
                    // with an undersized snapshot and appear to "shift" as the blur kernel clamps.
                    double scaling = topLevel.RenderScaling;
                    BackdropClip desiredClip = CalculateBackdropClip(topLevel, state, scaling);
                    bool needsClipGrowthCapture =
                        desiredClip.DipRect.Width > 0
                        && desiredClip.DipRect.Height > 0
                        && (!state.HasLastClipRect || !RectContains(state.LastClipRect, desiredClip.DipRect));

                    long nowTicks = DateTime.UtcNow.Ticks;
                    if (!needsClipGrowthCapture && nowTicks - state.LastCaptureTicksUtc < s_minCaptureIntervalTicks)
                    {
                        LiquidGlassDiagnostics.RecordCaptureSkippedByCadence();
                        return;
                    }

                    bool forcePublishNextCapture = false;
                    if (!needsClipGrowthCapture && hasDirtyRect && state.HasLastClipRect)
                    {
                        if (!dirtyRect.Intersects(state.LastClipRect))
                        {
                            LiquidGlassDiagnostics.RecordCaptureSkippedByDirtyRect();
                            return;
                        }

                        if (IsKnownSubscriberOnlyDirtyRect(state, dirtyRect, nowTicks))
                        {
                            LiquidGlassDiagnostics.RecordCaptureSkippedByDirtyRect();
                            return;
                        }

                        forcePublishNextCapture = true;
                    }

                    if (forcePublishNextCapture)
                        state.ForcePublishNextCapture = true;

                    QueueCapture(topLevel, state);
                }, DispatcherPriority.Background);
            };

            state.Renderer = renderer;
            state.SceneInvalidatedEvent = evt;
            state.SceneInvalidatedDelegate = handler;
            evt.AddEventHandler(renderer, handler);
        }

        private static void DetachRendererSubscription(BackdropState state)
        {
            if (state.Renderer is null || state.SceneInvalidatedEvent is null || state.SceneInvalidatedDelegate is null)
            {
                state.Renderer = null;
                state.SceneInvalidatedEvent = null;
                state.SceneInvalidatedDelegate = null;
                return;
            }

            state.SceneInvalidatedEvent.RemoveEventHandler(state.Renderer, state.SceneInvalidatedDelegate);
            state.Renderer = null;
            state.SceneInvalidatedEvent = null;
            state.SceneInvalidatedDelegate = null;
        }

        private static bool RectContains(Rect outer, Rect inner)
        {
            return inner.X >= outer.X
                   && inner.Y >= outer.Y
                   && inner.Right <= outer.Right
                   && inner.Bottom <= outer.Bottom;
        }

        private static bool IsKnownSubscriberOnlyDirtyRect(BackdropState state, Rect dirtyRect, long nowTicks)
        {
            if (!state.HasSubscriberOnlyDirtyRect)
                return false;

            if (nowTicks - state.SubscriberOnlyDirtyTicksUtc > TimeSpan.FromMilliseconds(100).Ticks)
            {
                state.HasSubscriberOnlyDirtyRect = false;
                state.SubscriberOnlyDirtyRect = default;
                state.SubscriberOnlyDirtyTicksUtc = 0;
                return false;
            }

            if (!RectContains(state.SubscriberOnlyDirtyRect, dirtyRect))
                return false;

            state.HasSubscriberOnlyDirtyRect = false;
            state.SubscriberOnlyDirtyRect = default;
            state.SubscriberOnlyDirtyTicksUtc = 0;
            return true;
        }

        private static BackdropClip CalculateBackdropClip(TopLevel topLevel, BackdropState state, double scaling)
        {
            Rect? union = null;
            TopLevel root = topLevel;
            Rect clientRect = new(topLevel.ClientSize);
            List<Rect> parts = new();

            for (int i = state.Subscribers.Count - 1; i >= 0; i--)
            {
                if (!state.Subscribers[i].TryGetTarget(out Control? control))
                {
                    state.Subscribers.RemoveAt(i);
                    continue;
                }

                if (!TryCalculateControlBackdropBounds(control, root, out Rect globalBounds))
                    continue;

                union = union is null ? globalBounds : union.Value.Union(globalBounds);
                Rect part = globalBounds.Intersect(clientRect);
                if (part.Width > 0 && part.Height > 0) parts.Add(part);
            }

            if (union is null)
                return default;

            Rect clip = union.Value.Intersect(clientRect);
            if (clip.Width <= 0 || clip.Height <= 0)
                return default;

            // Snap to pixel grid to keep shader sampling stable and avoid shimmering on fractional DPI.
            int pixelLeft = (int)Math.Floor(clip.X * scaling);
            int pixelTop = (int)Math.Floor(clip.Y * scaling);
            int pixelRight = (int)Math.Ceiling(clip.Right * scaling);
            int pixelBottom = (int)Math.Ceiling(clip.Bottom * scaling);
            PixelRect pixelRect = new(new PixelPoint(pixelLeft, pixelTop), new PixelPoint(pixelRight, pixelBottom));

            Rect dipRect = new(
                pixelRect.X / scaling,
                pixelRect.Y / scaling,
                pixelRect.Width / scaling,
                pixelRect.Height / scaling);

            return new BackdropClip(dipRect, pixelRect, MergeOverlapping(parts));
        }

        // BibleStudy: the glass pieces are often far apart (the tab bar at the top, the reading bar at the bottom), and their union is
        // almost the whole window. Drawing only the pieces (each with its margin for blur and refraction) instead of everything between
        // them cut the work of each capture to a fraction while text scrolls under the glass (measured: 4–6 ms per frame, 50–65 fps on a
        // 280 Hz screen). Overlapping pieces are joined, so nothing is drawn twice.
        private static List<Rect> MergeOverlapping(List<Rect> parts)
        {
            var merged = new List<Rect>(parts);
            for (bool again = true; again;)
            {
                again = false;
                for (int i = 0; i < merged.Count && !again; i++)
                    for (int j = i + 1; j < merged.Count; j++)
                    {
                        if (!merged[i].Inflate(1).Intersects(merged[j])) continue;
                        merged[i] = merged[i].Union(merged[j]);
                        merged.RemoveAt(j);
                        again = true;
                        break;
                    }
            }
            return merged;
        }

        private static bool TryCalculateControlBackdropBounds(Control control, TopLevel root, out Rect bounds)
        {
            bounds = default;

            if (!TryCalculateControlVisualBounds(control, root, out Rect globalBounds))
                return false;

            // Inflate by an approximate sampling margin (blur + refraction). We scale the inflation
            // by the visual's render transform to keep it conservative for interactive transforms.
            double localInflate = GetBackdropInflate(control);
            TransformedBounds? transformed = control.GetTransformedBounds();
            if (transformed is null)
                return false;

            double scaleX = Math.Sqrt(transformed.Value.Transform.M11 * transformed.Value.Transform.M11 + transformed.Value.Transform.M21 * transformed.Value.Transform.M21);
            double scaleY = Math.Sqrt(transformed.Value.Transform.M12 * transformed.Value.Transform.M12 + transformed.Value.Transform.M22 * transformed.Value.Transform.M22);
            double inflateX = localInflate * Math.Max(1.0, scaleX);
            double inflateY = localInflate * Math.Max(1.0, scaleY);

            bounds = globalBounds.Inflate(new Thickness(inflateX, inflateY));
            return true;
        }

        private static bool TryCalculateControlVisualBounds(Control control, TopLevel root, out Rect bounds)
        {
            bounds = default;

            if (!control.IsVisible || control.Bounds.Width <= 0 || control.Bounds.Height <= 0)
                return false;

            if (!ReferenceEquals(TopLevel.GetTopLevel(control), root))
                return false;

            TransformedBounds? transformed = control.GetTransformedBounds();
            if (transformed is null)
                return false;

            bounds = transformed.Value.Bounds.TransformToAABB(transformed.Value.Transform);
            return true;
        }

        private readonly struct BackdropClip
        {
            public BackdropClip(Rect dipRect, PixelRect pixelRect, List<Rect>? parts = null)
            {
                DipRect = dipRect;
                PixelRect = pixelRect;
                Parts = parts;
            }

            public List<Rect>? Parts { get; }

            public Rect DipRect { get; }

            public PixelRect PixelRect { get; }
        }

        // BIBLESTUDY_GLASSWIDE=1: the wide margin and every pixel as on the PC (to compare)
        private static readonly bool s_tightMargin = BibleStudy.App.AppPlatform.IsMobile && Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSWIDE") != "1";

        /// <summary>
        /// BibleStudy (phones): the pixels per point a backdrop needs that is blurred anyway. A blur of 6 points (the bottom bar) leaves
        /// nothing of 3 pixels per point, but drawing, copying, sending to the graphics card and blurring them cost time in every scroll
        /// frame. Six pixels per blur radius keep the picture the same; the sharpest glass on the screen decides, clear glass keeps every pixel.
        /// </summary>
        private static double PixelsNeeded(TopLevel topLevel, BackdropState state, double scaling)
        {
            if (!s_tightMargin) return scaling;
            double blur = double.MaxValue;
            foreach (WeakReference<Control> reference in state.Subscribers)
            {
                if (!reference.TryGetTarget(out Control? control) || !TryCalculateControlVisualBounds(control, topLevel, out _)) continue;
                if (control is not LiquidGlassSurface surface) return scaling;
                blur = Math.Min(blur, surface.BlurRadius);
            }
            return blur is <= 0 or double.MaxValue ? scaling : Math.Min(scaling, Math.Max(1.0, 6.0 / blur));
        }

        private static double GetBackdropInflate(Control control)
        {
            // Conservative but small default: enough for 2 DIP blur + 24 DIP refraction.
            const double minInflate = 32.0;

            switch (control)
            {
                case LiquidGlassSurface surface:
                    // Blur is applied as a Gaussian (sigma ~= BlurRadius), so sampling reaches ~3*sigma.
                    double zoomValue = surface.BackdropZoom;
                    if (zoomValue <= 0.0005 || double.IsNaN(zoomValue) || double.IsInfinity(zoomValue))
                        zoomValue = 1.0;

                    double zoom = Clamp(zoomValue, 0.1, 10.0);

                    // BackdropTransform can shift sampling outside the visible bounds (offset / zoom),
                    // and zoom < 1 expands the sampled region further beyond the control bounds.
                    Vector offset = surface.BackdropOffset;
                    double offsetMargin = Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) / zoom;

                    double zoomOutMargin = 0.0;
                    if (zoom < 1.0)
                    {
                        double halfMaxSize = Math.Max(surface.Bounds.Width, surface.Bounds.Height) * 0.5;
                        zoomOutMargin = (1.0 / zoom - 1.0) * halfMaxSize;
                    }

                    // Chromatic aberration can sample up to ~2x refractionAmount in the worst case,
                    // so capture a wider border to avoid clamping artifacts.
                    double refractionMargin = Math.Abs(surface.RefractionAmount) * (surface.ChromaticAberration ? 2.0 : 1.0);

                    // BibleStudy (phones): the lens bends inward, so it sees hardly anything beyond the rim of the glass: at most 0.31 of the
                    // corner radius, on the far side of a short piece (worked out from the shader for our proportions, see NewGlass).
                    // The margin above was drawn for nothing: the bottom bar captured three times its own height in every scroll frame.
                    double radius = surface.CornerRadius.TopLeft;
                    if (s_tightMargin && radius > 0 && surface.CornerRadius.IsUniform && radius * 2 <= Math.Min(surface.Bounds.Width, surface.Bounds.Height) + 0.5
                        && surface.RefractionAmount >= 0 && surface.RefractionAmount <= radius * 1.71 && surface.RefractionHeight <= radius * 0.56)
                        return radius * 0.32 + surface.BlurRadius * 3.0 + 6.0 + offsetMargin + zoomOutMargin;

                    return Math.Max(
                        minInflate,
                        refractionMargin + surface.BlurRadius * 3.0 + 6.0 + offsetMargin + zoomOutMargin);
                default:
                    return minInflate;
            }
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        private static HashSet<Visual> GetExcludedRoots(TopLevel topLevel, BackdropState state)
        {
            HashSet<Visual> excluded = new();

            for (int i = state.Subscribers.Count - 1; i >= 0; i--)
            {
                if (!state.Subscribers[i].TryGetTarget(out Control? control))
                    continue;

                if (!control.IsVisible)
                    continue;

                if (!ReferenceEquals(TopLevel.GetTopLevel(control), topLevel))
                    continue;

                excluded.Add(control);
            }

            return excluded;
        }

        private static bool TryGetDirtyRect(object args, out Rect dirtyRect)
        {
            dirtyRect = default;
            if (args is null)
                return false;

            if (s_dirtyRectProperty is null || s_dirtyRectProperty.DeclaringType != args.GetType())
            {
                s_dirtyRectProperty = args.GetType().GetProperty(
                    "DirtyRect",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }

            if (s_dirtyRectProperty?.PropertyType != typeof(Rect))
                return false;

            if (s_dirtyRectProperty.GetValue(args) is not Rect value)
                return false;

            dirtyRect = value;
            return true;
        }

        private static object? GetRenderer(TopLevel topLevel)
        {
            if (s_topLevelRendererProperty is null)
            {
                s_topLevelRendererProperty = typeof(TopLevel).GetProperty(
                    "Renderer",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }

            return s_topLevelRendererProperty?.GetValue(topLevel);
        }

        private static void RenderVisualWithClip(RenderTargetBitmap target, Visual visual, Rect clipRect, ISet<Visual>? excludedRoots, List<Rect>? parts)
        {
            using DrawingContext ctx = target.CreateDrawingContext();
            if (parts is null || parts.Count <= 1)
            {
                LiquidGlassVisualRenderer.Render(ctx, visual, clipRect, excludedRoots);
                return;
            }
            foreach (Rect part in parts)
                LiquidGlassVisualRenderer.Render(ctx, visual, clipRect, excludedRoots, part);
        }

        private static void TrackSubscriber(BackdropState state, Control control)
        {
            for (int i = state.Subscribers.Count - 1; i >= 0; i--)
            {
                if (!state.Subscribers[i].TryGetTarget(out Control? existing))
                {
                    state.Subscribers.RemoveAt(i);
                    continue;
                }

                if (ReferenceEquals(existing, control))
                    return;
            }

            state.Subscribers.Add(new WeakReference<Control>(control));
        }

        private static void DisposeAllSnapshots(BackdropState state)
        {
            System.Threading.Volatile.Read(ref state.Snapshot)?.RequestDispose();

            state.SnapshotHash = 0;
            state.SnapshotPixelSize = default;
            state.SnapshotOriginInPixels = default;
            state.SnapshotScaling = 0;
            System.Threading.Volatile.Write(ref state.Snapshot, null);
            state.HasLastClipRect = false;
            state.LastClipRect = default;
            state.ForcePublishNextCapture = false;
            state.HasSubscriberOnlyDirtyRect = false;
            state.SubscriberOnlyDirtyRect = default;
            state.SubscriberOnlyDirtyTicksUtc = 0;
        }

        private static void InvalidateSubscribers(BackdropState state)
        {
            for (int i = state.Subscribers.Count - 1; i >= 0; i--)
            {
                if (!state.Subscribers[i].TryGetTarget(out Control? control))
                {
                    state.Subscribers.RemoveAt(i);
                    continue;
                }

                control.InvalidateVisual();
                LiquidGlassDiagnostics.RecordSubscriberInvalidation();
            }
        }

        private static (SKImage? image, ulong hash) CreateSkImageWithHash(Bitmap bitmap, bool isSameConfig, ulong previousHash)
        {
            PixelFormat format = bitmap.Format ?? throw new NotSupportedException("Bitmap pixel format is not readable.");
            AlphaFormat alpha = bitmap.AlphaFormat ?? throw new NotSupportedException("Bitmap alpha format is not readable.");

            SKColorType colorType = format == PixelFormat.Bgra8888 ? SKColorType.Bgra8888 :
                format == PixelFormat.Rgba8888 ? SKColorType.Rgba8888 :
                throw new NotSupportedException($"Unsupported pixel format: {format}");

            SKAlphaType alphaType = alpha == AlphaFormat.Premul ? SKAlphaType.Premul :
                alpha == AlphaFormat.Unpremul ? SKAlphaType.Unpremul :
                SKAlphaType.Unpremul;

            SKImageInfo info = new(bitmap.PixelSize.Width, bitmap.PixelSize.Height, colorType, alphaType);

            if (isSameConfig)
            {
                // The fingerprint intentionally samples an 8x8 grid. For unchanged static scenes this avoids
                // copying the full rendered backdrop just to discover that the current snapshot is still valid.
                ulong sampledHash = ComputeBackdropHash(bitmap, info.BytesPerPixel, info.Width, info.Height);
                if (sampledHash == previousHash)
                    return (null, sampledHash);

                return (CreateSkImageFromBitmap(bitmap, info), sampledHash);
            }

            return CreateSkImageWithHashFromFullCopy(bitmap, info);
        }

        private static (SKImage? image, ulong hash) CreateSkImageWithHashFromFullCopy(Bitmap bitmap, SKImageInfo info)
        {
            int rowBytes = info.Width * info.BytesPerPixel;
            int length = rowBytes * info.Height;
            byte[]? bytes = ArrayPool<byte>.Shared.Rent(length);

            unsafe
            {
                fixed (byte* ptr = bytes)
                {
                    bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), (IntPtr)ptr, length, rowBytes);
                    LiquidGlassDiagnostics.RecordFullBitmapCopy(length);
                }
            }

            try
            {
                ulong hash = ComputeBackdropHash(bytes, rowBytes, info.Width, info.Height);
                return (SKImage.FromPixelCopy(info, bytes, rowBytes), hash);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(bytes);
            }
        }

        private static SKImage? CreateSkImageFromBitmap(Bitmap bitmap, SKImageInfo info)
        {
            // one copy straight into the memory of the image (it was two: into a buffer, then into the image)
            int rowBytes = info.Width * info.BytesPerPixel;
            int length = rowBytes * info.Height;
            SKData data = SKData.Create(length);
            bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), data.Data, length, rowBytes);
            LiquidGlassDiagnostics.RecordFullBitmapCopy(length);
            SKImage? image = SKImage.FromPixels(info, data, rowBytes);
            data.Dispose();
            return image;
        }

        private static ulong ComputeBackdropHash(Bitmap bitmap, int bytesPerPixel, int width, int height)
        {
            const ulong fnvOffset = 14695981039346656037UL;
            const ulong fnvPrime = 1099511628211UL;

            ulong hash = fnvOffset;
            const int samplesX = 8;
            const int samplesY = 8;
            int maxX = Math.Max(1, width) - 1;
            int maxY = Math.Max(1, height) - 1;
            int rowBytes = width * bytesPerPixel;

            byte[]? row = ArrayPool<byte>.Shared.Rent(rowBytes);
            try
            {
                unsafe
                {
                    fixed (byte* ptr = row)
                    {
                        for (int sy = 0; sy < samplesY; sy++)
                        {
                            int y = samplesY == 1 ? 0 : (int)((long)sy * maxY / (samplesY - 1));
                            bitmap.CopyPixels(new PixelRect(0, y, width, 1), (IntPtr)ptr, rowBytes, rowBytes);
                            LiquidGlassDiagnostics.RecordSampledHash(rowBytes);

                            for (int sx = 0; sx < samplesX; sx++)
                            {
                                int x = samplesX == 1 ? 0 : (int)((long)sx * maxX / (samplesX - 1));
                                int offset = x * bytesPerPixel;

                                for (int i = 0; i < bytesPerPixel; i++)
                                    hash = (hash ^ row[offset + i]) * fnvPrime;
                            }
                        }
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(row);
            }

            hash = (hash ^ (ulong)width) * fnvPrime;
            hash = (hash ^ (ulong)height) * fnvPrime;
            return hash;
        }

        private static ulong ComputeBackdropHash(byte[] bytes, int rowBytes, int width, int height)
        {
            // Fast, stable “good enough” fingerprint (8x8 samples) to avoid redundant invalidations.
            const ulong fnvOffset = 14695981039346656037UL;
            const ulong fnvPrime = 1099511628211UL;

            ulong hash = fnvOffset;
            const int samplesX = 8;
            const int samplesY = 8;
            int maxX = Math.Max(1, width) - 1;
            int maxY = Math.Max(1, height) - 1;

            for (int sy = 0; sy < samplesY; sy++)
            {
                int y = samplesY == 1 ? 0 : (int)((long)sy * maxY / (samplesY - 1));
                int row = y * rowBytes;

                for (int sx = 0; sx < samplesX; sx++)
                {
                    int x = samplesX == 1 ? 0 : (int)((long)sx * maxX / (samplesX - 1));
                    int offset = row + x * 4;

                    for (int i = 0; i < 4; i++)
                    {
                        hash = (hash ^ bytes[offset + i]) * fnvPrime;
                    }
                }
            }

            hash = (hash ^ (ulong)width) * fnvPrime;
            hash = (hash ^ (ulong)height) * fnvPrime;
            return hash;
        }
    }
}
