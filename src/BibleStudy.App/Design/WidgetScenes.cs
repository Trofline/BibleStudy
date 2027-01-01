using Avalonia;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// The landscapes behind the widgets of the iPhone, as picture files in the folder that the app shares with them: one for each group of books, by
/// evening light for the light look and by night for the dark one. White words stand on both. Each is drawn once and kept.
/// </summary>
static class WidgetScenes
{
    /// <summary>Counted up when the pictures change, so the phones draw them anew.</summary>
    const int Look = 1;

    /// <summary>Square: the small and the large widget are, and the wide one cuts its strip out of it. Small enough for the little memory a widget has.</summary>
    const int Side = 720;

    /// <summary>How the file for the widgets names a landscape; the widget adds "-dark.png" or "-light.png".</summary>
    public static string Key(BookCategory kind) => $"scene{Look}-{kind}";
    public static BookCategory KindOf(string key) => Enum.Parse<BookCategory>(key[(key.IndexOf('-') + 1)..]);
    public static string Name(BookCategory kind, bool dark) => $"{Key(kind)}-{(dark ? "dark" : "light")}.png";

    /// <summary>Draws the pictures that are not there yet. Slow (a moment for each), so not on the UI thread.</summary>
    public static void Write(string folder, IReadOnlyList<BookInfo> books, IEnumerable<BookCategory> kinds)
    {
        Directory.CreateDirectory(folder);
        foreach (var kind in kinds)
        {
            var own = books.Where(b => BookCategories.Of(b.Id) == kind).ToList();
            if (own.Count == 0) continue;
            var book = own[own.Count / 2];
            foreach (var dark in new[] { false, true })
            {
                var path = Path.Combine(folder, Name(kind, dark));
                if (File.Exists(path)) continue;
                using var picture = BookScene.Picture(Spec(kind, MainWindow.BookColorAt(books, book.Id), book.Order * 31, dark), new PixelSize(Side, Side), 2, dark, Color.Parse("#10141B"));
                var tmp = path + ".tmp";
                picture.Save(tmp);
                File.Move(tmp, path, true);   // a widget never sees half a picture
            }
        }
    }

    static BookScene.Spec Spec(BookCategory kind, Color tint, int seed, bool dark) => new(kind, tint, 0.72, seed, Card: true, Low: true, Hour: dark ? null : 18.5);
}
