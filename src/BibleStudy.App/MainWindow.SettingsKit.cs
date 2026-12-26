using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The parts the pages of the settings are made of: a group (a heading, one line on what it is about, a card with rows) and the rows in it.
/// A row has a short name and, smaller under it, what it does. A row whose control is not there on this device hides, and so does a group without rows.
/// </summary>
public partial class MainWindow
{
    /// <summary>A setting as the search knows it.</summary>
    internal sealed class SetEntry
    {
        public required Control Target { get; init; }
        public required Func<string?> Title { get; init; }
        public string Hint { get; init; } = "";
        public string Words { get; init; } = "";
        public Func<bool> Shows { get; set; } = () => true;
        public SetGroup Group { get; set; } = null!;
        public int Area { get; set; }
    }

    /// <summary>A row before it is put into a group.</summary>
    internal sealed class SetRow
    {
        public required Control View { get; init; }
        /// <summary>The row is there while one of these is.</summary>
        public required Control[] Follows { get; init; }
        public SetEntry[] Entries { get; init; } = [];
        /// <summary>Belongs to the row above it: set in a little.</summary>
        public bool Sub { get; set; }
        /// <summary>Comes without the room of a row around it (a list that brings its own rows).</summary>
        public bool Bare { get; init; }
        /// <summary>Goes on with the row above it: no line between them.</summary>
        public bool Joined { get; set; }
    }

    internal sealed class SetGroup
    {
        public required Control Root { get; init; }
        public required string? Title { get; init; }
        public required List<SetEntry> Entries { get; init; }
    }

    static bool SetShows(Control c) => c.IsVisible && c is not TextBlock { Text: null or "" };

    /// <summary>A group: the heading (none when the page has only one), a line on what it is about, and the card with its rows.</summary>
    internal SetGroup Group(string? title, string? about, params SetRow?[] rows) => GroupUnder(title is null ? null : new TextBlock { Text = title }, about, rows);

