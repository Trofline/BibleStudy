using Avalonia;

namespace BibleStudy.App;

/// <summary>
/// What is lit in a picture of books and the bands between them (circle, Old ↔ New Testament): the book or band under the pointer, or else what
/// was clicked. A click on a book chooses it, a click on a second one (or on a band) the two together; a click on the chosen one lets go.
/// </summary>
sealed class BookFocus
{
    public string? Hover { get; private set; }
    public (string A, string B)? HoverBand { get; private set; }
    public string? First { get; private set; }
    public string? Second { get; private set; }

    public bool Anything => Hover is not null || HoverBand is not null || First is not null;

    /// <summary>Returns true when this changes the picture.</summary>
    public bool Point(string? book, (string A, string B)? band)
    {
        if (book is not null) band = null;
        if (Hover == book && HoverBand == band) return false;
        Hover = book; HoverBand = band;
        return true;
    }

    public void Choose(string? first, string? second) => (First, Second) = (first, second);

    /// <summary>The books that are chosen after a click on a book.</summary>
    public (string? First, string? Second) Click(string book, Func<string, string, bool> joined)
    {
        if (First is null || Second is not null) Choose(book, null);
        else if (book == First) Choose(null, null);
        else if (joined(First, book)) Choose(First, book);
        else Choose(book, null);
        return (First, Second);
    }

    /// <summary>The band is chosen; the book that was chosen before stays the first of the two.</summary>
    public (string? First, string? Second) Click((string A, string B) band)
    {
        Choose(First == band.B ? band.B : band.A, First == band.B ? band.A : band.B);
        return (First, Second);
    }

    public bool Lit(string a, string b)
    {
        if (HoverBand is { } h) return h == (a, b) || h == (b, a);
        if (Hover is not null && !Chosen(Hover)) return Hover == a || Hover == b;
        if (First is null) return true;
        return Second is null ? First == a || First == b : (First == a && Second == b) || (First == b && Second == a);
    }

    public bool Active(string book) => HoverBand is { } h ? h.A == book || h.B == book : Hover is not null && !Chosen(Hover) ? Hover == book || First == book : Chosen(book);

    /// <summary>The pointer still lies on the book after the click: then the choice is what is lit, not all bands of that book.</summary>
    bool Chosen(string book) => First == book || Second == book;

    /// <summary>How far a point lies from a curve with two handles.</summary>
    public static double Distance(Point p, Point a, Point c1, Point c2, Point b)
    {
        var best = double.MaxValue; var last = a;
        const int Steps = 20;
        for (var i = 1; i <= Steps; i++)
        {
            double t = (double)i / Steps, u = 1 - t;
            var q = new Point(u * u * u * a.X + 3 * u * u * t * c1.X + 3 * u * t * t * c2.X + t * t * t * b.X, u * u * u * a.Y + 3 * u * u * t * c1.Y + 3 * u * t * t * c2.Y + t * t * t * b.Y);
            var d = q - last; var len = d.X * d.X + d.Y * d.Y;
            var s = len < 1e-9 ? 0 : Math.Clamp(((p.X - last.X) * d.X + (p.Y - last.Y) * d.Y) / len, 0, 1);
            double dx = p.X - last.X - d.X * s, dy = p.Y - last.Y - d.Y * s;
            best = Math.Min(best, dx * dx + dy * dy);
            last = q;
        }
        return Math.Sqrt(best);
    }
}
