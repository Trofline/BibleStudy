using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Full-size cross-reference graph: a growing network around chapters, or an arc diagram of the whole Bible.</summary>
public sealed class GraphView : UserControl
{
    public event Action<string, int>? OpenChapter;
    public event Action? BuildRequested, CloseRequested;

    CrossRefGraph? _graph;
    Func<string, string> _bookName = s => s;
    int _center;
    int _arcBook = -1;
    int _selected = -1;

    readonly NetworkCanvas _net = new();
    readonly ArcCanvas _arc = new();
    readonly RefNetView _otnt = new() { IsVisible = false };
    readonly ChordView _chord = new() { IsVisible = false };
    readonly ForceGraphView _force = new() { IsVisible = false };
    readonly ToggleButton _chordBtn = new() { Content = L("Kreis") };
    readonly ToggleButton _authorBtn = new() { Content = L("Autoren") };
    readonly ToggleButton _wordBtn = new() { Content = L("Wort-Netz") };
    readonly ToggleButton _personBtn = new() { Content = L("Personen-Netz") };
    readonly ToggleButton _topicBtn = new() { Content = L("Themen-Netz") };
    readonly TextBox _netInput = new() { Width = 230, IsVisible = false };
    readonly Button _netGo = new() { Content = L("Zeigen"), Classes = { "primary" }, IsVisible = false };
    bool _promptShown;
    /// <summary>kind ("word", "person", "topic"), key, expand, status report → the nodes and edges to show (null: nothing found).</summary>
    public Func<string, string, bool, Action<string>, Task<NetData?>>? NetProvider { get; set; }
    /// <summary>A node of a word, person or topic network was asked to be opened: kind, key.</summary>
    public event Action<string, string>? NetOpen;
    readonly ToggleButton _otntBtn = new() { Content = L("AT ↔ NT") };
    readonly ComboBox _strengthBox = new() { ItemsSource = new[] { L("alle Verweise"), L("ab 10 je Buchpaar"), L("ab 30 je Buchpaar"), L("ab 100 je Buchpaar") }, SelectedIndex = 1, Width = 170, IsVisible = false };
    int _mode;   // 0 network, 1 arcs, 2 Old Testament ↔ New Testament
    /// <summary>The verses of a book are asked for in the search.</summary>
    public event Action<string>? OtNtBookPicked;
    /// <summary>kind ("word", "person", "topic"), the node, the node in the middle (null: none, or it is the node itself) → the verses behind it.</summary>
    public Func<string, string, string?, Task<IReadOnlyList<StudyPair>>>? NetVerses { get; set; }
    /// <summary>The verses behind what was clicked, beside the picture (on a narrow page below it).</summary>
    public GraphStudyPanel Study { get; } = new() { IsVisible = false };
    readonly Button _versesBtn = new() { Content = L("Verse dazu"), Classes = { "primary" } };
    bool _studyHigh;
    int _studyVersion;
    readonly ToggleButton _netBtn = new() { Content = L("Netzwerk"), IsChecked = true };
    readonly ToggleButton _arcBtn = new() { Content = L("Bogen") };
    readonly ComboBox _dirBox = new() { ItemsSource = new[] { L("Von hier"), L("Hierher"), L("Beide") }, SelectedIndex = 2, Width = 110 };
    readonly Slider _countSlider = new() { Minimum = 4, Maximum = 40, Value = 14, Width = 140, TickFrequency = 1, IsSnapToTickEnabled = true };
    readonly TextBlock _countLabel = new() { Text = L("Anzahl 14") };
    readonly ComboBox _bookBox = new() { Width = 170, IsVisible = false };
    readonly Slider _arcSlider = new() { Minimum = 10000, Maximum = 344000, Value = 90000, Width = 150, IsVisible = false };
    readonly TextBlock _hint = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _detailTitle = new() { FontWeight = FontWeight.SemiBold, FontSize = 15 };
    readonly TextBlock _detailInfo = new() { FontSize = 12 };
    readonly WrapPanel _detailChips = new();
    readonly WrapPanel _detailActions = new();
    readonly Button _expandBtn = new() { Content = L("Erweitern") };
    readonly Button _centerBtn = new() { Content = L("Als Zentrum") };
    readonly Button _openBtn = new() { Content = L("Im Text öffnen") };
    readonly Button _resetBtn = new() { Content = L("Zurücksetzen") };
    readonly Border _detail = new() { CornerRadius = new(12), Padding = new(14, 10), Margin = new(16, 0, 16, 8), IsVisible = false };
    readonly StackPanel _buildPanel = new() { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 460 };
    readonly TextBlock _buildText = new() { TextWrapping = TextWrapping.Wrap };
    readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, IsVisible = false };
    readonly Button _buildBtn = new() { Content = L("Querverweis-Daten laden"), HorizontalAlignment = HorizontalAlignment.Left };
    bool _loadingBooks;
    readonly Grid _viewRow = new() { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8, IsVisible = false, Margin = new(12, 8, 12, 2) };
    readonly ComboBox _viewPicker = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _backBtn = new() { Content = L("← Zum Text") };
    readonly Border _hintRow = new() { Height = 24, Padding = new(16, 0) };
    readonly Grid _detailHead = new() { ColumnDefinitions = new("*,Auto"), Background = Brushes.Transparent };
    readonly Icon _detailChevron = new() { Data = Geometry.Parse("M6 15l6-6 6 6"), IconSize = 18, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0), IsVisible = false };
    bool _detailFolded;
    bool _picking;
    readonly ScrollViewer _legendScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly ScrollViewer _detailScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    WrapPanel _strip = null!;
    Control[] _views = [];
    bool? _narrow;
    bool _low;

    /// <summary>
    /// A phone: the eight kinds of graph do not fit in one row (Elias: the last one was cut off under the arrow of the row). There the row
    /// above is back, a list to pick the kind and an icon to reset; the hint may take up to three lines; the legend is one row that slides;
    /// and the details of a chapter are a card whose head (chapter and counts) always shows and whose chips fold away with a tap on the
    /// head, so the picture gets the room. The room under the floating bottom bar comes from the window (Padding, see UpdateGlassFloat).
    /// </summary>
    void FitToWidth()
    {
        // low as well (a phone held sideways): the two rows of buttons, the legend and the details left nothing for the picture
        var low = Bounds.Height is > 0 and < 420;
        var narrow = Bounds.Width is > 0 and < 600 || low;
        _detailScroll.MaxHeight = low ? Math.Max(60, Bounds.Height * 0.25) : Bounds.Width < 600 ? Math.Max(110, Bounds.Height * 0.3) : Math.Max(80, Bounds.Height * 0.25);
        if (low && !_low) { _detailFolded = true; FoldDetail(true); }
        _low = low;
        FitStudy();
        if (narrow == _narrow) return;
        _narrow = narrow;
        foreach (var v in _views) (v.Parent as Panel)?.Children.Remove(v);
        (_resetBtn.Parent as Panel)?.Children.Remove(_resetBtn);
        if (narrow)
        {
            _backBtn.Margin = _resetBtn.Margin = default;
            _backBtn.Content = new Icon { Data = Geometry.Parse("M19 12H5 M12 19l-7-7 7-7"), IconSize = 20 };
            _resetBtn.Content = new Icon { Data = Geometry.Parse("M3 12a9 9 0 1 0 3-6.7L3 8 M3 3v5h5"), IconSize = 18 };
            ToolTip.SetTip(_backBtn, L("Zum Text"));
            ToolTip.SetTip(_resetBtn, L("Zurücksetzen"));
            Grid.SetColumn(_backBtn, 0); Grid.SetColumn(_viewPicker, 1); Grid.SetColumn(_resetBtn, 2);
            _viewRow.Children.Add(_backBtn); _viewRow.Children.Add(_viewPicker); _viewRow.Children.Add(_resetBtn);
        }
        else
        {
            _viewRow.Children.Clear();
            _backBtn.Content = L("← Zum Text");
            _resetBtn.Content = L("Zurücksetzen");
            ToolTip.SetTip(_backBtn, null); ToolTip.SetTip(_resetBtn, null);
            for (var i = _views.Length - 1; i >= 0; i--) { _views[i].Margin = new(0, 0, i == 0 ? 16 : i == _views.Length - 1 ? 16 : 4, 4); _strip.Children.Insert(0, _views[i]); }
            _resetBtn.Margin = new(0, 0, 10, 4);
            _strip.Children.Add(_resetBtn);
        }
        foreach (var b in new[] { _backBtn, _resetBtn }) b.VerticalAlignment = VerticalAlignment.Center;
        _viewRow.IsVisible = narrow;
        _strip.Margin = narrow ? new(12, 6, 12, 0) : new(16, 10, 16, 6);
        _hintRow.Height = narrow ? double.NaN : 24;
        _hintRow.Padding = narrow ? new(12, 2, 12, 6) : new(16, 0);
        _hint.TextWrapping = narrow ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _hint.MaxLines = narrow ? 3 : 0;
        _legendScroll.HorizontalScrollBarVisibility = narrow ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled;
        _legendScroll.Margin = narrow ? new(0, 0, 0, 4) : default;
        _detail.Margin = narrow ? new(8, 0, 8, 6) : new(16, 0, 16, 8);
        _detail.Padding = narrow ? new(12, 8) : new(14, 10);
        _detailChevron.IsVisible = narrow;
        // the three buttons of a chapter fit in one row on a phone
        foreach (var b in _detailActions.Children.OfType<Button>())
        {
            if (narrow) { b.FontSize = 13; b.Padding = new(10, 5); }
            else { b.ClearValue(FontSizeProperty); b.ClearValue(PaddingProperty); }
        }
        FoldDetail(narrow && _detailFolded);
    }

    /// <summary>
    /// The list of verses stands at the right where there is the width for both, otherwise below the picture; there a tap on its head gives it
    /// the whole page and back. While it is open below, the details, the hint and the legend make room.
    /// </summary>
    void FitStudy()
    {
        var open = Study.IsVisible;
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var beside = w >= 640;
        DockPanel.SetDock(Study, beside ? Dock.Right : Dock.Bottom);
        Study.Width = beside ? Math.Clamp(w * 0.34, 300, 460) : double.NaN;
        Study.Height = beside ? double.NaN : _studyHigh ? Math.Max(160, h - 48) : Math.Max(160, h * 0.56);
        Study.BorderThickness = beside ? new(1, 0, 0, 0) : new(0, 1, 0, 0);
        Study.Fit(low: beside ? h < 480 : !_studyHigh);
        var below = open && !beside;
        _hintRow.IsVisible = !below;
        _legendScroll.IsVisible = !_low && !below;
        _strip.IsVisible = !(below && _studyHigh);
        _detail.IsVisible = _detailWanted && !below;
    }

    bool _detailWanted;

    /// <summary>The card with the details of a chapter or node; it waits while the list of verses has its place.</summary>
    void WantDetail(bool on) { _detailWanted = on; FitStudy(); if (Bounds.Width <= 0) _detail.IsVisible = on; }

    /// <summary>On a phone: the chips and buttons of the details fold away below their head (chapter and counts).</summary>
    void FoldDetail(bool folded)
    {
        _detailScroll.IsVisible = !folded;
        _detailChevron.RenderTransform = folded ? null : new RotateTransform(180);
    }

    public GraphView()
    {
        _hint.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _detailInfo.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        _detailTitle.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
        _detail.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
        _detail.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        _detail.BorderThickness = new(1);
        _buildText.Text = L("Für den Graphen werden einmalig die Querverweise aller Kapitel geladen (etwa 1.200 kleine Dateien, danach offline). Quelle: OpenBible.info, CC BY 4.0.");
        _buildBtn.Click += (_, _) => { _buildBtn.IsEnabled = false; _progress.IsVisible = true; BuildRequested?.Invoke(); };
        _buildPanel.Children.Add(_buildText); _buildPanel.Children.Add(_buildBtn); _buildPanel.Children.Add(_progress);

        var back = _backBtn;
        back.Click += (_, _) => CloseRequested?.Invoke();
        var strip = new WrapPanel { Margin = new(16, 10, 16, 6) };
        void Add(Control c, double right = 10) { c.Margin = new(0, 0, right, 4); c.VerticalAlignment = VerticalAlignment.Center; strip.Children.Add(c); }
        Add(back, 16); Add(_netBtn, 4); Add(_arcBtn, 4); Add(_otntBtn, 4); Add(_chordBtn, 4); Add(_authorBtn, 4); Add(_wordBtn, 4); Add(_personBtn, 4); Add(_topicBtn, 16); Add(_netInput, 6); Add(_netGo, 14); Add(_strengthBox); Add(_dirBox); Add(_countLabel, 6); Add(_countSlider, 14); Add(_bookBox); Add(_arcSlider, 14); Add(_resetBtn);
        _viewPicker.ItemsSource = new[] { _netBtn, _arcBtn, _otntBtn, _chordBtn, _authorBtn, _wordBtn, _personBtn, _topicBtn }.Select(b => (string)b.Content!).ToList();
        _viewPicker.SelectionChanged += (_, _) => { if (!_picking && _viewPicker.SelectedIndex >= 0 && _viewPicker.SelectedIndex != _mode) SetView(_viewPicker.SelectedIndex); };

        _detailActions.Children.Add(_versesBtn); _detailActions.Children.Add(_centerBtn); _detailActions.Children.Add(_expandBtn); _detailActions.Children.Add(_openBtn);
        foreach (var b in _detailActions.Children) b.Margin = new(0, 6, 8, 0);

        var host = new Grid { Children = { _net, _arc, _otnt, _chord, _force, _buildPanel } };
        var legend = new WrapPanel { Margin = new(16, 4, 16, 8) };
        foreach (var (c, name) in new[] { (BookCategory.Law, L("Gesetz")), (BookCategory.History, L("Geschichte")), (BookCategory.Poetry, L("Poesie")), (BookCategory.MajorProphets, L("Große Propheten")),
                     (BookCategory.MinorProphets, L("Kleine Propheten")), (BookCategory.Gospels, L("Evangelien")), (BookCategory.Acts, L("Apostelgeschichte")), (BookCategory.Paul, L("Paulus")),
                     (BookCategory.General, L("Briefe")), (BookCategory.Revelation, L("Offenbarung")) })
        {
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new(5), Background = new SolidColorBrush(HomeView.Colors[c]), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 5, 0) };
            var text = new TextBlock { Text = name, FontSize = 12, Margin = new(0, 0, 14, 0) };
            text.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsMuted"));
            legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, text } });
        }
        _legendScroll.Content = legend;
        _detail.Child = null;
        _detailChevron.RenderTransformOrigin = RelativePoint.Center;
        _detailChevron.Bind(Avalonia.Controls.Documents.TextElement.ForegroundProperty, this.GetResourceObservable("BsMuted"));
        var headText = new StackPanel { Children = { _detailTitle, _detailInfo } };
        Grid.SetColumn(_detailChevron, 1);
        _detailHead.Children.Add(headText); _detailHead.Children.Add(_detailChevron);
        _detailHead.Tapped += (_, _) => { if (_narrow != true) return; _detailFolded = !_detailFolded; FoldDetail(_detailFolded); };
        _detailInfo.TextWrapping = TextWrapping.Wrap;
        _detailScroll.Content = new StackPanel { Children = { _detailActions, _detailChips } };
        _detail.Child = new StackPanel { Children = { _detailHead, _detailScroll } };
        var bottom = new StackPanel { Children = { _detail, _legendScroll } };
        var dock = new DockPanel();
        var hintRow = _hintRow;
        hintRow.Child = _hint;
        DockPanel.SetDock(strip, Dock.Top); DockPanel.SetDock(_viewRow, Dock.Top); DockPanel.SetDock(hintRow, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom); DockPanel.SetDock(Study, Dock.Right);
        dock.Children.Add(_viewRow); dock.Children.Add(strip); dock.Children.Add(hintRow); dock.Children.Add(Study); dock.Children.Add(bottom); dock.Children.Add(host);
        Content = dock;
        _strip = strip;
        Study.CloseRequested += CloseStudy;
        Study.HeadTapped += () => { if (Bounds.Width >= 640) return; _studyHigh = !_studyHigh; FitStudy(); };
        Study.PartnerChosen += book =>
        {
            // the picture shows what the list shows
            if (_mode == 3) _chord.Choose(_studyBook, book);
            else if (_mode == 2) _otnt.Choose(_studyBook, book);
        };
        _versesBtn.Click += async (_, _) => { if (_mode >= 4) await StudyNodeAsync(_force.SelectedNode); else await StudyChapterAsync(_selected); };
        _views = [back, _netBtn, _arcBtn, _otntBtn, _chordBtn, _authorBtn, _wordBtn, _personBtn, _topicBtn];
        SizeChanged += (_, _) => FitToWidth();

        _netBtn.Click += (_, _) => SetView(0);
        _otntBtn.Click += (_, _) => SetView(2);
        _chordBtn.Click += (_, _) => SetView(3);
        _authorBtn.Click += (_, _) => SetView(4);
        _wordBtn.Click += (_, _) => SetView(5);
        _personBtn.Click += (_, _) => SetView(6);
        _topicBtn.Click += (_, _) => SetView(7);
        _chord.Picked += async (a, b) => await StudyBooksAsync(a, b);
        _chord.Hint += text => _hint.Text = text;
        _netGo.Click += async (_, _) => await LoadNetAsync(_netInput.Text ?? "", expand: false);
        _netInput.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await LoadNetAsync(_netInput.Text ?? "", expand: false); };
        _force.Hovered += text => { if (_mode >= 4) _hint.Text = text; };
        _force.Selected += async node => { ShowNetDetail(node); if (node is not null && (_mode == 4 || Study.IsVisible)) await StudyNodeAsync(node); };
        _force.Expand += async node => await LoadNetAsync(node.Key, expand: true);
        _strengthBox.SelectionChanged += (_, _) => DrawOtNt();
        _otnt.Hint += text => _hint.Text = text;
        _otnt.Picked += async (a, b) => await StudyBooksAsync(a, b);
        _arcBtn.Click += (_, _) => SetView(1);
        _dirBox.SelectionChanged += (_, _) => ResetNetwork();
        _countSlider.ValueChanged += (_, _) => { _countLabel.Text = L("Anzahl {0}", (int)_countSlider.Value); ResetNetwork(); };
        _arcSlider.ValueChanged += (_, _) => ReconfigureArcs();
        _bookBox.SelectionChanged += (_, _) => { if (!_loadingBooks) { _arcBook = _bookBox.SelectedIndex - 1; ReconfigureArcs(); } };
        _resetBtn.Click += (_, _) => { if (IsArc) { _arc.ResetView(); _arcBook = -1; _bookBox.SelectedIndex = 0; _selected = -1; CloseStudy(); WantDetail(false); ReconfigureArcs(); } else ResetNetwork(); };
        _centerBtn.Click += (_, _) => { if (_selected >= 0) { _center = _selected; ResetNetwork(); } };
        _expandBtn.Click += async (_, _) =>
        {
            if (_mode >= 5) { if (_force.SelectedNode is { } n) await LoadNetAsync(n.Key, expand: true); }
            else if (_selected >= 0 && _graph is not null) { _net.Expand(_graph, _selected, Direction, (int)_countSlider.Value); ShowDetail(_selected); }
        };
        _openBtn.Click += (_, _) =>
        {
            if (_mode >= 5) { if (_force.SelectedNode is { } n) NetOpen?.Invoke(_mode switch { 5 => "word", 6 => "person", _ => "topic" }, n.Key); }
            else OpenNode(_selected);
        };
        _net.Selected += async n => { _selected = n; ShowDetail(n); if (Study.IsVisible && n >= 0) await StudyChapterAsync(n); };
        _net.Open += OpenNode;
        _arc.Selected += async n => { _selected = n; await StudyChapterAsync(n); };
        _arc.BookPicked += b => { _arcBook = b; _bookBox.SelectedIndex = b + 1; ReconfigureArcs(); };
        _arc.Open += OpenNode;
        _arc.Hovered += text => _hint.Text = text;
        _net.Hovered += text => _hint.Text = text;
        SetView(0);
    }

    EdgeDirection Direction => _dirBox.SelectedIndex switch { 0 => EdgeDirection.Outgoing, 1 => EdgeDirection.Incoming, _ => EdgeDirection.Both };

    bool IsArc => _arcBtn.IsChecked == true;

    /// <summary>Shows the picture of the references between the testaments (also when the data arrives later).</summary>
    public void ShowOtNt() => SetView(2);

    void OpenNode(int node)
    {
        if (_graph is null || node < 0) return;
        var c = _graph.At(node);
        OpenChapter?.Invoke(c.Book, c.Chapter);
    }

    internal void SetView(int mode)
    {
        _mode = mode; _netRun++;
        var toggles = new[] { _netBtn, _arcBtn, _otntBtn, _chordBtn, _authorBtn, _wordBtn, _personBtn, _topicBtn };
        for (var i = 0; i < toggles.Length; i++) toggles[i].IsChecked = i == mode;
        _picking = true; _viewPicker.SelectedIndex = mode; _picking = false;
        var ready = _graph is not null;
        _net.IsVisible = mode == 0 && ready; _arc.IsVisible = mode == 1 && ready; _otnt.IsVisible = mode == 2 && ready; _chord.IsVisible = mode == 3 && ready;
        _force.IsVisible = (mode == 4 && ready) || mode >= 5;
        _dirBox.IsVisible = _countSlider.IsVisible = _countLabel.IsVisible = mode == 0;
        _bookBox.IsVisible = _arcSlider.IsVisible = mode == 1;
        _strengthBox.IsVisible = mode is >= 2 and <= 4;
        _netInput.IsVisible = _netGo.IsVisible = mode >= 5;
        _resetBtn.IsVisible = mode <= 1;
        _buildPanel.IsVisible = mode <= 4 && !ready && _promptShown;
        _selected = -1; CloseStudy(); WantDetail(false);
        _hint.Text = mode switch
        {
            1 => L("Kapitel anklicken: seine Verse und wohin sie verweisen. Buchleiste anklicken: filtern."),
            2 => L("Jede Linie verbindet ein NT-Buch (rechts) mit einem AT-Buch (links); je dicker, desto mehr Verweise. Buch, zweites Buch oder Linie anklicken: die Verse dahinter lesen."),
            3 => L("Alle Bücher im Kreis, die Bänder zeigen die Querverweise dazwischen. Buch, zweites Buch oder Band anklicken: die Verse dahinter lesen."),
            4 => L("Die Bibelschreiber (nach der traditionellen Zuschreibung, bei einigen Büchern umstritten) und die Verweise zwischen ihren Büchern. Schreiber anklicken: die Verse dahinter lesen."),
            5 => L("Wort eingeben: die Wörter, die oft in denselben Versen stehen (KJV mit Strong-Nummern). Mehrere mit +: nur Verse, in denen alle vorkommen. Doppelklick auf einen Knoten: mehr davon."),
            6 => L("Person eingeben: wer in denselben Kapiteln vorkommt. Mehrere mit +: nur Kapitel, in denen alle vorkommen. Doppelklick auf einen Knoten: mehr davon."),
            7 => L("Thema eingeben: verwandte Wörter und wie oft sie gemeinsam in einem Vers stehen. Doppelklick auf einen Knoten: mehr davon."),
            _ => L("Knoten anklicken: Details · Mausrad: zoomen · ziehen: verschieben"),
        };
        if (mode >= 5)
        {
            _netInput.PlaceholderText = mode switch { 5 => L("Strong-Nummer oder Wort; mehrere mit +, z. B. Tag + Herr"), 6 => L("Person; mehrere mit +, z. B. Petrus + Johannes"), _ => L("Thema; mehrere mit +, z. B. Vergebung + Gnade") };
            _force.SetData(new NetData(), null);
            return;
        }
        if (!ready) return;
        switch (mode)
        {
            case 1: ReconfigureArcs(); break;
            case 2: DrawOtNt(); break;
            case 3: DrawChord(); break;
            case 4: DrawAuthors(); break;
            default: ResetNetwork(); break;
        }
    }

    static int Threshold(ComboBox box) => new[] { 1, 10, 30, 100 }[Math.Max(0, box.SelectedIndex)];

    /// <summary>The references between all pairs of books, added up.</summary>
    Dictionary<(string A, string B), int> BookPairs(int min)
    {
        var sums = new Dictionary<(string, string), int>();
        if (_graph is null) return sums;
        var order = _graph.Books.Select((b, i) => (b.Book, i)).ToDictionary(x => x.Book, x => x.i);
        foreach (var e in _graph.Edges)
        {
            var a = _graph.At(e.From).Book; var b = _graph.At(e.To).Book;
            if (a == b) continue;
            var key = order[a] < order[b] ? (a, b) : (b, a);
            sums[key] = sums.GetValueOrDefault(key) + e.Weight;
        }
        return sums.Where(p => p.Value >= min).ToDictionary(p => p.Key, p => p.Value);
    }

    void DrawChord()
    {
        if (_graph is null || _mode != 3) return;
        _chord.SetData(_graph.Books.Select(b => (b.Book, _bookName(b.Book))).ToList(), BookPairs(Threshold(_strengthBox)));
    }

    /// <summary>The writers of the Bible as a network: an edge for the references between books that different writers wrote.</summary>
    void DrawAuthors()
    {
        if (_graph is null || _mode != 4) return;
        var min = Threshold(_strengthBox);
        var weight = new Dictionary<(string, string), int>();
        var total = new Dictionary<string, int>();
        foreach (var ((a, b), w) in BookPairs(1))
        {
            var x = AuthorMap.Of(a); var y = AuthorMap.Of(b);
            if (x == y) continue;
            var key = string.CompareOrdinal(x, y) < 0 ? (x, y) : (y, x);
            weight[key] = weight.GetValueOrDefault(key) + w;
        }
        var data = new NetData();
        foreach (var ((x, y), w) in weight.Where(p => p.Value >= min * 3))
        {
            data.Edges.Add((x, y, w));
            total[x] = total.GetValueOrDefault(x) + w; total[y] = total.GetValueOrDefault(y) + w;
        }
        var max = Math.Max(1, total.Values.DefaultIfEmpty(1).Max());
        foreach (var (author, w) in total.OrderByDescending(t => t.Value))
            data.Nodes.Add(new NetNode(author, author, AuthorMap.BooksOf(author, _bookName) is var books && books != author ? books : null, HomeView.ColorOf(AuthorMap.FirstBook(author)), 40.0 * w / max));
        _force.SetData(data, null);
    }

    async Task LoadNetAsync(string key, bool expand)
    {
        if (NetProvider is null || _mode < 5 || string.IsNullOrWhiteSpace(key)) return;
        var kind = _mode switch { 5 => "word", 6 => "person", _ => "topic" };
        var run = ++_netRun;   // another kind of graph, or the next search, was chosen meanwhile: this answer is not shown there any more
        _hint.Text = L("Wird geladen …");
        try
        {
            var data = await NetProvider(kind, key.Trim(), expand, status => { if (run == _netRun) _hint.Text = status; });
            if (run != _netRun) return;
            if (data is null || data.Nodes.Count == 0) { _hint.Text = L("Nichts gefunden."); return; }
            if (expand) _force.Merge(data); else _force.SetData(data, data.Nodes[0].Key);
            _hint.Text = L("{0} Knoten · Knoten anklicken: Details · Doppelklick: mehr davon · Mausrad: zoomen", data.Nodes.Count);
        }
        catch (Exception ex) { if (run == _netRun) _hint.Text = L("Fehler: ") + NetError.Describe(ex); }
    }
    int _netRun;

    void ShowNetDetail(NetNode? node)
    {
        if (node is null || _mode == 4) { WantDetail(false); return; }
        _detailTitle.Text = node.Label;
        _detailInfo.Text = node.Sub ?? "";
        _detailChips.Children.Clear();
        _centerBtn.IsVisible = false;
        _expandBtn.IsVisible = _openBtn.IsVisible = true;
        WantDetail(true);
    }

    /// <summary>The cross references between the testaments, added up per pair of books.</summary>
    void DrawOtNt()
    {
        if (_graph is null || _mode != 2) return;
        var min = new[] { 1, 10, 30, 100 }[Math.Max(0, _strengthBox.SelectedIndex)];
        var sums = new Dictionary<(string Nt, string Ot), int>();
        foreach (var e in _graph.Edges)
        {
            var from = _graph.At(e.From).Book; var to = _graph.At(e.To).Book;
            if (BookCategories.IsNewTestament(BookCategories.Of(from)) && BookCategories.IsOldTestament(BookCategories.Of(to)))
                sums[(from, to)] = sums.GetValueOrDefault((from, to)) + e.Weight;
        }
        var count = sums.Where(p => p.Value >= min).ToDictionary(p => p.Key, p => p.Value);
        var ot = _graph.Books.Where(b => BookCategories.IsOldTestament(BookCategories.Of(b.Book))).Select(b => (b.Book, _bookName(b.Book))).ToList();
        var nt = _graph.Books.Where(b => BookCategories.IsNewTestament(BookCategories.Of(b.Book))).Select(b => (b.Book, _bookName(b.Book))).ToList();
        _otnt.SetData(ot, nt, count);
    }

    /// <summary>Called when the data is ready.</summary>
    public void SetGraph(CrossRefGraph graph, Func<string, string> bookName)
    {
        _graph = graph; _bookName = bookName;
        _buildPanel.IsVisible = false; _promptShown = false;
        _loadingBooks = true;
        _bookBox.ItemsSource = new[] { L("Alle Bücher") }.Concat(graph.Books.Select(b => bookName(b.Book))).ToList();
        _bookBox.SelectedIndex = 0; _arcBook = -1;
        _loadingBooks = false;
        SetView(_mode);
    }

    /// <summary>The books have other names now (another translation, or the setting for them): the lists and pictures that keep names take them over.</summary>
    public void NamesChanged()
    {
        if (_graph is null) return;
        _loadingBooks = true;
        var chosen = _bookBox.SelectedIndex;
        _bookBox.ItemsSource = new[] { L("Alle Bücher") }.Concat(_graph.Books.Select(b => _bookName(b.Book))).ToList();
        _bookBox.SelectedIndex = chosen;
        _loadingBooks = false;
        switch (_mode)
        {
            case 2: DrawOtNt(); break;
            case 3: DrawChord(); break;
            case 4: DrawAuthors(); break;
            default: _net.InvalidateVisual(); _arc.InvalidateVisual(); break;
        }
    }

    public void ShowBuildPrompt(string? message = null)
    {
        _promptShown = true; _buildPanel.IsVisible = _mode <= 4; _buildBtn.IsEnabled = true; _progress.IsVisible = false;
        if (message is not null) _buildText.Text = message;
        _net.IsVisible = _arc.IsVisible = _otnt.IsVisible = _chord.IsVisible = false;
        if (_mode == 4) _force.IsVisible = false;
    }

    public void ReportProgress(int done, int total)
    {
        _promptShown = true; _buildPanel.IsVisible = _mode <= 4; _progress.IsVisible = true; _buildBtn.IsEnabled = false;
        _progress.Maximum = total; _progress.Value = done;
        _buildText.Text = L("Lade Querverweise … {0}/{1} Kapitel", done, total);
    }

    public void FocusChapter(string book, int chapter)
    {
        if (_graph is null) return;
        var node = _graph.Index(book, chapter);
        if (node < 0) return;
        if (Study.IsVisible) return;   // back from a verse of the list: the picture and the list are where they were
        _center = node;
        if (_mode == 0) ResetNetwork();
    }

    string NodeName(int node) { var c = _graph!.At(node); return $"{_bookName(c.Book)} {c.Chapter}"; }

    void ResetNetwork()
    {
        if (_graph is null || _mode != 0) return;
        _selected = _center;
        _net.Layout(_graph, _center, Direction, (int)_countSlider.Value, _bookName);
        ShowDetail(_center);
    }

    void ReconfigureArcs()
    {
        if (_graph is null || _mode != 1) return;
        _arc.Configure(_graph, (int)_arcSlider.Value, _arcBook, _bookName);
    }

    void ShowDetail(int node)
    {
        if (_graph is null || node < 0) { WantDetail(false); return; }
        var outgoing = _graph.Neighbors(node, EdgeDirection.Outgoing);
        var incoming = _graph.Neighbors(node, EdgeDirection.Incoming);
        _detailTitle.Text = NodeName(node);
        _detailInfo.Text = L("{0} Verweise von hier · {1} Verweise hierher", outgoing.Sum(n => n.Weight), incoming.Sum(n => n.Weight));
        _detailChips.Children.Clear();
        foreach (var (other, weight) in _graph.Neighbors(node, EdgeDirection.Both).Take(10))
        {
            var chip = new Button { Content = $"{NodeName(other)} ({weight})", FontSize = 12, Padding = new(8, 2), Margin = new(0, 6, 6, 0) };
            ToolTip.SetTip(chip, L("Im Text öffnen"));
            var target = other;
            chip.Click += (_, _) => OpenNode(target);
            _detailChips.Children.Add(chip);
        }
        _centerBtn.IsVisible = _expandBtn.IsVisible = _mode == 0;
        WantDetail(true);
    }

    // ---- the verses behind the picture ------------------------------------------------------------------------------------------

    string? _studyBook;

    void CloseStudy()
    {
        _studyVersion++; _studyBook = null; _studyHigh = false;
        Study.IsVisible = false;
        _chord.Choose(null, null); _otnt.Choose(null, null);
        FitStudy();
    }

    /// <summary>The verses of a book in the search, as the list of verses offers it.</summary>
    internal void SearchBook(string id) => OtNtBookPicked?.Invoke(id);

    /// <summary>Opens the list at once and fills it when the verses are found (that is a look through 340,000 references).</summary>
    async Task StudyAsync(string title, Func<Task<IReadOnlyList<StudyPair>>> find, string? partner = null, string? book = null)
    {
        var version = ++_studyVersion;
        Study.Wait(title);
        Study.IsVisible = true; FitStudy();
        IReadOnlyList<StudyPair> pairs;
        try { pairs = await find(); }
        catch (Exception ex) { _hint.Text = L("Fehler: ") + NetError.Describe(ex); pairs = []; }
        if (version == _studyVersion) await Study.ShowAsync(title, pairs, _bookName, partner, book);
    }

    static Func<Task<IReadOnlyList<StudyPair>>> Links(CrossRefGraph graph, LinkScope a, LinkScope? b = null) =>
        () => Task.Run<IReadOnlyList<StudyPair>>(() => LinkStudy.Find(graph, a, b));

    /// <summary>A book and everything it points to; with a second book the list starts narrowed to that one.</summary>
    internal async Task StudyBooksAsync(string? first, string? second)
    {
        if (_graph is not { } graph) return;
        if (first is null) { CloseStudy(); return; }
        if (Study.IsVisible && _studyBook == first && _studyFilled == first) { await Study.NarrowAsync(second); return; }
        _studyBook = first; _studyFilled = null;
        var otherSide = _mode == 2 ? new LinkScope(_graph.Books.Select(b => b.Book).Where(b => BookCategories.IsNewTestament(BookCategories.Of(b)) != BookCategories.IsNewTestament(BookCategories.Of(first))).ToList()) : null;
        await StudyAsync(_bookName(first), Links(graph, LinkScope.Of(first), otherSide), second, first);
        if (_studyBook == first) _studyFilled = first;
    }
    string? _studyFilled;

    /// <summary>In the network the pairs between the middle and the chosen chapter, otherwise everything a chapter points to.</summary>
    async Task StudyChapterAsync(int node)
    {
        if (_graph is not { } graph) return;
        if (node < 0) { CloseStudy(); return; }
        var c = graph.At(node); var scope = LinkScope.Of(c.Book, c.Chapter);
        if (_mode == 0 && node != _center && graph.Weight(_center, node, EdgeDirection.Both) > 0)
        {
            var m = graph.At(_center);
            await StudyAsync($"{NodeName(_center)} ↔ {NodeName(node)}", Links(graph, LinkScope.Of(m.Book, m.Chapter), scope));
        }
        else await StudyAsync(NodeName(node), Links(graph, scope));
    }

    async Task StudyNodeAsync(NetNode? node)
    {
        if (node is null) return;
        if (_mode == 4) { if (_graph is { } graph) await StudyAsync(node.Label, Links(graph, new LinkScope(AuthorMap.BooksOf(node.Key)))); return; }
        if (NetVerses is not { } verses) return;
        var kind = _mode switch { 5 => "word", 6 => "person", _ => "topic" };
        var middle = _force.CenterNode is { } m && m.Key != node.Key ? m : null;
        await StudyAsync(middle is null ? node.Label : $"{middle.Label} + {node.Label}", () => verses(kind, node.Key, middle?.Key));
    }
}

