using Avalonia.Media;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>The look of the reading page: the large first letter of a chapter, poetry in lines, and marks that fill from the left.</summary>
public partial class MainWindow
{
    void InitPageBeauty()
    {
        BookScene.FollowsDay = () => _settings.SceneDaylight;
        SceneLife.Enabled = () => _settings.SceneLife;
        SceneDaylightCheck.IsChecked = _settings.SceneDaylight; SceneLifeCheck.IsChecked = _settings.SceneLife;
        BookScene.FollowsSeason = () => _settings.SceneSeasons;
        BookScene.HasWeather = () => _settings.SceneWeather;
        SceneSeasonsCheck.IsChecked = _settings.SceneSeasons; SceneWeatherCheck.IsChecked = _settings.SceneWeather;
        EnableSceneChecks();
        SceneSeasonsCheck.IsCheckedChanged += (_, _) => { _settings.SceneSeasons = SceneSeasonsCheck.IsChecked == true; SaveSettings(); _ = RedrawChapterAsync(); };
        SceneWeatherCheck.IsCheckedChanged += (_, _) => { _settings.SceneWeather = SceneWeatherCheck.IsChecked == true; SaveSettings(); _ = RedrawChapterAsync(); };
        LargeInitialCheck.IsChecked = _settings.LargeInitial; PoetryCheck.IsChecked = _settings.PoetryInLines;
    }

    /// <summary>What belongs to the landscape can be chosen only while there is one, the weather only while something moves in it.</summary>
    void EnableSceneChecks()
    {
        SceneDaylightCheck.IsEnabled = SceneLifeCheck.IsEnabled = SceneSeasonsCheck.IsEnabled = _settings.BookScenes;
        SceneWeatherCheck.IsEnabled = _settings.BookScenes && _settings.SceneLife;
    }

    /// <summary>The lines of a verse of poetry (without the first); empty for prose, beside other columns (verse stands next to verse there) and when switched off.</summary>
    List<PoetryLines.Start> PoetryOf(CellData d, string rawText)
    {
        if (!_settings.PoetryInLines || !_singleColumn || d.Foreign || d.T.TextDirection == "rtl") return [];
        // a translation that sets its lines itself is followed, in every book
        if (PoetryLines.Marked(d.V.Segments) is { Count: > 0 } own) return own;
        if (!PoetryLines.IsPoetic(_curBook, _curChapter) || _curChapterData?.Verses.Any(v => v.Segments.Any(s => s.Line > 0)) == true) return [];
        return PoetryLines.Find(rawText);
    }

    /// <summary>Where the large letter stands in the first verse of the chapter; -1 for every other verse, other scripts and when switched off.</summary>
    int InitialOf(CellData d, string rawText)
    {
        if (!_settings.LargeInitial || !_singleColumn || d.Foreign || d.Col != 0 || d.T.TextDirection == "rtl" || _curChapterData?.Verses.FirstOrDefault()?.Number != d.Number) return -1;
        for (var i = 0; i < Math.Min(4, rawText.Length); i++)   // (behind an opening quotation mark)
            if (char.IsLetter(rawText[i])) return rawText[i] < '\u0530' ? i : -1;
        return -1;
    }

    /// <summary>How high a line of this font is by itself.</summary>
    static double NaturalLine(FontFamily font, double size)
    {
        using var line = new Avalonia.Media.TextFormatting.TextLayout("x", new Typeface(font), size, Brushes.Black);
        return line.Height;
    }

    /// <summary>Marks made just now: their color runs from the first word to the last, a verse marked as a whole fills from the left.</summary>
    void DrawNewMarks(HashSet<long> before)
    {
        if (!_settings.Animations || _vault is null) return;
        var fresh = _vault.GetMarks(_curBook, _curChapter).Where(m => !before.Contains(m.Id)).ToList();
        if (fresh.Count is 0 or > 60) return;
        var ids = fresh.Where(m => !m.WholeVerse).Select(m => m.Id).ToHashSet();
        if (ids.Count > 0) foreach (var c in _cells) if (c.Tb is ReaderTextBlock text) text.DrawMarks(ids);
        foreach (var m in fresh.Where(m => m.WholeVerse))
            for (var v = m.Ref.Verse; v <= m.LastVerse; v++)
                if (_verseBoxes.TryGetValue(v, out var box))
                {
                    var color = MarkColor(m.Color);
                    var strong = Color.FromArgb(80, color.R, color.G, color.B); var full = Color.FromArgb(36, color.R, color.G, color.B); var none = Color.FromArgb(0, color.R, color.G, color.B);
                    Motion.Run(box, 560, t =>
                    {
                        var at = t * 1.15;
                        box.Background = new LinearGradientBrush
                        {
                            StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative), EndPoint = new Avalonia.RelativePoint(1, 0, Avalonia.RelativeUnit.Relative),
                            GradientStops = { new GradientStop(full, Math.Clamp(at - 0.35, 0, 1)), new GradientStop(strong, Math.Clamp(at - 0.03, 0, 1)), new GradientStop(none, Math.Clamp(at, 0, 1)) },
                        };
                    }, Paint);
                }
    }
}
