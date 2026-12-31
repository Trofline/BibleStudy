using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Key words: chosen once, a word carries its sign and color wherever it stands in the reading text, in one book or the whole Bible. Unlike a mark it is not
/// tied to one place, and unlike the word study it stays. Kept in the vault (<see cref="Keyword"/>), found by <see cref="KeywordFinder"/>, drawn by
/// <see cref="ReaderTextBlock"/>. A tap on the sign opens its editor.
/// </summary>
public partial class MainWindow
{
    /// <summary>A flag with a word on it.</summary>
    const string IcoKeyword = "M20.6 13.4l-7.2 7.2a2 2 0 0 1-2.8 0L2 12V2h10l8.600 8.600a2 2 0 0 1 0 2.800z M7 7h.01";

    List<Keyword> _keywords = [];
    readonly Dictionary<string, KeywordFinder> _keywordFinders = [];   // by the book that is read

    void LoadKeywords() { _keywords = _vault.GetKeywords(); _keywordFinders.Clear(); }

    KeywordFinder FinderFor(string book) => _keywordFinders.TryGetValue(book, out var f) ? f : _keywordFinders[book] = new KeywordFinder(_keywords, book);

    List<KeywordHit> KeywordsIn(CellData d, string rawText)
    {
        if (!_settings.ShowKeywords || _keywords.Count == 0) return [];
        return FinderFor(d.Foreign ? ColRef(d.Col, d.Number)?.Book ?? "" : _curBook).Find(d.V.Segments, rawText);
    }

    IBrush KeywordInk(string color) => new SolidColorBrush(KeywordSign.Ink(MarkColor(color), Res("BsBackground") is SolidColorBrush { Color: var page } ? page : Colors.White));

    void ShowKeywords(SelectableTextBlock tb, CellInfo cell, List<KeywordHit> hits, Dictionary<int, int> signAt)
    {
        if (tb is not ReaderTextBlock text) return;
        text.Keywords = [.. hits.Select(h =>
        {
            var start = TbAfter(cell, h.Start);
            return new KeywordSpot(signAt.GetValueOrDefault(h.Start, start), start, TbAt(cell, h.End), signAt.ContainsKey(h.Start) ? KeywordSign.Shape(h.Word.Symbol) : null,
                KeywordInk(h.Word.Color), new SolidColorBrush(MarkColor(h.Word.Color), ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? 0.2 : 0.22));
        })];
        text.InvalidateVisual();
    }

    readonly Dictionary<(FontFamily, double), (string Blanks, double Size)> _signRooms = [];

    /// <summary>The blanks that make exactly the room for a sign: how wide a blank is differs from font to font (letter spacing has no effect on a single run).</summary>
    (string Blanks, double Size) SignRoom(FontFamily font, double size)
    {
        if (_signRooms.TryGetValue((font, size), out var known)) return known;
        using var one = new Avalonia.Media.TextFormatting.TextLayout("x\u00A0x", new Typeface(font), size, Brushes.Black);
        using var none = new Avalonia.Media.TextFormatting.TextLayout("xx", new Typeface(font), size, Brushes.Black);
        var blank = Math.Max(size * 0.15, one.WidthIncludingTrailingWhitespace - none.WidthIncludingTrailingWhitespace);
        var room = ReaderTextBlock.SignOf(size).Room;
        var count = Math.Clamp((int)Math.Ceiling(room / blank), 1, 6);
        return _signRooms[(font, size)] = (new string('\u00A0', count), Math.Min(size, size * room / (count * blank)));
    }

    /// <summary>Where the letter at an offset of the verse is drawn (<see cref="TbAt"/> gives the end of the piece before it, which lies before a sign or a new line).</summary>
    static int TbAfter(CellInfo c, int raw)
    {
        foreach (var r in c.Runs) if (raw >= r.Raw && raw < r.Raw + r.Len) return r.Tb + (raw - r.Raw);
        return TbAt(c, raw);
    }