    internal SetGroup GroupUnder(TextBlock? heading, string? about, params SetRow?[] rows)
    {
        var list = new StackPanel();
        var root = new StackPanel { Spacing = 6 };
        if (heading is not null) { heading.Classes.Add("setheading"); root.Children.Add(Out(heading)); }
        if (about is not null) root.Children.Add(new TextBlock { Text = about, Classes = { "caption", "setabout" }, TextWrapping = TextWrapping.Wrap });
        root.Children.Add(new Border { Classes = { "card", "setcard" }, Child = list });
        var frames = new List<(Border Frame, SetRow Row)>();
        foreach (var row in rows.OfType<SetRow>())
        {
            var frame = new Border { Classes = { "setrow" }, Child = row.View };
            frame.Classes.Set("sub", row.Sub); frame.Classes.Set("bare", row.Bare); frame.Classes.Set("joined", row.Joined);
            list.Children.Add(frame);
            frames.Add((frame, row));
        }
        void Fit()
        {
            var first = true;
            foreach (var (frame, row) in frames)
            {
                frame.IsVisible = row.Follows.Any(SetShows);
                if (!frame.IsVisible) continue;
                frame.Classes.Set("first", first);
                first = false;
            }
            root.IsVisible = !first;
        }
        foreach (var c in frames.SelectMany(f => f.Row.Follows).Distinct())
            c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty || e.Property == TextBlock.TextProperty) Fit(); };
        Fit();
        var group = new SetGroup { Root = root, Title = heading?.Text, Entries = [.. frames.SelectMany(f => f.Row.Entries)] };
        foreach (var (frame, row) in frames)
            foreach (var e in row.Entries)
            {
                e.Group = group;
                e.Shows = () => frame.IsVisible && e.Target.IsVisible;
            }
        return group;
    }

    /// <summary>Takes a control out of the holder in the XAML (or wherever it stood) to put it into its row.</summary>
    static T Out<T>(T c) where T : Control
    {
        if (c.Parent is Panel p) p.Children.Remove(c);
        else if (c.Parent is Decorator d) d.Child = null;
        return c;
    }

    static (Control Words, TextBlock Title) SetWords(string title, string? hint)
    {
        var name = new TextBlock { Text = title, Classes = { "setname" }, TextWrapping = TextWrapping.Wrap };
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (!string.IsNullOrEmpty(hint)) words.Children.Add(new TextBlock { Text = hint, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
        return (words, name);
    }

    static SetEntry Entry(Control target, string title, string? hint, string words = "") => new() { Target = target, Title = () => title, Hint = hint ?? "", Words = words };

    /// <summary>A switch; without a title the text it has in the XAML is its name. With <paramref name="under"/> it belongs to that switch and works only while that is on.</summary>
    internal SetRow Switch(CheckBox check, string? title = null, string? hint = null, CheckBox? under = null, string words = "")
    {
        title ??= check.Content as string ?? "";
        Out(check);
        check.Classes.Add("switch");
        check.Content = SetWords(title, hint).Words;
        AutomationProperties.SetName(check, title);
        if (under is not null)
        {
            check.IsEnabled = under.IsChecked == true;
            under.IsCheckedChanged += (_, _) => check.IsEnabled = under.IsChecked == true;
        }
        return new() { View = check, Follows = [check], Sub = under is not null, Entries = [Entry(check, title, hint, words)] };
    }

    /// <summary>Something to choose: at the right of its name, or under it where that is too narrow.</summary>
    internal SetRow Pick(Control control, string title, string? hint = null, bool under = false, bool sub = false, string words = "")
    {
        Out(control);
        AutomationProperties.SetName(control, title);
        var (label, name) = SetWords(title, hint);
        Control view = control;
        if (control is ComboBox box)
        {
            box.HorizontalAlignment = HorizontalAlignment.Stretch;
            view = new Border { Classes = { "pill" }, MinWidth = 200, Child = box };
        }
        else if (control is WrapPanel && !under) control.HorizontalAlignment = HorizontalAlignment.Left;
        if (ToolTip.GetTip(control) as string == hint) ToolTip.SetTip(control, null);
        return new() { View = new SettingRow(label, name, view, under), Follows = [control], Sub = sub, Entries = [Entry(control, title, hint, words)] };
    }

    /// <summary>A slider over the whole width; the text above it names the value.</summary>
    internal SetRow Slide(TextBlock label, Slider slider, string words = "")
    {
        Out(label); Out(slider);
        slider.Width = double.NaN;
        slider.HorizontalAlignment = HorizontalAlignment.Stretch;
        label.Classes.Add("setname");
        // the name for the search is the text before the value changes it ("Schriftgröße: 22" is found as well)
        return new() { View = new StackPanel { Children = { label, slider } }, Follows = [slider], Entries = [new() { Target = label, Title = () => label.Text, Hint = ToolTip.GetTip(slider) as string ?? "", Words = words }] };
    }

    /// <summary>A button with what it does; its text can be short because the name beside it says the rest.</summary>
    internal SetRow Do(Button button, string title, string? hint = null, string? text = null)
    {
        // the tip becomes the line under the name; next to a shorter line it stays a tip
        if (hint is null) { hint = ToolTip.GetTip(button) as string; ToolTip.SetTip(button, null); }
        if (text is not null) button.Content = text;
        return Pick(button, title, hint);
    }

    /// <summary>Several buttons in a row, as they are.</summary>
    internal SetRow Buttons(params Button[] buttons)
    {
        var row = new ButtonRow();
        foreach (var b in buttons) row.Children.Add(Out(b));
        return new() { View = row, Follows = buttons, Entries = [.. buttons.Select(b => new SetEntry { Target = b, Title = () => b.Content as string, Hint = ToolTip.GetTip(b) as string ?? "" })] };
    }

    /// <summary>The row goes on with the one above it (what can be done with what was chosen there).</summary>
    static SetRow Joined(SetRow row) { row.Joined = true; return row; }

    /// <summary>A line that tells the state; not there while it is empty.</summary>
    internal static SetRow Info(TextBlock text)
    {
        Out(text);
        text.TextWrapping = TextWrapping.Wrap;
        return new() { View = text, Follows = [text], Joined = true };
    }

    /// <summary>An explanation under a setting.</summary>
    internal static SetRow Note(string text, Control? with = null)
    {
        var note = new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        return new() { View = note, Follows = [with ?? note], Joined = true };
    }

    /// <summary>A field and its button in one line.</summary>
    internal SetRow Field(TextBox box, string title, string? hint, params Button[] buttons)
    {
        var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = buttons.Length > 0 ? 8 : 0 };
        box.Width = double.NaN;
        line.Children.Add(Out(box));
        if (buttons.Length > 0)
        {
            var row = new ButtonRow();
            foreach (var b in buttons) row.Children.Add(Out(b));
            Grid.SetColumn(row, 1);
            line.Children.Add(row);
        }
        AutomationProperties.SetName(box, title);
        var (words, name) = SetWords(title, hint);
        return new() { View = new SettingRow(words, name, line, under: true), Follows = [box], Entries = [Entry(box, title, hint)] };
    }

    /// <summary>Anything else over the whole width. <paramref name="bare"/>: it brings its own rows and their room.</summary>
    internal static SetRow Whole(Control control, bool bare = false, params SetEntry[] entries)
    {
        Out(control);
        control.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new() { View = control, Follows = [control], Bare = bare, Entries = entries };
    }

    /// <summary>What few people need: closed at first, a tap opens it (and the search does).</summary>
    internal SetRow Fold(string title, string? hint, params SetRow[] rows)
    {
        var body = new StackPanel { Spacing = 12, IsVisible = false, Margin = new(0, 12, 0, 4) };
        foreach (var r in rows)
        {
            body.Children.Add(r.View);
            var row = r;
            void Fit() => row.View.IsVisible = row.Follows.Any(SetShows);
            foreach (var c in r.Follows.Where(c => c != r.View)) c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Fit(); };
        }
        var (words, name) = SetWords(title, hint);
        var chevron = new Icon { Data = Geometry.Parse(IcoChevron), IconSize = 15, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6, RenderTransformOrigin = RelativePoint.Center };
        var head = new Button { Classes = { "setfold" }, Content = new SettingRow(words, name, chevron, under: false) };
        AutomationProperties.SetName(head, title);
        void Open(bool on)
        {
            body.IsVisible = on;
            chevron.RenderTransform = new RotateTransform(on ? 90 : 0);
            if (on && SettingsHost.IsEffectivelyVisible) Motion.Enter(body, 0, -6);
        }
        head.Click += (_, _) => Open(!body.IsVisible);
        _setFolds.Add((body, () => { if (!body.IsVisible) Open(true); }));
        return new() { View = new StackPanel { Children = { head, body } }, Follows = [.. rows.SelectMany(r => r.Follows)], Entries = [Entry(head, title, hint), .. rows.SelectMany(r => r.Entries)] };
    }
}
