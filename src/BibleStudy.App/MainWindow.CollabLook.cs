using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The look of "Zusammen studieren": round call buttons with their name under them (microphone, camera, screen, voice message, as in
/// FaceTime), a wide capsule to talk while held, small tinted capsules for the rest, round faces for the people in the room.
/// The styles are at the end of PanelStyles.axaml (callbtn, ptt, softpill, leavepill).
/// </summary>
public partial class MainWindow
{
    static readonly Geometry ScreenShape = Geometry.Parse("M3 4h18v12H3z M8 20h8 M12 16v4");
    static readonly Geometry WaveShape = Geometry.Parse("M4 10v4 M8 7v10 M12 4v16 M16 7v10 M20 10v4");
    static readonly Geometry StopShape = Geometry.Parse("M7 7h10v10H7z");
    static readonly Geometry ExpandShape = Geometry.Parse("M15 3h6v6 M9 21H3v-6 M21 3l-7 7 M3 21l7-7");
    static readonly Geometry LeaveShape = Geometry.Parse("M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4 M16 17l5-5-5-5 M21 12H9");
    static readonly Geometry CheckShape = Geometry.Parse("M5 12.5l4.5 4.5L19 7.5");
    const string IcoSpeaker = "M11 5L6 9H2v6h4l5 4z M15.5 8.5a5 5 0 0 1 0 7 M19 5a10 10 0 0 1 0 14";
    const string IcoSliders = "M4 21v-7 M4 10V3 M12 21v-9 M12 8V3 M20 21v-5 M20 12V3 M1 14h6 M9 8h6 M17 16h6";

    /// <summary>A round call button with its name under it; <see cref="SetCall"/> switches it between off (soft) and on (filled).</summary>
    static Button CallButton(Geometry shape, string label)
    {
        var glyph = new Icon { Data = shape, IconSize = 21, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var circle = new Border { Classes = { "callcircle" }, Child = glyph, HorizontalAlignment = HorizontalAlignment.Center };
        var text = new TextBlock { Classes = { "calllabel" }, Text = label, HorizontalAlignment = HorizontalAlignment.Center,  MaxLines = 1 };
        // a long name ("Sprachnachricht") in a narrow panel gets a little smaller instead of cut
        var fit = new Viewbox { Child = text, StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
        var b = new Button { Classes = { "callbtn" }, Content = new StackPanel { Spacing = 6, Children = { circle, fit } } };
        Avalonia.Automation.AutomationProperties.SetName(b, label);
        return b;
    }

    /// <summary>Sets the state of a call button: on (filled), recording (red), its name and, if given, its symbol.</summary>
    static void SetCall(Button b, bool on, string label, string action, Geometry? shape = null, bool rec = false)
    {
        b.Classes.Set("on", on && !rec);
        b.Classes.Set("rec", rec);
        if (b.Content is StackPanel { Children: [Border { Child: Icon glyph }, Viewbox { Child: TextBlock text }] })
        {
            text.Text = label;
            if (shape is not null) glyph.Data = shape;
        }
        // what a click does now, for screen readers (the tooltip keeps the longer explanation)
        Avalonia.Automation.AutomationProperties.SetName(b, action);
    }

    /// <summary>A small tinted capsule with a symbol and a word ("Video festhalten", "Hingehen").</summary>
    static Button SoftPill(Geometry shape, string text, bool on = false)
    {
        var b = new Button { Classes = { "softpill" } };
        SetPill(b, shape, text, on);
        return b;
    }

    static void SetPill(Button b, Geometry shape, string text, bool on)
    {
        b.Classes.Set("on", on);
        b.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children =
            {
                new Icon { Data = shape, IconSize = 14, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        Avalonia.Automation.AutomationProperties.SetName(b, text);
    }

    /// <summary>A round face in the person's color with the first letter of the name (the own one says "Du" in its tooltip).</summary>
    static Border Face(string name, Color ink, double size = 34)
    {
        var letter = name.Trim() is { Length: > 0 } n ? char.ToUpper(n[0]).ToString() : "?";
        return new Border
        {
            Width = size, Height = size, CornerRadius = new(size / 2), Background = new SolidColorBrush(ink), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = letter, Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = Math.Round(size * 0.42), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
    }

    /// <summary>The faces of everyone in the room, a little overlapping (as a group in Messages).</summary>
    Control FaceStack()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var first = true;
        foreach (var p in _people.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Take(5))
        {
            var face = Face(p.Name, p.Ink, 32);
            face.BorderThickness = new(2);
            face.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsSurface2"));
            face.Margin = new(first ? 0 : -9, 0, 0, 0);
            ToolTip.SetTip(face, p.Name);
            row.Children.Add(face);
            first = false;
        }
        if (row.Children.Count == 0)
        {
            var dot = new Border { Width = 12, Height = 12, CornerRadius = new(6), Background = LiveBrush, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(dot);
        }
        return row;
    }

    /// <summary>A small label with a symbol ("Freund", "leitet") beside a name.</summary>
    Control Tag(string icon, string text)
    {
        var glyph = new Icon { Data = Geo(icon), IconSize = 11, VerticalAlignment = VerticalAlignment.Center };
        glyph.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var label = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        var chip = new Border { Padding = new(7, 2), CornerRadius = new(9), VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { glyph, label } } };
        chip.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
        return chip;
    }
}
