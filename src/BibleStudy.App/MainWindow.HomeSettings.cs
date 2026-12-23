using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core;

namespace BibleStudy.App;

/// <summary>
/// The settings of the start page: every block above the books can be left out, some of them in parts, and moved up or down. The books themselves
/// always stay. A small card on the start page says once that this exists.
/// </summary>
public partial class MainWindow
{
    static readonly Dictionary<string, (string Name, string Hint)> HomeNames = new()
    {
        [HomeLayout.Hero] = (K("Begrüßung"), K("Die große Karte mit Begrüßung und „Weiterlesen“")),
        [HomeLayout.Greeting] = (K("Tagesgruß („Guten Tag“)"), ""),
        [HomeLayout.Continue] = (K("Knopf „Weiterlesen“"), ""),
        [HomeLayout.Progress] = (K("Lesefortschritt"), ""),
        [HomeLayout.Daily] = (K("Vers des Tages"), K("Jeden Tag ein anderer Vers")),
        [HomeLayout.Journey] = (K("Lesereise"), K("Dein Weg durch alle Bücher als Linie")),
        [HomeLayout.Discover] = (K("Entdecken"), K("Karten zu besonderen Ansichten")),
        [HomeLayout.Globe] = (K("Bibel-Globus"), ""),
        [HomeLayout.Lineage] = (K("Von Adam bis Jesus"), ""),
        [HomeLayout.Art] = (K("Mein Kunstwerk"), ""),
        [HomeLayout.Recent] = (K("Weiterarbeiten"), K("Woran du zuletzt gearbeitet hast")),
        [HomeLayout.Due] = (K("Leseplan und fällige Verse"), ""),
        [HomeLayout.Documents] = (K("Dokumente"), ""),
        [HomeLayout.Marks] = (K("Markierungen"), ""),
    };

    readonly Dictionary<string, CheckBox> _homeChecks = [];
    readonly Dictionary<string, (Control Row, Button Up, Button Down)> _homeRows = [];
    StackPanel? _homeRowList;
    Border? _homeCard;
    bool _homeSettingsQuiet;   // the switches are being set to the saved state, not by the person

