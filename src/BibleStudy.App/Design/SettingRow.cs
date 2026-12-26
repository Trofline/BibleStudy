using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace BibleStudy.App;

/// <summary>
/// One row of the settings: the words at the left, what is chosen or pressed at the right. Where both do not fit beside each other (a phone, a long
/// list) the control goes under the words over the whole width, instead of squeezing the words into a narrow column.
/// </summary>
public sealed class SettingRow : Panel
{
    const double Gap = 16, Below = 10;
    readonly TextBlock _title;
    readonly Control _words, _control;
    readonly bool _under;
    bool _stacked;

    /// <param name="under">always under the words (a slider, a text field, a long list)</param>
    public SettingRow(Control words, TextBlock title, Control control, bool under)
    {
        _words = words; _title = title; _control = control; _under = under;
        Children.Add(words); Children.Add(control);
    }

    /// <summary>How wide the title is in one line, so that the words get at least that much room (or 240, for a long one).</summary>
    double TitleWidth()
    {
        if (string.IsNullOrEmpty(_title.Text)) return 0;
        using var line = new TextLayout(_title.Text, new Typeface(_title.FontFamily, _title.FontStyle, _title.FontWeight), _title.FontSize, null);
        // what is explained under the title needs a column of its own, not one word per line
        return Math.Max(_words is Panel { Children.Count: > 1 } ? 150 : 0, Math.Min(240, line.WidthIncludingTrailingWhitespace + 2));
    }

    protected override Size MeasureOverride(Size available)
    {
        if (!_control.IsVisible) { _words.Measure(available); return _words.DesiredSize; }
        var width = double.IsInfinity(available.Width) ? 800 : available.Width;
        _control.Measure(new Size(width, double.PositiveInfinity));
        var need = _control.DesiredSize.Width;
        _stacked = _under || width - need - Gap < TitleWidth();
        if (!_words.IsVisible) return new Size(width, _control.DesiredSize.Height);
        _words.Measure(new Size(_stacked ? width : width - need - Gap, double.PositiveInfinity));
        return _stacked
            ? new Size(width, _words.DesiredSize.Height + Below + _control.DesiredSize.Height)
            : new Size(width, Math.Max(_words.DesiredSize.Height, _control.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (!_control.IsVisible) { _words.Arrange(new Rect(size)); return size; }
        if (!_words.IsVisible) { _control.Arrange(new Rect(size)); return size; }
        if (_stacked)
        {
            var top = _words.DesiredSize.Height;
            _words.Arrange(new Rect(0, 0, size.Width, top));
            _control.Arrange(new Rect(0, top + Below, size.Width, Math.Max(0, size.Height - top - Below)));
        }
        else
        {
            var need = _control.DesiredSize.Width;
            _words.Arrange(new Rect(0, (size.Height - _words.DesiredSize.Height) / 2, Math.Max(0, size.Width - need - Gap), _words.DesiredSize.Height));
            _control.Arrange(new Rect(size.Width - need, (size.Height - _control.DesiredSize.Height) / 2, need, _control.DesiredSize.Height));
        }
        return size;
    }
}
