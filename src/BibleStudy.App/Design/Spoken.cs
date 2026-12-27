using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace BibleStudy.App;

/// <summary>
/// The names a screen reader speaks. Avalonia names a button after its content, and a button that holds an icon beside a word was read out as
/// "Avalonia.Controls.StackPanel". Here every button, field and list of the whole program gets its name when it appears: the words it
/// shows, else its tooltip, else its hint text. A name given by hand always stays.
/// </summary>
static class Spoken
{
    /// <summary>The name given here, to tell it from one given by hand.</summary>
    static readonly AttachedProperty<string?> GivenProperty = AvaloniaProperty.RegisterAttached<Control, string?>("GivenName", typeof(Spoken));

    static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        Control.LoadedEvent.AddClassHandler<Button>((c, _) => Give(c));
        Control.LoadedEvent.AddClassHandler<TextBox>((c, _) => Give(c));
        Control.LoadedEvent.AddClassHandler<ComboBox>((c, _) => Give(c));
        Control.LoadedEvent.AddClassHandler<Slider>((c, _) => Give(c));
        Control.LoadedEvent.AddClassHandler<NumericUpDown>((c, _) => Give(c));
        // the words of a button change while it is shown (the chapter, "play" and "pause"): at the latest when it is reached they are right
        InputElement.GotFocusEvent.AddClassHandler<Control>((c, e) => { if (ReferenceEquals(e.Source, c)) Give(c); }, RoutingStrategies.Bubble, handledEventsToo: true);
        ToolTip.TipProperty.Changed.AddClassHandler<Button>((c, _) => { if (c.IsLoaded) Give(c); });
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((t, _) =>
        {
            if (!t.IsLoaded) return;
            // a few steps are enough: the words lie close under their button
            Visual? v = t;
            for (var i = 0; i < 6 && (v = v.GetVisualParent()) is not null; i++)
                if (v is Button b) { Give(b); return; }
        });
    }

    static void Give(Control c)
    {
        if (c is not (Button or TextBox or ComboBox or Slider or NumericUpDown)) return;
        var now = AutomationProperties.GetName(c);
        if (!string.IsNullOrEmpty(now) && now != c.GetValue(GivenProperty)) return;   // given by hand
        var name = NameOf(c);
        if (name == now || string.IsNullOrEmpty(name) && string.IsNullOrEmpty(now)) return;
        c.SetValue(GivenProperty, name);
        AutomationProperties.SetName(c, name);
    }

    /// <summary>What a control is called: its words, its tooltip or its hint text.</summary>
    public static string? NameOf(Control c)
    {
        var tip = (ToolTip.GetTip(c) as string)?.Split('\n')[0].Trim();
        if (string.IsNullOrEmpty(tip)) tip = null;
        // only what it is: "Zurück (Alt+←). Rechtsklick: …" is "Zurück"
        if (tip is not null) foreach (var end in new[] { " (", ". " }) if (tip.IndexOf(end, StringComparison.Ordinal) is var cut and > 2) tip = tip[..cut];
        return c switch
        {
            TextBox box => string.IsNullOrWhiteSpace(box.PlaceholderText) ? tip ?? LabelBefore(c) : box.PlaceholderText,
            ComboBox combo => tip ?? LabelBefore(c) ?? combo.PlaceholderText,
            Slider or NumericUpDown => tip ?? LabelBefore(c),
            _ => Words(c) ?? tip,
        };
    }

    /// <summary>The label that stands right before a field: in its own row, or on the line above.</summary>
    static string? LabelBefore(Control c)
    {
        Visual at = c;
        for (var i = 0; i < 2 && at.GetVisualParent() is { } parent; i++, at = parent)
        {
            if (parent is not Panel panel || at is not Control self) continue;
            var before = panel.Children.IndexOf(self) - 1;
            if (before >= 0 && panel.Children[before] is TextBlock { IsVisible: true, Text: { Length: > 0 and < 80 } text } && text.Any(char.IsLetterOrDigit)) return text.Trim().TrimEnd(':');
        }
        return null;
    }

    /// <summary>The words shown inside, without lone signs such as "+" or "×".</summary>
    static string? Words(Control c)
    {
        if (c is ContentControl { Content: string s }) return s.Any(char.IsLetterOrDigit) ? s : null;
        var parts = new List<string>();
        Collect(c, parts);
        return parts.Any(p => p.Any(char.IsLetterOrDigit)) ? string.Join(", ", parts.Where(p => p.Any(char.IsLetterOrDigit)).Distinct()) : null;
    }

    static void Collect(Visual from, List<string> parts)
    {
        foreach (var v in from.GetVisualChildren())
        {
            if (!v.IsVisible) continue;
            if (v is TextBlock t)
            {
                var text = t.Text is { Length: > 0 } plain ? plain : t.Inlines?.Text;
                if (!string.IsNullOrWhiteSpace(text)) parts.Add(text.Trim());
            }
            else Collect(v, parts);
        }
    }
}
