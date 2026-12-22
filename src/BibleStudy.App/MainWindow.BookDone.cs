using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// The small moment when the last chapter of a book is read: a card with the landscape of the book rises at the bottom, a few sparks of
/// light go up from it, and it leaves by itself. It asks nothing and covers nothing that is needed; a click closes it sooner.
/// </summary>
public partial class MainWindow
{
    Border? _bookDone;
    IDisposable? _bookDoneWait;

    bool IsBookRead(string book) =>
        _books.FirstOrDefault(b => b.Id == book) is { NumberOfChapters: > 0 } b && Enumerable.Range(1, b.NumberOfChapters).All(c => _read.Contains((b.Id, c)));

    void ShowBookDone(string bookId)
    {
        if (_books.FirstOrDefault(b => b.Id == bookId) is not { } book) return;
        HideBookDone();
        BookDoneSound();
        var color = BookColorAt(_books, book.Id);
        var title = new TextBlock { Text = L("{0} ist gelesen", book.CommonName), FontSize = _phone ? 24 : 28, FontWeight = FontWeight.SemiBold, FontFamily = (FontFamily)Application.Current!.FindResource("UiSerif")!, TextWrapping = TextWrapping.Wrap };
        title.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsText"));
        var detail = new TextBlock { Text = L("{0} von {1} Büchern gelesen", _books.Count(b => IsBookRead(b.Id)), _books.Count), FontSize = 13 };
        detail.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var layers = new Panel();
        if (_settings.BookScenes)
        {
            var scene = new BookScene();
            scene.Show(SceneOf(_books, book, book.NumberOfChapters, card: true));
            layers.Children.Add(scene);
        }
        if (Motion.Enabled()) layers.Children.Add(new Sparks(color));
        layers.Children.Add(new StackPanel { Spacing = 2, Margin = new(20, 16, 20, 70), Children = { title, detail } });
        var card = new Border
        {
            Width = _phone ? Math.Min(360, Bounds.Width - 28) : 400, CornerRadius = new(20), BorderThickness = new(1), ClipToBounds = true, ZIndex = 70, Cursor = new Cursor(StandardCursorType.Hand),
            Margin = new(0, 0, 0, _phone ? Math.Max(64, _pNav?.Bounds.Height ?? 0) + 18 : 28), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            BoxShadow = BoxShadows.Parse("0 10 34 0 #55000000"), BorderBrush = new SolidColorBrush(color, 0.5), Child = layers,
        };
        card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        card.PointerPressed += (_, e) => { e.Handled = true; HideBookDone(); };
        _bookDone = card;
        LeftArea.Children.Add(card);
        Motion.Enter(card, 0, 40, 0, 0.92);
        _bookDoneWait = DispatcherTimer.RunOnce(HideBookDone, TimeSpan.FromSeconds(6));
    }

    void HideBookDone()
    {
        _bookDoneWait?.Dispose(); _bookDoneWait = null;
        if (_bookDone is not { } card) return;
        _bookDone = null;
        LeftArea.Children.Remove(card);
    }
}
