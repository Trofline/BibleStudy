using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>
/// Under the large chapter number: how many verses the chapter has and how long it takes to read (and how many notes are in it), with a fine
/// line in the accent color underneath that is exactly as long as these chips (taken over from the "Bühne" design, which Elias liked).
/// </summary>
public partial class MainWindow
{
    Control ChapterMeta(Chapter ch)
    {
        var verses = ch.Verses;
        var words = verses.Sum(v => v.Segments.Sum(s => s.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length));
        var notes = _vault.GetNotes().Count(n => n.Ref.Book == _curBook && n.Ref.Chapter == _curChapter && !n.Ref.IsChapter);   // notes on verses; the chapter's own note has its card
        var chips = new WrapPanel();
        chips.Children.Add(MetaChip(L("{0} Verse", verses.Count), IcoList));
        chips.Children.Add(MetaChip(L("{0} Min. Lesezeit", Math.Max(1, (int)Math.Round(words / 200.0))), "M12 2a10 10 0 1 0 0 20a10 10 0 0 0 0-20z M12 6v6l4 2"));
        if (notes > 0) chips.Children.Add(MetaChip(notes == 1 ? L("1 Notiz") : L("{0} Notizen", notes), IcoNote));
        var accent = (Res("BsAccent") as ISolidColorBrush)?.Color ?? Colors.SteelBlue;
        // the line reaches to the end of the last chip (a StackPanel aligned left is as wide as its widest child)
        var rule = new Border
        {
            Height = 3, CornerRadius = new(2), Margin = new(0, 8, 0, 0),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(accent, 0), new GradientStop(accent, 0.72), new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1) },
            },
        };
        _chapterNoteChip = ChapterNoteChip();
        chips.Children.Add(_chapterNoteChip);
        _chapterNoteCard = new ContentControl();
        FillChapterNoteCard();
        return new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(8, 0, 0, 22), Children = { chips, rule, _chapterNoteCard } };
    }

    Border MetaChip(string text, string icon)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(new Icon { Data = Geo(icon), IconSize = 13, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center });
        var chip = new Border { Child = row, Padding = new(11, 4), CornerRadius = new(13), Margin = new(0, 0, 8, 0), BorderThickness = new(1) };
        chip.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface2"));
        chip.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return chip;
    }
}
