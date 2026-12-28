using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// "Parallel": one list to open and close columns. A tap on a translation puts it beside the text or takes it away again, and the list stays open,
/// so several are chosen in one go.
/// </summary>
public partial class MainWindow
{
    /// <summary>How many translations are offered at once; the others are behind "Other translation …".</summary>
    const int ChoiceOffers = 12;

    void ShowColumnChoice(Control? from = null)
    {
        var list = new StackPanel { Name = "ColumnChoice", Spacing = 4, Width = _phone ? double.NaN : PW(360) };
        Flyout? flyout = null;
        void Close() { if (flyout is null) ShowSheet(null); else flyout.Hide(); }
        // (in a crowded bar the button itself may be folded away)
        var anchor = from is { IsEffectivelyVisible: true } ? from : _phone && _pTrans is { IsEffectivelyVisible: true } ? _pTrans : TransBtn;

        // (what was offered at first stays offered while the list is open, so no row jumps away under the mouse)
        var offers = ColumnOffers();
        void Fill()
        {
            list.Children.Clear();
            var main = TranslationBox.SelectedItem as TranslationInfo;
            var shown = ShownExtras;
            var full = _extras.Count >= MaxExtras;
            list.Children.Add(new TextBlock { Text = full ? L("Vier nebeneinander sind das Höchste. Schließe eine, um eine andere zu öffnen.") : L("Ein Klick öffnet eine Übersetzung daneben, ein zweiter schließt sie wieder."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(2, 0, 0, 6) });
            if (main is not null) list.Children.Add(ChoiceRow(main, 0, null, CanCloseMain ? () => { _ = CloseMainColumnAsync(); Again(); } : null));
            for (var i = 0; i < shown.Count; i++)
            {
                var col = shown[i];
                var place = col.Own is { } own ? $"{BookName(own.Book)} {own.Chapter}" : null;
                list.Children.Add(ChoiceRow(col.Translation!, i + 1, place, () => { RemoveColumn(col); Again(); }));
            }
            var open = shown.Select(e => e.Translation!.Id).Append(main?.Id).ToHashSet();
            var closed = offers.Where(t => !open.Contains(t.Id)).ToList();
            if (closed.Count > 0) list.Children.Add(new Separator());
            foreach (var t in closed) list.Children.Add(ChoiceRow(t, -1, null, full ? null : () => { AddColumn(t); Again(); }));

            var more = new WrapPanel { Margin = new(0, 8, 0, 0) };
            void Button(string text, Action click, bool enabled = true)
            {
                var b = new Button { Classes = { "seg" }, Content = text, Margin = new(0, 0, 6, 6), IsEnabled = enabled };
                b.Click += (_, _) => click();
                more.Children.Add(b);
            }
            Button(L("Andere Übersetzung …"), () => { Close(); Dispatcher.UIThread.Post(() => ChooseNewColumn(anchor), DispatcherPriority.Background); }, !full);
            if (shown.Count > 0) Button(L("Alle Spalten schließen"), () => { Close(); _extras.Clear(); _ = RedrawChapterAsync(); });
            list.Children.Add(more);
        }
        // (the main text may change a moment later, when it was closed)
        void Again() => Dispatcher.UIThread.Post(Fill, DispatcherPriority.Background);

        Fill();
        if (_phone) { ShowSheet(L("Übersetzungen nebeneinander"), list); return; }
        flyout = NewPickerFlyout(new ScrollViewer
        {
            Content = new StackPanel { Children = { PickerHeading(L("Übersetzungen nebeneinander")), list } },
            MaxHeight = Math.Max(300, Bounds.Height - 160), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });
        if (anchor == ParallelBtn) Spin(flyout, ParallelChevron);
        flyout.ShowAt(anchor);
    }

    /// <summary>One translation in the list: open ones with the color of their column and a ✕, the others with a ＋.</summary>
    Button ChoiceRow(TranslationInfo t, int column, string? place, Action? click)
    {
        var open = column >= 0;
        var dot = new Border { Width = 12, Height = 12, CornerRadius = new(6), BorderThickness = new(1.5), VerticalAlignment = VerticalAlignment.Center };
        if (open) dot.Background = dot.BorderBrush = new SolidColorBrush(ColumnColor(column)); else dot.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsMuted"));
        var name = new TextBlock { Text = t.Name, FontWeight = open ? FontWeight.SemiBold : FontWeight.Normal, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        var sub = new TextBlock { Text = string.Join(" · ", new[] { t.ShortName, LangLabel(t.LanguageName), place }.Where(s => !string.IsNullOrEmpty(s))), Classes = { "caption" }, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, sub } };
        var sign = new Icon { Data = open ? HeadCross : HeadPlus, IconSize = 16, VerticalAlignment = VerticalAlignment.Center, IsVisible = click is not null };
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 12, Children = { dot, texts, sign } };
        Grid.SetColumn(texts, 1); Grid.SetColumn(sign, 2);
        var b = new Button
        {
            Name = open ? "ColumnOpenRow" : "ColumnAddRow", Classes = { "ghost" }, Content = row, Height = _phone ? 54 : 46, Padding = new(12, 0), CornerRadius = new(10), Tag = t.Id, Focusable = click is not null, IsHitTestVisible = click is not null,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
            Background = open ? Res("BsAccentSoft") : Res("BsSurface2"), Foreground = Res("BsText"), Opacity = click is null && !open ? 0.45 : 1,
        };
        AutomationProperties.SetName(b, (open ? L("Spalte schließen") : L("Daneben öffnen")) + ": " + t.Name);
        if (click is not null) { ToolTip.SetTip(b, open ? L("Spalte schließen") : L("Daneben öffnen")); b.Click += (_, _) => click(); }
        return b;
    }

