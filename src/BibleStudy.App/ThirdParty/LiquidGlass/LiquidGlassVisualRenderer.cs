using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace LiquidGlassAvaloniaUI
{
    internal static class LiquidGlassVisualRenderer
    {
        /// <summary>BibleStudy: draws only <paramref name="part"/> (window coordinates) of the area <paramref name="clipRect"/> covers.</summary>
        public static void Render(DrawingContext context, Visual visual, Rect clipRect, ISet<Visual>? excludedRoots, Rect part)
        {
            Rect inTarget = part.Intersect(clipRect).Translate(-clipRect.Position);
            if (inTarget.Width <= 0 || inTarget.Height <= 0)
                return;
            // the clip in the pixels of the target, pushed before any transform
            using (context.PushClip(inTarget))
            using (context.PushTransform(Matrix.CreateTranslation(-clipRect.Position.X, -clipRect.Position.Y)))
            {
                Render(context, visual, new Rect(visual.Bounds.Size), Matrix.Identity, part.Intersect(clipRect), excludedRoots);
            }
        }

        public static void Render(DrawingContext context, Visual visual, Rect clipRect, ISet<Visual>? excludedRoots)
        {
            if (clipRect.Width <= 0 || clipRect.Height <= 0)
                return;

            // BibleStudy: the clip first, in the pixels of the target, then the shift. The other way round the clip lay in window
            // coordinates at the top left of the window: a glass at the top (all of them on the PC) got its backdrop, the bottom bar of
            // the phone got an empty picture and showed the text behind it sharp, without blur or tint of the glass.
            Rect targetClip = new(clipRect.Size);
            using (context.PushClip(targetClip))
            using (context.PushTransform(Matrix.CreateTranslation(-clipRect.Position.X, -clipRect.Position.Y)))
            {
                Render(context, visual, new Rect(visual.Bounds.Size), Matrix.Identity, clipRect, excludedRoots);
            }
        }

        private static void Render(
            DrawingContext context,
            Visual visual,
            Rect bounds,
            Matrix parentTransform,
            Rect clipRect,
            ISet<Visual>? excludedRoots)
        {
            if (excludedRoots is not null && excludedRoots.Contains(visual))
                return;

            if (LiquidGlassBackdrop.GetIsExcludedFromCapture(visual))
                return;

            if (!visual.IsVisible || visual.Opacity <= 0)
                return;

            Rect rect = new(bounds.Size);
            Matrix transform;

            if (visual.RenderTransform?.Value is { } rt)
            {
                Point origin = visual.RenderTransformOrigin.ToPixels(visual.Bounds.Size);
                Matrix offset = Matrix.CreateTranslation(origin);
                transform = -offset * rt * offset * Matrix.CreateTranslation(bounds.Position);
            }
            else
            {
                transform = Matrix.CreateTranslation(bounds.Position);
            }

            // BibleStudy: a control far outside the area is left before anything is pushed for it (a long chapter has hundreds of verses,
            // and each one pushed its transform, opacity and clip and popped them again in every capture, for the few under the bar)
            Matrix totalTransform = transform * parentTransform;
            Rect visualBounds = rect.TransformToAABB(totalTransform);
            if (visual is Avalonia.Layout.Layoutable && !visualBounds.Inflate(64).Intersects(clipRect))
                return;

            using (context.PushTransform(transform))
            using (visual.HasMirrorTransform
                ? context.PushTransform(new Matrix(-1.0, 0.0, 0.0, 1.0, visual.Bounds.Width, 0))
                : default(DrawingContext.PushedState?))
            using (context.PushOpacity(visual.Opacity))
            using (PushClipToBounds(context, visual, rect))
            using (visual.Clip is { } clip ? context.PushGeometryClip(clip) : default(DrawingContext.PushedState?))
            using (visual.OpacityMask is { } opacityMask ? context.PushOpacityMask(opacityMask, rect) : default(DrawingContext.PushedState?))
            {
                if (visualBounds.Intersects(clipRect))
                {
                    if (LiquidGlassBackdrop.GetCaptureGround(visual) is { } ground)
                        DrawGround(context, visual, ground, new RoundedRect(rect, (visual as Avalonia.Controls.Border)?.CornerRadius ?? default), totalTransform, clipRect);
                    else
                        visual.Render(context);
                }

                IReadOnlyList<Visual> children = GetOrderedChildren(visual);

                if (visual.ClipToBounds)
                {
                    // BibleStudy: keep only the part of the area inside this box, in its own coordinates (it took the whole box, so inside a
                    // scrolling list everything on screen counted as under the glass)
                    clipRect = totalTransform.TryInvert(out Matrix inverse) ? clipRect.TransformToAABB(inverse).Intersect(rect) : rect;
                    totalTransform = Matrix.Identity;
                }

                for (int i = 0; i < children.Count; i++)
                {
                    Visual child = children[i];
                    Render(context, child, child.Bounds, totalTransform, clipRect, excludedRoots);
                }
            }
        }

        /// <summary>BibleStudy: the pixels per point the backdrop is drawn with right now (set by the capture).</summary>
        [ThreadStatic] internal static double Scaling;

        private sealed class Ground
        {
            public IBrush? Brush;
            public RoundedRect Shape;
            public Rect Part;
            public double Scaling;
            public Avalonia.Media.Imaging.RenderTargetBitmap? Picture;
        }

        // (a few per control: a capture of several separate parts, the bars at the top and at the bottom, asks for each of them)
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Visual, List<Ground>> s_grounds = new();

        /// <summary>
        /// BibleStudy: the ground of a control (a large gradient, see LiquidGlassBackdrop.CaptureGround) is drawn once into a picture of the part
        /// the glass sees and put down from there: the gradient filled the area again on the processor in every capture while text scrolled
        /// under the bar (a sixth of the capture's time). The picture is made again when the brush, the size or the part changes.
        /// </summary>
        private static void DrawGround(DrawingContext context, Visual visual, IBrush ground, RoundedRect shape, Matrix totalTransform, Rect clipRect)
        {
            double scaling = Scaling > 0 ? Scaling : 1;
            if (!totalTransform.TryInvert(out Matrix inverse) || totalTransform.M12 != 0 || totalTransform.M21 != 0)
            {
                context.DrawRectangle(ground, null, shape);
                return;
            }
            // the part of the control under the area, on whole pixels of the backdrop (so the picture is put down pixel for pixel)
            Rect part = clipRect.TransformToAABB(inverse).Intersect(shape.Rect);
            if (part.Width <= 0 || part.Height <= 0)
                return;
            part = new Rect(Math.Floor(part.X * scaling) / scaling, Math.Floor(part.Y * scaling) / scaling,
                Math.Ceiling(part.Width * scaling + 1) / scaling, Math.Ceiling(part.Height * scaling + 1) / scaling).Intersect(shape.Rect);
            List<Ground> grounds = s_grounds.GetOrCreateValue(visual);
            Ground? g = null;
            foreach (Ground x in grounds)
                if (x.Part == part) { g = x; break; }
            if (g is null)
            {
                if (grounds.Count >= 4) { grounds[0].Picture?.Dispose(); grounds.RemoveAt(0); }
                grounds.Add(g = new Ground());
            }
            if (g.Picture is null || !ReferenceEquals(g.Brush, ground) || g.Shape != shape || g.Part != part || g.Scaling != scaling)
            {
                g.Picture?.Dispose();
                g.Picture = null;
                var pixels = new PixelSize(Math.Max(1, (int)Math.Ceiling(part.Width * scaling)), Math.Max(1, (int)Math.Ceiling(part.Height * scaling)));
                if ((long)pixels.Width * pixels.Height > 8_000_000)
                {
                    context.DrawRectangle(ground, null, shape);
                    return;
                }
                var picture = new Avalonia.Media.Imaging.RenderTargetBitmap(pixels, new Vector(96 * scaling, 96 * scaling));
                using (DrawingContext pc = picture.CreateDrawingContext())
                using (pc.PushTransform(Matrix.CreateTranslation(-part.X, -part.Y)))
                    pc.DrawRectangle(ground, null, shape);
                g.Picture = picture; g.Brush = ground; g.Shape = shape; g.Part = part; g.Scaling = scaling;
            }
            context.DrawImage(g.Picture, new Rect(0, 0, part.Width, part.Height), part);
        }

        private static DrawingContext.PushedState? PushClipToBounds(DrawingContext context, Visual visual, Rect rect)
        {
            if (!visual.ClipToBounds)
                return default;

            if (TryGetClipToBoundsRadius(visual, out CornerRadius radius))
                return context.PushClip(new RoundedRect(rect, radius));

            return context.PushClip(rect);
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, PropertyInfo?> s_radiusProps = new();

        private static bool TryGetClipToBoundsRadius(Visual visual, out CornerRadius radius)
        {
            radius = default;

            // BibleStudy: looked up once per type (it was a reflection search for every clipping control in every capture)
            PropertyInfo? prop = s_radiusProps.GetOrAdd(visual.GetType(), static type =>
            {
                PropertyInfo? p = type.GetProperty("ClipToBoundsRadius", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                p ??= type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(x => x.Name.EndsWith(".ClipToBoundsRadius", StringComparison.Ordinal));
                return p?.PropertyType == typeof(CornerRadius) ? p : null;
            });

            if (prop?.GetValue(visual) is not CornerRadius value || value == default)
                return false;

            radius = value;
            return true;
        }

        private static IReadOnlyList<Visual> GetOrderedChildren(Visual visual)
        {
            // BibleStudy: the children as they are, without a copy, when they all share one z-index (nearly always): a list per control and
            // capture was most of the garbage of the glass while text scrolled
            IEnumerable<Visual> children = visual.GetVisualChildren();
            if (children is not IReadOnlyList<Visual> list)
                list = children.ToList();
            if (list.Count < 2)
                return list;

            int firstZIndex = list[0].ZIndex;
            for (int i = 1; i < list.Count; i++)
                if (list[i].ZIndex != firstZIndex)
                    return list.OrderBy(x => x.ZIndex).ToArray();
            return list;
        }
    }
}
