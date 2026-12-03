namespace BibleStudy.Core;

/// <summary>
/// Small things a finger has to hit (a footnote letter in the Bible text is a few points wide): each one reacts to a touch inside a box of
/// at least <see cref="MinSize"/> × <see cref="MinSize"/> around it (Apple's least size for something you tap), without being drawn larger.
/// </summary>
public static class TapTargets
{
    /// <summary>The least width and height a finger can hit reliably, in points (Apple Human Interface Guidelines).</summary>
    public const double MinSize = 44;

    /// <summary>
    /// The index of the target whose tap box contains the point, the one whose drawn box lies nearest when boxes overlap; -1 when none.
    /// A target already larger than <paramref name="minSize"/> keeps its own size in that direction.
    /// </summary>
    public static int Nearest(IReadOnlyList<(double X, double Y, double W, double H)> targets, double px, double py, double minSize = MinSize)
    {
        var best = -1; var bestDist = double.MaxValue;
        for (var i = 0; i < targets.Count; i++)
        {
            var (x, y, w, h) = targets[i];
            var padX = Math.Max(0, (minSize - w) / 2); var padY = Math.Max(0, (minSize - h) / 2);
            if (px < x - padX || px > x + w + padX || py < y - padY || py > y + h + padY) continue;
            // the distance to the drawn box (0 inside it): two footnotes side by side split the space between them
            var dx = Math.Max(0, Math.Max(x - px, px - (x + w))); var dy = Math.Max(0, Math.Max(y - py, py - (y + h)));
            var dist = dx * dx + dy * dy;
            if (dist < bestDist) { bestDist = dist; best = i; }
        }
        return best;
    }
}