    /// <summary>What is worth offering: the starred translations, those of the columns, then good ones of the open language.</summary>
    List<TranslationInfo> ColumnOffers()
    {
        var language = LanguageBox.SelectedItem as string;
        var same = _all.Where(t => t.LanguageName == language).OrderBy(t => t.Name).ToList();
        var main = (TranslationBox.SelectedItem as TranslationInfo)?.Id;
        var open = ShownExtras.Select(e => e.Translation!).ToList();
        var good = FavoriteTranslationList()
            .Concat(same.Where(t => t.Id.StartsWith("local:") || OwnTranslationStore.Owns(t.Id) || t.Id.StartsWith("plugin:")))
            .Concat(WellKnownSecond.Select(id => same.FirstOrDefault(t => t.Id == id)).OfType<TranslationInfo>())
            .DistinctBy(t => t.Id).Where(t => t.Id != main && open.All(o => o.Id != t.Id)).Take(ChoiceOffers).ToList();
        // (only so many of the others that the list is not empty: by name alone they are mostly unknown ones)
        good.AddRange(same.Where(t => t.Id != main && open.All(o => o.Id != t.Id) && good.All(x => x.Id != t.Id)).Take(Math.Max(0, 3 - good.Count)).ToList());
        return
        [
            .. good,
            .. open,
            .. _all.Where(t => t.Id == main),
        ];
    }

    /// <summary>Any translation of any language as a new column.</summary>
    void ChooseNewColumn(Control anchor, string? language = null)
    {
        var lang = language ?? LanguageBox.SelectedItem as string ?? "";
        PickTranslation(anchor, _all.Where(t => t.LanguageName == lang).OrderBy(t => t.Name).ToList(), null, t => AddColumn(t),
            (lang, () => PickLanguage(anchor, lang, l => ChooseNewColumn(anchor, l))), openAll: true);
    }

    /// <summary>The main text can be closed when a column shows the same passage: that one takes its place.</summary>
    bool CanCloseMain => ShownExtras.Any(e => e.Own is null);

    async Task CloseMainColumnAsync()
    {
        if (ShownExtras.FirstOrDefault(e => e.Own is null) is not { Translation: { } next } col) return;
        _extras.Remove(col);
        if (next.Id == (TranslationBox.SelectedItem as TranslationInfo)?.Id) await RedrawChapterAsync();
        else OpenTranslation(next);   // (draws the chapter)
    }
}
