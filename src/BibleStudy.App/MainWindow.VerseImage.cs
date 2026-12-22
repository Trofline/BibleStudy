using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Makes a square picture of the clicked verse (for sharing): text, reference, translation, in the program's colors.</summary>
public partial class MainWindow
{
    void ExportVerseImage()
    {
        if (_selected is not int v) { StatusText.Text = L("Erst einen Vers anklicken."); return; }
        // several chosen verses (this one among them) make one picture: up to six, longer would not be readable as a picture
        var verses = _selVerses.Contains(v) && _selVerses.Count > 1 ? _selVerses.OrderBy(x => x).Take(6).ToList() : [v];
        var r = new VerseRef(_curBook, _curChapter, verses[0]);
        var text = string.Join(" ", verses.Select(x => VerseTextOf(x).Trim()));
        var where = verses.Count > 1 ? $"{Label(r)}–{verses[^1]}" : Label(r);
        var translation = (TranslationBox.SelectedItem as TranslationInfo)?.ShortName ?? "";
        var accent = (Res("BsAccent") as ISolidColorBrush)?.Color ?? Color.Parse("#E3B65F");
        // the picture is dark in the light look too: a deep accent is lifted until it can be read on it
        for (var i = 0; i < 12 && 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B < 165; i++) accent = Color.FromRgb((byte)(accent.R + (255 - accent.R) / 8), (byte)(accent.G + (255 - accent.G) / 8), (byte)(accent.B + (255 - accent.B) / 8));
        var size = text.Length switch { < 100 => 60, < 200 => 50, < 320 => 42, < 480 => 34, _ => 28 };

        var quote = new TextBlock { Text = Loc.Quote(text), FontSize = size, FontFamily = ScriptureFont, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.35, TextAlignment = TextAlignment.Center };
        var reference = new TextBlock { Text = $"{where}  ·  {translation}", FontSize = 30, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(accent), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 36, 0, 0) };
        var mark = new TextBlock { Text = "BibleStudy", FontSize = 20, Opacity = 0.45, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 40) };
        // the landscape of the book at night, a little darker where the words stand; without the landscapes the plain dark ground
        var scene = _settings.BookScenes && _books.FirstOrDefault(b => b.Id == _curBook) is { } book
            ? BookScene.Picture(SceneOf(_books, book, _curChapter, card: true) with { Low = true, Hour = null, Weather = Weather.None }, new PixelSize(1080, 1080), 2.5, dark: true, Color.Parse("#10141B")) : null;
        var root = new Grid
        {
            Width = 1080, Height = 1080,
            Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#12151B"), 0), new(Color.Parse("#1F2630"), 0.7), new(Color.FromArgb(255, (byte)(accent.R / 4 + 20), (byte)(accent.G / 4 + 20), (byte)(accent.B / 4 + 20)), 1) } },
        };
        if (scene is not null)
        {
            root.Children.Add(new Image { Source = scene, Width = 1080, Height = 1080 });
            root.Children.Add(new Border { Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.FromArgb(90, 0, 0, 0), 0), new(Color.FromArgb(text.Length < 200 ? (byte)90 : (byte)150, 0, 0, 0), 0.5), new(Color.FromArgb(text.Length < 200 ? (byte)20 : (byte)110, 0, 0, 0), 0.8), new(Color.FromArgb(60, 0, 0, 0), 1) } } });
        }
        // above the horizon when there is room, so that the land stays free
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(90, 0, 90, scene is not null ? text.Length switch { < 200 => 340, < 320 => 260, _ => 0 } : 0), Children = { quote, reference } };
        root.Children.Add(words);
        root.Children.Add(mark);
        root.Measure(new Size(1080, 1080)); root.Arrange(new Rect(0, 0, 1080, 1080));

        var bmp = new RenderTargetBitmap(new PixelSize(1080, 1080), new Vector(96, 96));
        bmp.Render(root);
        var name = string.Concat(where.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
        var path = Path.Combine(ExportFolder, $"{name}.png");
        bmp.Save(path);
        scene?.Dispose();
        StatusText.Text = L("Bild gespeichert: {0}", path);
        // on a phone this opens the share sheet: straight to WhatsApp, Instagram, Photos …
        try { Shell.Open(path); } catch { /* no viewer: the path is in the status line */ }
    }
}
