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

            using (context.PushTransform(transform))
            using (visual.HasMirrorTransform
                ? context.PushTransform(new Matrix(-1.0, 0.0, 0.0, 1.0, visual.Bounds.Width, 0))
                : default(DrawingContext.PushedState?))
            using (context.PushOpacity(visual.Opacity))
            using (PushClipToBounds(context, visual, rect))
            using (visual.Clip is { } clip ? context.PushGeometryClip(clip) : default(DrawingContext.PushedState?))
            using (visual.OpacityMask is { } opacityMask ? context.PushOpacityMask(opacityMask, rect) : default(DrawingContext.PushedState?))
            {
                Matrix totalTransform = transform * parentTransform;
                Rect visualBounds = rect.TransformToAABB(totalTransform);

                if (visualBounds.Intersects(clipRect))
                {
                    if (LiquidGlassBackdrop.GetCaptureGround(visual) is { } ground)
                        context.DrawRectangle(ground, null, new RoundedRect(rect, (visual as Avalonia.Controls.Border)?.CornerRadius ?? default));
                    else
                        visual.Render(context);
                }
                // BibleStudy: a control far outside the area is not walked into (a long chapter has thousands of pieces of text, and every
                // capture walked all of them for the few under the bar); a margin keeps what reaches a little beyond its box (shadows)
                else if (visual is Avalonia.Layout.Layoutable && !visualBounds.Inflate(64).Intersects(clipRect))
                    return;

                IReadOnlyList<Visual> children = GetOrderedChildren(visual);

                if (visual.ClipToBounds)
                {
                    // BibleStudy: keep only the part of the area inside this box, in its own coordinates (it took the whole box, so inside a
                    // scrolling list everything on screen counted as under the glass)
                    clipRect = totalTransform.TryInvert(out Matrix inverse) ? clipRect.TransformToAABB(inverse).Intersect(rect) : rect;
                    totalTransform = Matrix.Identity;
                }

                foreach (Visual? child in children)
                {
                    Render(context, child, child.Bounds, totalTransform, clipRect, excludedRoots);
                }
            }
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
            IEnumerable<Visual> children = visual.GetVisualChildren();

            List<Visual>? list = null;
            int? firstZIndex = null;
            bool hasNonUniformZIndex = false;

            foreach (Visual? child in children)
            {
                list ??= new List<Visual>();
                list.Add(child);

                if (firstZIndex is null)
                    firstZIndex = child.ZIndex;
                else if (child.ZIndex != firstZIndex.Value)
                    hasNonUniformZIndex = true;
            }

            if (list is null || list.Count == 0)
                return Array.Empty<Visual>();

            if (!hasNonUniformZIndex)
                return list;

            return list.OrderBy(x => x.ZIndex).ToArray();
        }
    }
}