/// <summary>Chapters placed by a force layout around a center; the network can grow by expanding any node.</summary>
sealed class NetworkCanvas : Control
{
    public event Action<int>? Selected, Open;
    public event Action<string>? Hovered;

    public NetworkCanvas()
    {
        ClipToBounds = true;
        // two fingers zoom (a phone has no mouse wheel)
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PinchEvent, (_, e) =>
        {
            if (_pinchBase < 0) { _pinchBase = _zoom; _dragFrom = null; }
            var next = Math.Clamp(_pinchBase * e.Scale, 0.4, 5);
            var o = e.ScaleOrigin; var factor = next / _zoom;
            _pan = new Vector(o.X - (o.X - _pan.X) * factor, o.Y - (o.Y - _pan.Y) * factor);
            _zoom = next;
            InvalidateVisual();
            e.Handled = true;
        });
        AddHandler(PinchEndedEvent, (_, _) => _pinchBase = -1);
    }

    double _pinchBase = -1;

    CrossRefGraph? _g;
    List<int> _nodes = [];
    Point[] _pos = [];
    List<(int A, int B, int W)> _edges = [];
    double[] _score = [];
    int _hover = -1, _selected = -1;
    Func<string, string> _name = s => s;
    double _zoom = 1;
    Vector _pan;
    Point? _dragFrom;
    bool _dragged;

    /// <summary>Starts a new network: the center plus its strongest neighbors.</summary>
    public void Layout(CrossRefGraph g, int center, EdgeDirection dir, int count, Func<string, string> name)
    {
        _g = g; _name = name;
        _nodes = [center, .. g.Neighbors(center, dir).Take(count).Select(n => n.Other)];
        _pos = new Point[_nodes.Count];
        for (var i = 1; i < _nodes.Count; i++)
        {
            var a = 2 * Math.PI * (i - 1) / Math.Max(1, _nodes.Count - 1);
            _pos[i] = new Point(Math.Cos(a) * 0.85, Math.Sin(a) * 0.85);
        }
        _zoom = 1; _pan = default; _selected = 0; _hover = -1;
        Relayout(300, 0.35);
    }

    /// <summary>Adds the strongest neighbors of <paramref name="node"/> that are not yet shown.</summary>
    public void Expand(CrossRefGraph g, int node, EdgeDirection dir, int count)
    {
        var at = _nodes.IndexOf(node);
        if (at < 0) return;
        var rnd = new Random(_nodes.Count);
        var positions = _pos.ToList();
        foreach (var (other, _) in g.Neighbors(node, dir).Where(n => !_nodes.Contains(n.Other)).Take(count).ToList())
        {
            _nodes.Add(other);
            positions.Add(new Point(_pos[at].X + (rnd.NextDouble() - 0.5) * 0.3, _pos[at].Y + (rnd.NextDouble() - 0.5) * 0.3));
        }
        _pos = positions.ToArray();
        Relayout(220, 0.12);
    }

    void Relayout(int iterations, double temperature)
    {
        var g = _g!;
        _edges = [];
        for (var i = 0; i < _nodes.Count; i++)
            for (var j = i + 1; j < _nodes.Count; j++)
                if (g.Weight(_nodes[i], _nodes[j], EdgeDirection.Both) is var w and > 0) _edges.Add((i, j, w));
        _score = new double[_nodes.Count];
        foreach (var (a, b, w) in _edges) { _score[a] += w; _score[b] += w; }
        ForceLayout(iterations, temperature);
        InvalidateVisual();
    }

    static Vector Diff(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>Fruchterman-Reingold on a [-1,1] square, stretched to fill the canvas afterwards.</summary>
    void ForceLayout(int iterations, double temperature)
    {
        var n = _nodes.Count;
        var k = Math.Sqrt(4.0 / n) * 1.6;
        var disp = new Vector[n];
        for (var iter = 0; iter < iterations; iter++)
        {
            Array.Clear(disp);
            for (var i = 0; i < n; i++)
                for (var j = i + 1; j < n; j++)
                {
                    var d = Diff(_pos[i], _pos[j]);
                    var dist = Math.Max(d.Length, 0.001);
                    var push = d / dist * (k * k / dist);
                    disp[i] += push; disp[j] -= push;
                }
            foreach (var (a, b, w) in _edges)
            {
                var d = Diff(_pos[a], _pos[b]);
                var dist = Math.Max(d.Length, 0.001);
                var pull = d / dist * (dist * dist / k * 0.1 * (1 + Math.Log(w)));
                disp[a] -= pull; disp[b] += pull;
            }
            for (var i = 0; i < n; i++)
            {
                disp[i] -= new Vector(_pos[i].X, _pos[i].Y) * 0.12;
                var len = disp[i].Length;
                if (len > 0) _pos[i] += disp[i] / len * Math.Min(len, temperature);
                _pos[i] = new Point(Math.Clamp(_pos[i].X, -1.5, 1.5), Math.Clamp(_pos[i].Y, -1.5, 1.5));
            }
            temperature *= 0.985;
        }
        double cx = _pos.Average(p => p.X), cy = _pos.Average(p => p.Y);
        var extent = Math.Max(0.01, _pos.Max(p => Math.Max(Math.Abs(p.X - cx), Math.Abs(p.Y - cy))));
        for (var i = 0; i < n; i++) _pos[i] = new Point((_pos[i].X - cx) / extent, (_pos[i].Y - cy) / extent);
    }

    // the room kept at the edges for the names: on a phone a fixed 70 and 40 left almost nothing (all nodes stood on one line)
    Point Map(Point p)
    {
        // below a node stands its name: the lowest one needs more room than the highest (its name was cut off at the bottom edge)
        var mx = Math.Min(70, Bounds.Width * 0.16); double top = Math.Min(30, Bounds.Height * 0.2), bottom = Math.Min(48, Bounds.Height * 0.32);
        return new((Bounds.Width / 2 + p.X * (Bounds.Width / 2 - mx)) * _zoom + _pan.X, (top + (p.Y + 1) / 2 * (Bounds.Height - top - bottom)) * _zoom + _pan.Y);
    }

    double Radius(int i) => (i == 0 ? 15 : 5) + 8 * Math.Sqrt(_score[i] / Math.Max(1, _score.Max())) * (i == _selected ? 1.2 : 1);

    string Label(int i) { var c = _g!.At(_nodes[i]); return $"{_name(c.Book)} {c.Chapter}"; }

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (_g is null || _nodes.Count == 0) return;
        var text = this.TryFindResource("BsText", ActualThemeVariant, out var t) && t is IBrush tb ? tb : Brushes.White;
        var maxW = Math.Max(1, _edges.DefaultIfEmpty((0, 0, 1)).Max(e => e.Item3));
        var focus = _hover >= 0 ? _hover : _selected;
        foreach (var (a, b, w) in _edges)
        {
            var strength = Math.Log(1 + w) / Math.Log(1 + maxW);
            var touches = focus >= 0 && (a == focus || b == focus);
            var color = HomeView.ColorOf(_g.At(_nodes[a]).Book);
            var alpha = touches ? 0.9 : focus >= 0 ? 0.05 + 0.15 * strength : 0.12 + 0.4 * strength;
            dc.DrawLine(new Pen(new SolidColorBrush(color, alpha), (touches ? 1.2 : 0.5) + 2 * strength), Map(_pos[a]), Map(_pos[b]));
        }
        for (var i = 0; i < _nodes.Count; i++)
        {
            var c = Map(_pos[i]);
            var color = HomeView.ColorOf(_g.At(_nodes[i]).Book);
            var radius = Radius(i);
            dc.DrawEllipse(new SolidColorBrush(color), i == _selected ? new Pen(text, 2.5) : i == _hover ? new Pen(text, 1.5) : null, c, radius, radius);
        }
        // the names after the nodes; one that would lie on a name already written is left out (on a phone they stood on top of each other).
        // The chosen node, the center and the big nodes come first; zooming in (two fingers) shows the others.
        var placed = new List<Rect>();
        var halo = this.TryFindResource("BsBackground", ActualThemeVariant, out var bg) && bg is ISolidColorBrush sb ? new SolidColorBrush(sb.Color, 0.6) : new SolidColorBrush(Colors.Black, 0.5);
        foreach (var i in Enumerable.Range(0, _nodes.Count).OrderByDescending(i => i == _selected).ThenByDescending(i => i == _hover).ThenByDescending(i => i == 0).ThenByDescending(Radius))
        {
            var c = Map(_pos[i]);
            var radius = Radius(i);
            if (!(i == 0 || i == _selected || i == _hover || _nodes.Count <= 28 || radius > 10)) continue;
            if (c.X < -radius || c.X > Bounds.Width + radius) continue;   // moved out of view: its name does not stay behind at the edge
            var label = new FormattedText(Label(i), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface.Default, i == _selected ? 13 : 11, text);
            var at = new Point(Math.Clamp(c.X - label.Width / 2, 2, Math.Max(2, Bounds.Width - label.Width - 2)), c.Y + radius + 2);
            var box = new Rect(at.X - 2, at.Y, label.Width + 4, label.Height);
            if (i != _selected && i != _hover && placed.Any(b => b.Intersects(box))) continue;
            placed.Add(box);
            dc.DrawRectangle(halo, null, box, 3, 3);
            dc.DrawText(label, at);
        }
    }

    int HitTest(Point p)
    {
        for (var i = _nodes.Count - 1; i >= 0; i--)
            if (Diff(Map(_pos[i]), p).Length <= Radius(i) + 8) return i;   // + a little: a finger is wider than a mouse pointer
        return -1;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_dragFrom is { } from && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (Diff(p, from).Length > 3) _dragged = true;
            if (_dragged) { _pan += Diff(p, from); _dragFrom = p; InvalidateVisual(); }
            return;
        }
        var i = HitTest(p);
        if (i == _hover) return;
        _hover = i;
        Cursor = i >= 0 ? new Cursor(StandardCursorType.Hand) : null;
        Hovered?.Invoke(i < 0 ? "" : L("{0} · {1:0} Verbindungen im Netz", Label(i), _score[i]));
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        var i = HitTest(p);
        if (i >= 0)
        {
            if (e.ClickCount >= 2) Open?.Invoke(_nodes[i]);
            else { _selected = i; Selected?.Invoke(_nodes[i]); InvalidateVisual(); }
            return;
        }
        _dragFrom = p; _dragged = false;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _dragFrom = null;

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _dragFrom = null; }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        var factor = e.Delta.Y > 0 ? 1.15 : 1 / 1.15;
        var next = Math.Clamp(_zoom * factor, 0.4, 5);
        factor = next / _zoom;
        _pan = new Vector(p.X - (p.X - _pan.X) * factor, p.Y - (p.Y - _pan.Y) * factor); // zoom around the cursor
        _zoom = next;
        InvalidateVisual();
        e.Handled = true;
    }
}

