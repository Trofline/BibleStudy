using System;
using System.Collections.Generic;
using SkiaSharp;

namespace LiquidGlassAvaloniaUI
{
    /// <summary>
    /// BibleStudy: keeps the finished pixels of a glass part (lens, rim, shadow) and puts them back while nothing about it changed.
    /// The compositor draws a piece of glass again in every frame in which anything under it moves (text scrolling under the reading
    /// bar), and each time it ran the whole glass pipeline (blur, lens shader, rim, shadow), although the result was the same.
    /// The part is drawn once into its own picture at the exact device position (the same transform, shifted by whole pixels only), then
    /// copied pixel for pixel: the look does not change. Anything that differs (the transform, the size, the settings, the backdrop
    /// snapshot of a lens) draws it anew. BIBLESTUDY_GLASSCACHE=0 turns it off, to compare.
    /// </summary>
    internal static class LiquidGlassLayerCache
    {
        private static readonly bool s_off = Environment.GetEnvironmentVariable("BIBLESTUDY_GLASSCACHE") == "0";
        private const int Capacity = 96;
        private const int MaxPixels = 1600 * 1200;

        internal readonly record struct Key(int Kind, long Id, LiquidGlassDrawParameters Parameters, float W, float H,
            float M0, float M1, float M2, float M3, float M4, float M5, float M6, float M7, float M8, GRContext? Gr);

        private sealed class Entry
        {
            public SKImage Image = null!;
            public int X, Y;
            public long Used;
        }

        private static readonly Dictionary<Key, Entry> s_entries = new();
        private static readonly List<KeyValuePair<Key, Entry>> s_evict = new(Capacity + 1);
        private static readonly object s_lock = new();
        private static long s_clock;
        public static int Hits, Misses;

        /// <summary>Draws <paramref name="render"/> through the cache; false if it cannot (then the caller draws directly).</summary>
        public static bool Draw(SKCanvas canvas, GRContext? gr, int kind, long id, in LiquidGlassDrawParameters parameters, SKSize size, SKRect localBounds, Action<SKCanvas, SKPointI> render)
        {
            if (s_off)
                return false;
            SKMatrix m = canvas.TotalMatrix;
            if (m.Persp0 != 0 || m.Persp1 != 0 || m.Persp2 != 1)
                return false;
            SKRect device = m.MapRect(localBounds);
            int x = (int)Math.Floor(device.Left), y = (int)Math.Floor(device.Top);
            int w = (int)Math.Ceiling(device.Right) - x, h = (int)Math.Ceiling(device.Bottom) - y;
            if (w <= 0 || h <= 0 || (long)w * h > MaxPixels)
                return false;

            Key key = new(kind, id, parameters, size.Width, size.Height, m.ScaleX, m.SkewX, m.TransX, m.SkewY, m.ScaleY, m.TransY, m.Persp0, m.Persp1, m.Persp2, gr);
            Entry? entry;
            lock (s_lock)
            {
                if (s_entries.TryGetValue(key, out entry))
                {
                    entry.Used = ++s_clock;
                    Hits++;
                }
            }

            if (entry is null)
            {
                SKImageInfo info = new(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
                using SKSurface? surface = gr is not null ? SKSurface.Create(gr, false, info) : SKSurface.Create(info);
                if (surface is null)
                    return false;
                SKCanvas c = surface.Canvas;
                c.Clear(SKColors.Transparent);
                SKMatrix shifted = m;
                shifted.TransX -= x;
                shifted.TransY -= y;
                c.SetMatrix(shifted);
                render(c, new SKPointI(x, y));   // (the part is told the shift, if it needs to know where it really is on the screen)
                // (no flush on the graphics card: the picture is drawn with the same context, which keeps the order of the work by itself.
                // A flush per piece of glass sent the work to the card up to a dozen times per frame while text scrolled under the bars)
                if (gr is null) c.Flush();
                SKImage? image = surface.Snapshot();
                if (image is null)
                    return false;
                entry = new Entry { Image = image, X = x, Y = y };
                lock (s_lock)
                {
                    Misses++;
                    entry.Used = ++s_clock;
                    if (s_entries.TryGetValue(key, out Entry? old))
                        old.Image.Dispose();
                    s_entries[key] = entry;
                    if (s_entries.Count > Capacity)
                        EvictOldest();
                }
            }

            lock (s_lock)
            {
                // (under the lock: an eviction elsewhere must not dispose the picture while it is being put down)
                canvas.Save();
                canvas.ResetMatrix();
                canvas.DrawImage(entry.Image, entry.X, entry.Y);
                canvas.Restore();
            }
            return true;
        }

        private static void EvictOldest()
        {
            // drop the least recently used quarter (one list kept for it: this runs every few frames while text scrolls under glass)
            s_evict.Clear();
            foreach (KeyValuePair<Key, Entry> pair in s_entries)
                s_evict.Add(pair);
            s_evict.Sort(static (a, b) => a.Value.Used.CompareTo(b.Value.Used));
            for (int i = 0; i < s_evict.Count / 4; i++)
            {
                s_entries.Remove(s_evict[i].Key);
                s_evict[i].Value.Image.Dispose();
            }
            s_evict.Clear();
        }
    }
}
