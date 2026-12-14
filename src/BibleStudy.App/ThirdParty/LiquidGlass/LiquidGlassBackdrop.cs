using System;
using Avalonia;
using Avalonia.VisualTree;

namespace LiquidGlassAvaloniaUI
{
    public sealed class LiquidGlassBackdrop
    {
        private LiquidGlassBackdrop()
        {
        }

        public static readonly AttachedProperty<bool> IsExcludedFromCaptureProperty =
            AvaloniaProperty.RegisterAttached<LiquidGlassBackdrop, Visual, bool>(
                "IsExcludedFromCapture",
                false);

        public static bool GetIsExcludedFromCapture(Visual visual)
        {
            if (visual is null)
                throw new ArgumentNullException(nameof(visual));

            return visual.GetValue(IsExcludedFromCaptureProperty);
        }

        public static void SetIsExcludedFromCapture(Visual visual, bool value)
        {
            if (visual is null)
                throw new ArgumentNullException(nameof(visual));

            visual.SetValue(IsExcludedFromCaptureProperty, value);
        }

        /// <summary>
        /// BibleStudy: a brush drawn as the ground of this control in the backdrop of the glass instead of the control's own background (a
        /// large dithered picture, see Dither: drawn on the processor in every capture it was 40 % of the capture's time; the glass blurs the
        /// plain gradient it stands for just the same).
        /// </summary>
        public static readonly AttachedProperty<Avalonia.Media.IBrush?> CaptureGroundProperty =
            AvaloniaProperty.RegisterAttached<LiquidGlassBackdrop, Visual, Avalonia.Media.IBrush?>("CaptureGround");

        public static Avalonia.Media.IBrush? GetCaptureGround(Visual visual) => visual.GetValue(CaptureGroundProperty);

        public static void SetCaptureGround(Visual visual, Avalonia.Media.IBrush? value) => visual.SetValue(CaptureGroundProperty, value);
    }
}