    /// <summary>The card "Start page"; the last of the cards, after the favourite translations (its number in the areas of the settings).</summary>
    void InitHomeSettings()
    {
        _homeRowList = new StackPanel { Spacing = 6 };
        foreach (var (id, parts) in HomeLayout.Blocks) _homeRowList.Children.Add(HomeRow(id, parts));

        var look = new Button { Content = L("Startseite ansehen"), Classes = { "primary" } };
        look.Click += (_, _) => ShowHome();
        var reset = new Button { Content = L("Standard wiederherstellen") };
        reset.Click += (_, _) => { _settings.HomeOrder = []; _settings.HomeHidden = []; HomeLayoutChanged(); };

        // the switch for the start of the program belongs to the start page too: it moves here from "Reading and behavior"
        (StartHomeCheck.Parent as Panel)?.Children.Remove(StartHomeCheck);
        _homeCard = new Border
        {
            Classes = { "card" },
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Classes = { "eyebrow" }, Text = L("STARTSEITE") },
                    new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Text = L("Schalte aus, was du nicht brauchst, und ordne den Rest mit den Pfeilen.") },
                    StartHomeCheck,
                    _homeRowList,
                    HomeBooksRow(),
                    new ButtonRow { Children = { look, reset } },
                },
            },
        };
        SettingsStack.Children.Add(_homeCard);
        RefreshHomeSettings();
    }

    /// <summary>A block: its switch, the arrows, and under it the switches of its parts.</summary>
    Border HomeRow(string id, string[] parts)
    {
        var (name, hint) = HomeNames[id];
        var words = new StackPanel { Spacing = 1, Children = { new TextBlock { Text = L(name), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = L(hint), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap } } };
        var check = HomeCheck(id, words);
        check.VerticalAlignment = VerticalAlignment.Center;
        var up = HomeArrow(id, -1, "M6 15l6-6 6 6", L("{0} nach oben", L(name)));
        var down = HomeArrow(id, 1, "M6 9l6 6 6-6", L("{0} nach unten", L(name)));
        Grid.SetColumn(up, 1); Grid.SetColumn(down, 2);
        var inside = new StackPanel { Spacing = 2, Children = { new Grid { ColumnDefinitions = new("*,Auto,Auto"), Children = { check, up, down } } } };
        foreach (var p in parts)
        {
            var part = HomeCheck(p, new TextBlock { Text = L(HomeNames[p].Name), TextWrapping = TextWrapping.Wrap });
            part.Margin = new(28, 0, 0, 0);
            inside.Children.Add(part);
        }
        var row = HomeFrame(inside);
        _homeRows[id] = (row, up, down);
        return row;
    }

    CheckBox HomeCheck(string id, Control content)
    {
        var check = new CheckBox { Content = content };
        AutomationProperties.SetName(check, L(HomeNames[id].Name));
        check.IsCheckedChanged += (_, _) =>
        {
            if (_homeSettingsQuiet) return;
            _settings.HomeHidden.Remove(id);
            if (check.IsChecked != true) _settings.HomeHidden.Add(id);
            HomeLayoutChanged();
        };
        return _homeChecks[id] = check;
    }

    Button HomeArrow(string id, int by, string icon, string tip)
    {
        var b = new Button
        {
            Classes = { "tool" }, Width = 40, Height = 40, Padding = new(0), VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Icon { Data = Geometry.Parse(icon), IconSize = 18 },
        };
        ToolTip.SetTip(b, tip); AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => { _settings.HomeOrder = HomeLayout.Move(_settings.HomeOrder, id, by); HomeLayoutChanged(); };
        return b;
    }

    /// <summary>The last row, without a switch: the books cannot be left out.</summary>
    Border HomeBooksRow() => HomeFrame(new StackPanel
    {
        Spacing = 1,
        Children =
        {
            new TextBlock { Text = L("Altes und Neues Testament"), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = L("Immer da: Hier wählst du die Bücher aus."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
        },
    });

    Border HomeFrame(Control child)
    {
        var frame = new Border { CornerRadius = new(12), BorderThickness = new(1), Padding = new(12, 8), Child = child };
        frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return frame;
    }

    void HomeLayoutChanged()
    {
        SaveSettings();
        RefreshHomeSettings();
        if (Home.IsVisible) ShowHome(leaveWork: false);   // it lies behind the settings and is there again when they close
    }

    /// <summary>Shows the saved state (also when it came from another device). The rows are moved, not built anew: the focus and the place on the page stay.</summary>
    void RefreshHomeSettings()
    {
        if (_homeRowList is not { } list) return;
        _homeSettingsQuiet = true;
        try
        {
            foreach (var (id, check) in _homeChecks)
            {
                check.IsChecked = !_settings.HomeHidden.Contains(id);
                if (id.IndexOf('.') is > 0 and var dot) check.IsEnabled = !_settings.HomeHidden.Contains(id[..dot]);
            }
        }
        finally { _homeSettingsQuiet = false; }
        var order = HomeLayout.Order(_settings.HomeOrder);
        for (var i = 0; i < order.Count; i++)
        {
            var (row, up, down) = _homeRows[order[i]];
            var at = list.Children.IndexOf(row);
            if (at != i) list.Children.Move(at, i);
            up.IsEnabled = i > 0; down.IsEnabled = i < order.Count - 1;
        }
    }

    /// <summary>The note on the start page that it can be arranged: until it was answered once (and not at the same start as the question about the landscapes).</summary>
    void PrepareHomeHint() => Home.Hint = _settings.HomeHintSeen || SceneQuestionThisStart ? null : adjust =>
    {
        _settings.HomeHintSeen = true; SaveSettings();
        if (adjust && _homeCard is { } card) ShowSetting(card);
    };
}