    // ---- a new key word ------------------------------------------------------------------------------------------------

    /// <summary>The key word there is for this word, else a new one with a sign and a color that no other has yet.</summary>
    Keyword? NewKeyword(string text, IReadOnlyList<string> strongs)
    {
        var word = text.Trim().Trim('.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '„', '“', '”', '"', '«', '»', '‹', '›', '–', '—', '¶', '…').Trim();
        if (word.Length is 0 or > 40 || !word.Any(char.IsLetter) || word.Count(char.IsWhiteSpace) > 3) return null;
        if (FinderFor(_curBook).Find(word) is [{ Start: 0 } hit] && hit.End == word.Length) return hit.Word;
        var signs = KeywordSign.All.Select(s => s.Id).ToList();
        var sign = signs.FirstOrDefault(s => _keywords.All(k => k.Symbol != s)) ?? signs[_keywords.Count % signs.Count];
        var color = PresetColors.Reverse().FirstOrDefault(c => _keywords.All(k => !string.Equals(k.Color, c, StringComparison.OrdinalIgnoreCase))) ?? PresetColors[_keywords.Count % PresetColors.Length];
        return new Keyword(0, word, [word], [.. strongs], _curBook, sign, color);
    }

    /// <summary>The selected word (or a few words of one verse) as a key word; null when nothing fitting is selected.</summary>
    Keyword? KeywordFromSelection()
    {
        if (_sel is not { Parts: [var part] } sel) return null;
        var strongs = new List<string>();
        if (_cells.FirstOrDefault(c => c.Data.Number == part.Verse && c.Data.T.Id == sel.TranslationId && c.Data.Col == sel.Col && !c.Data.Foreign) is { } cell)
        {
            var at = 0;
            foreach (var s in cell.Data.V.Segments.Where(s => s.NoteId is null))
            {
                if (at < part.End && at + s.Text.Length > part.Start && s.Strongs is not null) strongs.AddRange(s.Strongs);
                at += s.Text.Length;
            }
        }
        return NewKeyword(SelectedText(), [.. strongs.Distinct()]);
    }

    // ---- windows ---------------------------------------------------------------------------------------------------------

    Flyout? _keywordCard;

    /// <summary>A card under the menu "Markieren", on a phone a sheet from below.</summary>
    void ShowKeywordCard(string title, Control content)
    {
        CloseKeywordCard();
        if (_phone) { ShowSheet(title, content); return; }
        content.Width = 340;
        var list = new StackPanel { Spacing = 10, Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap }, content } };
        _keywordCard = Dropping(new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new ScrollViewer { Content = list, Padding = new(2, 0, 12, 0), MaxHeight = Math.Max(300, Bounds.Height - 170), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
        });
        _keywordCard.ShowAt(Anchor(MarkMenuBtn));
    }

    void CloseKeywordCard()
    {
        _keywordCard?.Hide(); _keywordCard = null;
        if (_phone) ShowSheet(null);
    }

    string KeywordScope(Keyword k) => k.Book.Length == 0 ? L("Ganze Bibel") : BookName(k.Book);

    void ShowKeywordList()
    {
        LoadKeywords();
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(new TextBlock
        {
            Classes = { "caption" }, TextWrapping = TextWrapping.Wrap,
            Text = _phone ? L("Neues Schlüsselwort: Halte im Bibeltext ein Wort gedrückt und tippe auf das Etikett. Oder schreibe es hier.") : L("Neues Schlüsselwort: Wähle im Bibeltext ein Wort aus und klicke auf das Etikett. Oder schreibe es hier."),
        });
        var box = new TextBox { PlaceholderText = L("Wort, z. B. Bund"), MaxLength = 40 };
        var add = new Button { Content = L("Weiter"), Classes = { "primary" } };
        void Add() { if (NewKeyword(box.Text ?? "", []) is { } k) ShowKeywordEditor(k); }
        add.Click += (_, _) => Add();
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { e.Handled = true; Add(); } };
        Grid.SetColumn(add, 1);
        body.Children.Add(new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8, Children = { box, add } });

        if (_keywords.Count > 0)
        {
            var here = new Dictionary<long, int>();
            foreach (var v in _curChapterData?.Verses ?? [])
                foreach (var h in FinderFor(_curBook).Find(v.Segments, MarkLogic.RawText(v.Segments))) here[h.Word.Id] = here.GetValueOrDefault(h.Word.Id) + 1;
            var rows = new StackPanel { Spacing = 2 };
            foreach (var k in _keywords.OrderBy(k => k.Book == _curBook ? 0 : k.Book.Length == 0 ? 1 : 2))
            {
                var word = k;
                var sign = new KeywordSignView { Sign = k.Symbol, Ink = KeywordInk(k.Color), Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
                var about = KeywordScope(k) + (here.GetValueOrDefault(k.Id) is > 0 and var n ? " · " + L("{0} Mal in diesem Kapitel", n) : "");
                var texts = new StackPanel { Margin = new(12, 0, 0, 0), Children = { new TextBlock { Text = k.Word, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = about, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap } } };
                Grid.SetColumn(texts, 1);
                var row = new Button
                {
                    Classes = { "ghost", "droprow" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(8, 7), CornerRadius = new(12),
                    Content = new Grid { ColumnDefinitions = new("Auto,*"), Children = { sign, texts } },
                };
                Avalonia.Automation.AutomationProperties.SetName(row, k.Word + ", " + about);
                row.Click += (_, _) => ShowKeywordEditor(word);
                rows.Children.Add(row);
            }
            body.Children.Add(rows);
            var shown = new CheckBox { Content = L("Schlüsselwörter im Text zeigen"), IsChecked = _settings.ShowKeywords };
            shown.IsCheckedChanged += (_, _) => KeywordsCheck.IsChecked = shown.IsChecked;
            body.Children.Add(shown);
        }
        ShowKeywordCard(L("Schlüsselwörter mit Zeichen"), body);
    }

    /// <summary>The word, what counts as it, its sign, its color and where it holds. A new key word has the id 0.</summary>
    void ShowKeywordEditor(Keyword k)
    {
        var (sign, color, book) = (k.Symbol, k.Color, k.Book);
        var forms = k.Forms.ToList();
        var strongs = k.Id == 0 ? [] : k.Strongs.ToList();
        IReadOnlyList<string> numbers = k.Strongs.Count > 0 ? k.Strongs : [];
        var bookHere = k.Book.Length > 0 ? k.Book : _curBook;
        var asked = k.Id != 0;   // of a new word the likely forms are chosen, of one that is there only those chosen before
        List<(VerseRef Ref, string Text)>? texts = null;

        var body = new StackPanel { Spacing = 10 };
        var look = new Border { Padding = new(12, 10), CornerRadius = new(12), Background = Res("BsSurface2") };
        var count = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        var formRow = new WrapPanel(); var more = new TextBox { PlaceholderText = L("Weitere Form, dann Eingabetaste"), MaxLength = 40 };
        var signRow = PressCard.Group(new WrapPanel()); var colorRow = PressCard.Group(new WrapPanel());

        IEnumerable<string> Texts() => (texts ?? Chapter()).Where(v => book.Length == 0 || v.Ref.Book == book).Select(v => v.Text);
        IEnumerable<(VerseRef Ref, string Text)> Chapter() => (_curChapterData?.Verses ?? []).Select(v => (new VerseRef(_curBook, _curChapter, v.Number), v.Text));
        Keyword Now() => k with { Forms = [.. forms], Strongs = [.. strongs], Book = book, Symbol = sign, Color = color };

        void Look()
        {
            var ink = KeywordInk(color);
            var word = new Border
            {
                Background = new SolidColorBrush(MarkColor(color), 0.22), CornerRadius = new(4), BorderBrush = ink, BorderThickness = new(0, 0, 0, 2), Padding = new(4, 0),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { new TextBlock { Text = k.Word, FontFamily = ScriptureFont, FontSize = 21 } } },
            };
            if (KeywordSign.Shape(sign) is not null) ((StackPanel)word.Child).Children.Insert(0, new KeywordSignView { Sign = sign, Ink = ink, Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center });
            word.HorizontalAlignment = HorizontalAlignment.Left;
            var finder = new KeywordFinder([Now() with { Strongs = [], Book = "" }], "");
            var found = Texts().Sum(t => finder.Find(t).Count);
            var where = texts is null ? L("in diesem Kapitel") : book.Length == 0 ? L("in der ganzen Bibel") : L("in {0}", BookName(book));
            count.Text = L("{0} Mal {1}", found, where);
            look.Child = new StackPanel { Spacing = 6, Children = { word, count } };
        }

        void Forms()
        {
            var known = KeywordFinder.FormsOf(k.Word, Texts());
            if (!asked) { asked = texts is not null; foreach (var f in known.Where(f => f.Likely)) if (!forms.Contains(f.Text, StringComparer.OrdinalIgnoreCase)) forms.Add(f.Text); }
            formRow.Children.Clear();
            foreach (var form in forms.Select(f => (Text: f, Count: known.FirstOrDefault(x => string.Equals(x.Text, f, StringComparison.OrdinalIgnoreCase))?.Count ?? 0))
                         .Concat(known.Where(x => !forms.Contains(x.Text, StringComparer.OrdinalIgnoreCase)).Select(x => (x.Text, x.Count))).ToList())
            {
                var text = form.Text;
                var on = forms.Contains(text);
                var chip = FilterChip(form.Count > 0 ? $"{text}  {form.Count:N0}" : text, on, null, () =>
                {
                    if (on && forms.Count > 1) forms.Remove(text); else if (!on) forms.Add(text);
                    Forms(); Look();
                });
                Avalonia.Automation.AutomationProperties.SetItemStatus(chip, on ? L("ausgewählt") : "");
                formRow.Children.Add(chip);
            }
        }

        void Signs()
        {
            signRow.Children.Clear();
            foreach (var (id, name) in KeywordSign.All.Select(s => (s.Id, L(s.Name))).Prepend(("", L("Ohne Zeichen"))))
            {
                var pick = id;
                void Take() { sign = pick; Signs(); Look(); }
                var side = _phone ? 40 : 32;
                var card = new PressCard
                {
                    Act = Take, Width = side, Height = side, CornerRadius = new(9), Margin = new(0, 0, 4, 4), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                    Background = id == sign ? Res("BsAccentSoft") : Brushes.Transparent, BorderThickness = new(id == sign ? 2 : 0), BorderBrush = Res("BsAccent"),
                    Child = new KeywordSignView { Sign = id, Ink = id == sign ? KeywordInk(color) : Res("BsMuted"), Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                };
                ToolTip.SetTip(card, name);
                Avalonia.Automation.AutomationProperties.SetName(card, name);
                card.OnPress((_, _) => Take());
                signRow.Children.Add(card);
            }
        }

        void Colors()
        {
            colorRow.Children.Clear();
            foreach (var hex in PresetColors.Concat(_settings.CustomColors).Append(color).Distinct(StringComparer.OrdinalIgnoreCase))
                colorRow.Children.Add(Swatch(hex, h => { color = h; Colors(); Signs(); Look(); }, string.Equals(hex, color, StringComparison.OrdinalIgnoreCase), _phone ? 34 : 26));
        }

        more.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter) return;
            e.Handled = true;
            foreach (var f in (more.Text ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (f.Any(char.IsLetter) && !forms.Contains(f, StringComparer.OrdinalIgnoreCase)) forms.Add(f);
            more.Text = "";
            Forms(); Look();
        };

        var one = new RadioButton { Content = BookName(bookHere), GroupName = "keyword-scope", IsChecked = book.Length > 0 };
        var all = new RadioButton { Content = L("Ganze Bibel"), GroupName = "keyword-scope", IsChecked = book.Length == 0 };
        one.IsCheckedChanged += (_, _) => { book = one.IsChecked == true ? bookHere : ""; Forms(); Look(); };

        body.Children.Add(look);
        body.Children.Add(Eyebrow(L("Diese Wörter zählen dazu"))); body.Children.Add(formRow); body.Children.Add(more);
        if (numbers.Count > 0)
        {
            var original = new CheckBox { IsChecked = strongs.Count > 0, Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = L("Auch jede andere Übersetzung desselben Grundtextworts ({0})", string.Join(", ", numbers)) } };
            original.IsCheckedChanged += (_, _) => strongs = original.IsChecked == true ? [.. numbers] : [];
            body.Children.Add(original);
        }
        body.Children.Add(Eyebrow(L("Zeichen"))); body.Children.Add(signRow);
        body.Children.Add(Eyebrow(L("Farbe"))); body.Children.Add(colorRow);
        body.Children.Add(Eyebrow(L("Gilt für"))); body.Children.Add(new WrapPanel { ItemSpacing = 16, Children = { one, all } });

        var save = new Button { Content = L("Speichern"), Classes = { "primary" } };
        save.Click += (_, _) =>
        {
            _vault.SaveKeyword(Now());
            CloseKeywordCard();
            if (!_settings.ShowKeywords) KeywordsCheck.IsChecked = true;   // (draws the text too) a word saved and not to be seen would look like a failure
            else RefreshCells();
            StatusText.Text = L("Schlüsselwort „{0}“ gespeichert.", k.Word);
        };
        var buttons = new ButtonRow { Margin = new(0, 6, 0, 0), Children = { save } };
        if (TranslationBox.SelectedItem is TranslationInfo t)
        {
            var places = new Button { Content = L("Alle Stellen zeigen") };
            places.Click += (_, _) => { CloseKeywordCard(); _ = FindKeywordAsync(Now(), t); };
            buttons.Children.Add(places);
        }
        if (k.Id != 0)
        {
            var remove = new Button { Content = L("Löschen") };
            remove.Click += (_, _) =>
            {
                _vault.DeleteKeyword(k.Id); CloseKeywordCard(); RefreshCells();
                ShowUndoToast(L("Schlüsselwort „{0}“ gelöscht.", k.Word), () => { _vault.SaveKeyword(k with { Id = 0 }); RefreshCells(); return Task.CompletedTask; });
            };
            buttons.Children.Add(remove);
        }
        body.Children.Add(buttons);
        Forms(); Signs(); Colors(); Look();
        ShowKeywordCard(k.Id == 0 ? L("Neues Schlüsselwort") : L("Schlüsselwort"), body);

        // the whole book instead of the open chapter, when the text is there for the search
        async Task WholeTextAsync()
        {
            if (TranslationBox.SelectedItem is not TranslationInfo now || await StatsCorpusAsync(now) is not { Count: > 0 } corpus) return;
            texts = [.. corpus.Select(v => (v.Ref, v.Text))];
            Forms(); Look();
        }
        _ = WholeTextAsync();
    }

    /// <summary>All places of a key word as an ordinary search: whole words, in its book.</summary>
    async Task FindKeywordAsync(Keyword k, TranslationInfo t)
    {
        var terms = k.Forms.Select(f => f.Any(c => !char.IsLetterOrDigit(c)) ? $"\"{f}\"" : f).ToList();
        if (TranslationHasStrongs(t)) terms.AddRange(k.Strongs);
        var query = terms.Count == 1 ? terms[0] : "(" + string.Join(" / ", terms) + ")";
        if (k.Book.Length > 0) query += $" in:\"{BookName(k.Book)}\"";
        RevealSideTab(0);
        await RunSavedSearchAsync(new SavedSearch { Query = query, Match = 1 });
    }
}
