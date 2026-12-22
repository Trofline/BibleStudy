using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// While the program reads aloud, the verse being read lies on a soft light that glides from verse to verse, and the page goes along when the
/// voice reaches the lower edge. Whoever scrolls away to look at something else is left there; the page follows again once the verse being read
/// is in sight.
/// </summary>
public partial class MainWindow
{
    DispatcherTimer? _alongTimer;
    Canvas? _alongLayer;
    readonly Border _alongLight = new() { CornerRadius = new(10), IsHitTestVisible = false, Opacity = 0 };
    (string Book, int Chapter) _speakPlace;
    int _alongVerse;
    Rect _alongRect;
    Border? _alongBox;   // columns that scroll on their own: the verse itself is tinted

    void StartReadAlong()
    {
        _speakPlace = (_curBook, _curChapter);
        if (_alongLayer is null)
        {
            // a canvas asks for no room, so the light can grow and move without the page being laid out again
            _alongLayer = new Canvas { IsHitTestVisible = false, Children = { _alongLight } };
            var page = (Panel)ReaderPanel.Parent!;
            page.Children.Insert(page.Children.IndexOf(ReaderPanel), _alongLayer);
            _alongTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _alongTimer.Tick += (_, _) => ReadAlong();
        }
        _alongTimer!.Start();
    }

    /// <summary>Where each piece given to the natural voice begins in the text (the pieces are the text with its white space tidied, so letters are counted).</summary>
    static int[] ChunkStarts(string text, IReadOnlyList<string> chunks)
    {
        var starts = new int[chunks.Count];
        var at = 0;
        for (var i = 0; i < chunks.Count; i++)
        {
            while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
            starts[i] = at;
            for (var letters = chunks[i].Count(c => !char.IsWhiteSpace(c)); letters > 0 && at < text.Length; at++) if (!char.IsWhiteSpace(text[at])) letters--;
        }
        return starts;
    }

    /// <summary>The verse of the open chapter that is being read aloud now; 0 = none.</summary>
    int SpokenVerse()
    {
        if (!_speechMode || _speakVerses.Count == 0 || _speakPlace != (_curBook, _curChapter)) return 0;
        var pos = _speakAbs;
        if (pos == 0)
        {
            if (_speakNatural) { if (_voice.State != AudioPlayer.PlayState.Playing) return 0; }   // still being loaded or made
            else if ((DateTime.UtcNow - _speakStartedAt).TotalSeconds is > 2 and var s) pos = (int)(s * 14 * (1 + _settings.SpeakRate * 0.1));   // a voice that does not say where it is: guessed from the time
        }
        foreach (var (verse, length) in _speakVerses) { pos -= length; if (pos < 0) return verse; }
        return _speakVerses[^1].Verse;
    }

    void ReadAlong()
    {
        if (_alongLayer is null) return;
        if (!_speechMode) _alongTimer!.Stop();
        var verse = SpokenVerse();
        var box = verse > 0 ? _verseBoxes.GetValueOrDefault(verse) : null;
        if (_alongBox is not null && (_alongBox != box || !_independent)) { _alongBox = null; Paint(); }
        if (box is null || box.Bounds.Width <= 0 || _independent)
        {
            if (_alongLight.Opacity > 0) { _alongLight.Opacity = 0; _alongLight.Tag = null; _alongRect = default; }   // (without the tag the light starts at its next place, it does not fly there)
            if (box is not null && _independent && _alongBox != box) { _alongBox = box; box.Background = AlongBrush(); }
            _alongVerse = verse;
            return;
        }
        // the box of a verse reaches into the margin on a phone (for the finger): the light does not
        var grip = Math.Max(0, -box.Margin.Left);
        var rect = new Rect(box.Bounds.X + grip, box.Bounds.Y, Math.Max(0, box.Bounds.Width - grip), box.Bounds.Height).Translate(new Vector(ReaderPanel.Bounds.X, ReaderPanel.Bounds.Y));
        if (rect != _alongRect)
        {
            _alongLight.Background = AlongBrush();
            Motion.Glide(_alongLight, rect);
        }
        if (verse != _alongVerse) FollowVoice(rect, _alongRect);
        _alongRect = rect; _alongVerse = verse;
    }

    IBrush AlongBrush() => Res("BsAccent") is SolidColorBrush { Color: var c } ? new SolidColorBrush(c, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? 0.2 : 0.15) : Brushes.Transparent;

    /// <summary>Brings the next verse up when it begins near or below the lower edge, unless the reader has scrolled away from the voice.</summary>
    void FollowVoice(Rect next, Rect before)
    {
        var top = ReaderScroll.Offset.Y + _glassTop; var height = ReaderScroll.Viewport.Height - _glassTop - _glassBottom;
        if (height <= 0) return;
        if (before.Height > 0 && (before.Bottom < top || before.Y > top + height)) return;
        if (next.Y >= top && next.Bottom <= top + height * 0.86) return;
        var from = ReaderScroll.Offset.Y;
        var to = Math.Clamp(next.Y - _glassTop - height * 0.25, 0, Math.Max(0, ReaderScroll.Extent.Height - ReaderScroll.Viewport.Height));
        if (Math.Abs(to - from) < 8) return;
        var set = from; var free = true;
        Motion.Run(ReaderScroll, 700, t =>
        {
            if (!free || Math.Abs(ReaderScroll.Offset.Y - set) > 1.5) { free = false; return; }   // moved by hand meanwhile: that wins
            ReaderScroll.Offset = new Vector(ReaderScroll.Offset.X, from + (to - from) * t);
            set = ReaderScroll.Offset.Y;
        });
    }
}
