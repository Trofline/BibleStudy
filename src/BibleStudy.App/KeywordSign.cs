using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The signs of the key words: filled shapes on a 24×24 grid, plain enough to be told apart at the height of a letter. They are drawn, not written with a
/// font: a phone lacks many of these characters or shows them as colored emoji. The names are kept in the vault, so they must stay as they are.
/// </summary>
static class KeywordSign
{
    public static readonly (string Id, string Name, string Path)[] All =
    [
        ("heart", K("Herz"), "M12 21.5C6 16.5 1.5 12.8 1.5 8.2 1.5 5 4 2.8 7 2.8 9.1 2.8 10.9 3.9 12 5.7 13.1 3.9 14.9 2.8 17 2.8 20 2.8 22.5 5 22.5 8.2 22.5 12.8 18 16.5 12 21.500z"),
        ("cross", K("Kreuz"), "M9.8 1.500h4.400v6h6v4.400h-6V22.500H9.800V11.900h-6V7.500h6z"),
        ("crown", K("Krone"), "M2 5.500l5 5 5-7.5 5 7.5 5-5L20 20.500H4z"),
        ("star", K("Stern"), "M12 1.500l3.2 6.8 7.3.9-5.4 5.1 1.4 7.400L12 18.1 5.5 21.700l1.4-7.400L1.5 9.200l7.3-.9z"),
        ("ring", K("Ring"), "F0 M12 1.500a10.5 10.5 0 1 0 0 21a10.5 10.5 0 1 0 0-21z M12 6.500a5.5 5.5 0 1 1 0 11a5.5 5.5 0 1 1 0-11z"),
        ("triangle", K("Dreieck"), "M12 2L23 21.500H1z"),
        ("circle", K("Kreis"), "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z"),
        ("square", K("Quadrat"), "M3 3h18v18H3z"),
        ("diamond", K("Raute"), "M12 1L23 12 12 23 1 12z"),
        ("flame", K("Flamme"), "M12.5 1C13.5 5.5 19.5 8.8 19.5 15a7.5 7.5 0 0 1-15 0c0-3.2 1.7-5.2 3.3-6.7 0 2 .7 3.2 1.8 3.900C9.2 8 10.2 4.4 12.5 1z"),
        ("drop", K("Tropfen"), "M12 1.500c4.2 5.3 7.5 9 7.5 13.200a7.5 7.5 0 0 1-15 0C4.5 10.5 7.8 6.8 12 1.500z"),
        ("sun", K("Sonne"), "M12.0 1.0 L14.4 6.1 L19.8 4.2 L17.9 9.6 L23.0 12.0 L17.9 14.4 L19.8 19.8 L14.4 17.9 L12.0 23.0 L9.6 17.9 L4.2 19.8 L6.1 14.4 L1.0 12.0 L6.1 9.6 L4.2 4.2 L9.6 6.1z"),
        ("moon", K("Mond"), "M21.5 15A10 10 0 1 1 9 2.5 8.5 8.5 0 0 0 21.5 15z"),
        ("bolt", K("Blitz"), "M14.5 1L3.5 14h7L8.5 23l12-13.500h-7.500z"),
        ("cloud", K("Wolke"), "M7 20a5.5 5.5 0 0 1-.6-10.960A6.5 6.5 0 0 1 18.8 9 5.6 5.6 0 0 1 17.8 20z"),
        ("leaf", K("Blatt"), "M21.5 2.500C10 2.5 3.5 7.5 3.5 14.500c0 1.3.3 2.5.8 3.500L1.5 22h3.600l1.5-2C17.5 21.5 21.5 14.5 21.5 2.500z"),
        ("shield", K("Schild"), "M12 1.500l9 3.200v6.500c0 5.8-3.7 9.6-9 11.3-5.3-1.7-9-5.5-9-11.300V4.700z"),
        ("house", K("Haus"), "M12 2L23 11.500h-3V22h-5.500v-6.500h-5V22H4V11.500H1z"),
        ("book", K("Buch"), "M1.5 4.500c4-1.3 7.3-.8 9.7 1.200v15.300C8.8 19 5.5 18.5 1.5 19.800z M22.5 4.500c-4-1.3-7.3-.8-9.7 1.200v15.300c2.4-2 5.7-2.5 9.7-1.200z"),
        ("clock", K("Uhr"), "F0 M12 1.500a10.5 10.5 0 1 0 0 21a10.5 10.5 0 1 0 0-21z M10.7 5.500h2.600v6l4 2.5-1.3 2.2-5.3-3.300z"),
        ("place", K("Ort"), "F0 M12 1.500a8.5 8.5 0 0 0-8.5 8.500c0 5.8 8.5 13 8.5 13s8.5-7.2 8.5-13A8.5 8.5 0 0 0 12 1.500z M12 6.800a3.2 3.2 0 1 1 0 6.400a3.2 3.2 0 1 1 0-6.400z"),
        ("arrow", K("Pfeil"), "M12 1.500L22 12.500h-6V22.500H8V12.500H2z"),
    ];

    static readonly Dictionary<string, Geometry> Made = [];

    /// <summary>The shape of a sign; null for none (the word has its color alone) and for one of a later version.</summary>
    public static Geometry? Shape(string id)
    {
        if (Made.TryGetValue(id, out var made)) return made;
        var path = All.FirstOrDefault(s => s.Id == id).Path;
        return path is null ? null : Made[id] = Geometry.Parse(path);
    }

    /// <summary>The color of a key word, as strong as it takes to be seen as a small sign and a thin line on the page (a pale yellow on white is not).</summary>
    public static Color Ink(Color color, Color page)
    {
        var to = Light(page) > 0.4 ? Colors.Black : Colors.White;
        for (var t = 0.0; t < 0.8; t += 0.06)
        {
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
            var c = Color.FromRgb(Mix(color.R, to.R), Mix(color.G, to.G), Mix(color.B, to.B));
            if (Contrast(c, page) >= 3) return c;
        }
        return to;
    }

    internal static double Contrast(Color a, Color b)
    {
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    static double Light(Color c)
    {
        static double Part(byte v) { var s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }

    /// <summary>Draws the sign into a square.</summary>
    public static void Draw(DrawingContext context, Geometry shape, IBrush ink, Rect box)
    {
        using var _ = context.PushTransform(Matrix.CreateScale(box.Width / 24, box.Height / 24) * Matrix.CreateTranslation(box.X, box.Y));
        context.DrawGeometry(ink, new Pen(ink, 1, lineJoin: PenLineJoin.Round), shape);
    }
}

/// <summary>A sign as a control of its own (in the list and the editor of the key words).</summary>
sealed class KeywordSignView : Control
{
    public string Sign { get; init; } = "";
    public IBrush? Ink { get; init; }

    public override void Render(DrawingContext context)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        var box = new Rect((Bounds.Width - side) / 2, (Bounds.Height - side) / 2, side, side);
        if (KeywordSign.Shape(Sign) is { } shape) KeywordSign.Draw(context, shape, Ink ?? Brushes.Gray, box);
        else context.DrawLine(new Pen(Ink ?? Brushes.Gray, 2.5, lineCap: PenLineCap.Round), new Point(box.X + 1, box.Center.Y + side * 0.3), new Point(box.Right - 1, box.Center.Y + side * 0.3));   // no sign: only the line under the word
    }
}

/// <summary>A key word in a verse on the page: where its sign and its letters stand in the text block.</summary>
sealed record KeywordSpot(int Sign, int Start, int End, Geometry? Shape, IBrush Ink, IBrush Ground);
