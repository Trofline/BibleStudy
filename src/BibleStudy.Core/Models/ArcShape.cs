namespace BibleStudy.Core.Models;

/// <summary>
/// How high an arc of the arc diagram is drawn. A half circle over the whole Bible is higher than a wide window: such arcs were simply capped
/// at the top edge, so all the long ones ran along it in one flat line, as if the picture was cut off. Here the longest arc there is just
/// reaches the top, and every shorter one stays below it.
/// </summary>
public static class ArcShape
{
    /// <param name="radius">Half the distance between the two ends.</param>
    /// <param name="halfAxis">Half the length of the axis: the radius of an arc over everything in view.</param>
    /// <param name="room">The height there is above the axis.</param>
    /// <param name="zoom">How much larger the whole Bible is than the part in view (1: all of it is in view).</param>
    public static double Height(double radius, double halfAxis, double room, double zoom)
    {
        if (radius <= 0 || halfAxis <= 0 || room <= 0) return 0;
        var x = radius / halfAxis;         // 1: as long as the axis in view, zoom: as long as the whole Bible
        var more = Math.Max(0, zoom - 1);
        // the whole Bible in view: true ellipses. Zoomed in, arcs reach far beyond the window: the longer, the less each gains in height
        var share = more < 1e-6 ? x : Math.Log(1 + more * x) / Math.Log(1 + more * zoom);
        return Math.Min(radius, room * Math.Min(1, share));   // never higher than a half circle (a narrow phone)
    }
}
