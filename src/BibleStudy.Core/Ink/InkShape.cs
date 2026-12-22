namespace BibleStudy.Core.Ink;

/// <summary>
/// The shape of a stroke: soft curves through its points, wider where the pen was pressed. It is given as polygons (a circle at each point and the
/// piece between two of them) that all turn the same way, so filled together with the non-zero rule they are one shape without holes or seams,
/// also where the stroke crosses itself.
/// </summary>
public static class InkShape
{
    const int Corners = 14;

    /// <summary>The stroke as a line of soft curves with the radius at each place.</summary>
    public static List<(float X, float Y, float R)> Line(InkStroke s)
    {
        var line = new List<(float X, float Y, float R)>();
        var points = s.Points;
        if (points.Count == 0) return line;
        float Radius(float pressure) => s.Marker ? s.Width / 2 : s.Width / 2 * (0.45f + 1.1f * Math.Clamp(pressure, 0, 1));
        void Add(float x, float y, float r)
        {
            if (line.Count > 0 && MathF.Abs(line[^1].X - x) < 0.05f && MathF.Abs(line[^1].Y - y) < 0.05f) return;
            line.Add((x, y, r));
        }
        var first = points[0];
        Add(first.X, first.Y, Radius(first.Pressure));
        // from the middle of one piece to the middle of the next, with the point between them as the handle of the curve
        var from = first;
        for (var i = 1; i < points.Count; i++)
        {
            var handle = points[i];
            var to = i + 1 < points.Count ? new InkPoint((handle.X + points[i + 1].X) / 2, (handle.Y + points[i + 1].Y) / 2, (handle.Pressure + points[i + 1].Pressure) / 2) : handle;
            var length = MathF.Sqrt((handle.X - from.X) * (handle.X - from.X) + (handle.Y - from.Y) * (handle.Y - from.Y)) + MathF.Sqrt((to.X - handle.X) * (to.X - handle.X) + (to.Y - handle.Y) * (to.Y - handle.Y));
            var steps = Math.Clamp((int)(length / 2.5f), 1, 64);
            for (var k = 1; k <= steps; k++)
            {
                float t = k / (float)steps, a = (1 - t) * (1 - t), b = 2 * t * (1 - t), c = t * t;
                Add(a * from.X + b * handle.X + c * to.X, a * from.Y + b * handle.Y + c * to.Y, Radius(a * from.Pressure + b * handle.Pressure + c * to.Pressure));
            }
            from = to;
        }
        return line;
    }

    public static IEnumerable<(float X, float Y)[]> Polygons(InkStroke s)
    {
        var line = Line(s);
        for (var i = 0; i < line.Count; i++)
        {
            var (x, y, r) = line[i];
            var circle = new (float X, float Y)[Corners];
            for (var k = 0; k < Corners; k++) { var (sin, cos) = MathF.SinCos(k * MathF.Tau / Corners); circle[k] = (x + cos * r, y + sin * r); }
            yield return circle;
            if (i == 0) continue;
            var (px, py, pr) = line[i - 1];
            var dx = x - px; var dy = y - py; var d = MathF.Sqrt(dx * dx + dy * dy);
            if (d < 0.001f) continue;
            var nx = -dy / d; var ny = dx / d;
            yield return [(px - nx * pr, py - ny * pr), (x - nx * r, y - ny * r), (x + nx * r, y + ny * r), (px + nx * pr, py + ny * pr)];
        }
    }

    /// <summary>Whether the eraser at this place touches the stroke.</summary>
    public static bool Touches(InkStroke s, float x, float y, float radius)
    {
        var reach = radius + s.Width / 2;
        for (var i = 0; i < s.Points.Count; i++)
        {
            var b = s.Points[i]; var a = i == 0 ? b : s.Points[i - 1];
            float dx = b.X - a.X, dy = b.Y - a.Y, len = dx * dx + dy * dy;
            var t = len < 0.0001f ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / len, 0, 1);
            float ex = a.X + t * dx - x, ey = a.Y + t * dy - y;
            if (ex * ex + ey * ey <= reach * reach) return true;
        }
        return false;
    }
}
