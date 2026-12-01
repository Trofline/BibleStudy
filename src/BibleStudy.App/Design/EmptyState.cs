using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The empty state of a list (design system, as iOS shows "ContentUnavailableView"): a big soft symbol, a short title and one line that says
/// how to fill it, centered. It springs in softly (style "emptystate" in Design/Polish.axaml).
/// </summary>
public static class EmptyState
{
    public const string TodoIcon = "M9 11l3 3L22 4 M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11";
    public const string PrayerIcon = "M20.8 4.6a5.5 5.5 0 0 0-7.8 0L12 5.7l-1-1.1a5.5 5.5 0 0 0-7.8 7.8l1 1.1L12 21l7.8-7.5 1-1.1a5.5 5.5 0 0 0 0-7.8z";
    public const string BookIcon = "M4 19.5A2.5 2.5 0 0 1 6.5 17H20 M6.5 2H20v20H6.5A2.5 2.5 0 0 1 4 19.5v-15A2.5 2.5 0 0 1 6.5 2z";
    public const string PathIcon = "M3 17l6-6 4 4 8-8 M14 7h7v7";
    public const string DocIcon = "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6 M16 13H8 M16 17H8 M10 9H8";
    public const string ArchiveIcon = "M21 8v13H3V8 M1 3h22v5H1z M10 12h4";
    public const string ChartIcon = "M18 20V10 M12 20V4 M6 20v-6";
    public const string BrainIcon = "M12 2a7 7 0 0 0-7 7c0 2.4 1.2 4.5 3 5.7V17a2 2 0 0 0 2 2h4a2 2 0 0 0 2-2v-2.3c1.8-1.2 3-3.3 3-5.7a7 7 0 0 0-7-7z M10 22h4";

    public static StackPanel Make(string icon, string title, string text, Control? action = null)
    {
        var symbol = new Icon { Data = Geometry.Parse(icon), IconSize = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var box = new Border { Classes = { "emptyicon" }, Child = symbol };
        symbol.Bind(TextElement.ForegroundProperty, box.GetResourceObservable("BsAccent"));
        var head = new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var body = new TextBlock { Text = text, Classes = { "subtitle" }, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 420 };
        var panel = new StackPanel { Classes = { "emptystate" }, Spacing = 8, Margin = new(16, 36, 16, 24), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 460, Children = { box, new Border { Height = 4 }, head, body } };
        if (action is not null) { action.HorizontalAlignment = HorizontalAlignment.Center; action.Margin = new(0, 8, 0, 0); panel.Children.Add(action); }
        return panel;
    }
}
