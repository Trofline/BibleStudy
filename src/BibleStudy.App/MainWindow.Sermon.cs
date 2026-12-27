using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Sermon editor: title, text, core message, sections with notes, verses and minutes. A sermon is saved as a normal document
/// (tag "Predigt", structure kept in a comment at its end), so it is searchable, linkable and part of the Obsidian export.
/// Export writes a printable HTML handout.
/// </summary>
public partial class MainWindow
{
    const int SermonTab = 19;
    const string SermonMark = "<!--sermon:";

    sealed class SermonSection { public string Heading { get; set; } = ""; public string Notes { get; set; } = ""; public int Minutes { get; set; } = 5; public List<string> Verses { get; set; } = []; }
    sealed class SermonData
    {
        public string Title { get; set; } = "";
        public string Passage { get; set; } = "";
        public string Message { get; set; } = "";
        public int Minutes { get; set; } = 30;
        public List<SermonSection> Sections { get; set; } = [];
    }

    SermonData _sermon = NewSermon();
    long? _sermonDocId;
    string? _sermonVault;
    bool _sermonLoading;
    string _sermonWas = SermonState(NewSermon());   // the sermon as it was opened or saved last
    Document? _sermonStored;   // its document as it lay in the vault then

    static SermonData NewSermon() => new()
    {
        Sections =
        [
            new() { Heading = L("Einleitung"), Minutes = 4 }, new() { Heading = L("Punkt 1"), Minutes = 8 }, new() { Heading = L("Punkt 2"), Minutes = 8 },
            new() { Heading = L("Punkt 3"), Minutes = 6 }, new() { Heading = L("Schluss und Aufruf"), Minutes = 4 },
        ],
    };

    static readonly JsonSerializerOptions SermonJson = new() { WriteIndented = false };

    static string SermonState(SermonData s) => JsonSerializer.Serialize(s, SermonJson);

    void StartNewSermon() { _sermon = NewSermon(); _sermonDocId = null; _sermonStored = null; _sermonWas = SermonState(_sermon); }

    string VerseLabel(string key)
    {
        var p = key.Split('|');
        return p.Length == 3 ? $"{BookName(p[0])} {p[1]},{p[2]}" : key;
    }

    void BuildSermonUi()
    {
        if (_sermonVault != _vault.Name) { _sermonVault = _vault.Name; StartNewSermon(); }
        SermonPanel.Children.Clear();

        // choose / create
        var saved = _vault.GetDocuments(tag: "Predigt").Where(d => d.Body.Contains(SermonMark)).ToList();
        var pick = new ComboBox { MinWidth = 220, PlaceholderText = saved.Count == 0 ? L("Noch keine gespeicherte Predigt") : L("Gespeicherte Predigt öffnen …"), ItemsSource = saved.Select(d => d.Title).ToList() };
        pick.SelectionChanged += async (_, _) =>
        {
            if (_sermonLoading || pick.SelectedIndex < 0) return;
            var chosen = saved[pick.SelectedIndex];
            if (!await SermonMayBeLeftAsync()) { _sermonLoading = true; pick.SelectedIndex = -1; _sermonLoading = false; return; }
            LoadSermon(chosen);
        };
        var neu = new Button { Content = L("Neue Predigt") };
        neu.Click += async (_, _) => { if (!await SermonMayBeLeftAsync()) return; StartNewSermon(); BuildSermonUi(); };
        SermonPanel.Children.Add(new TextBlock { Text = L("PREDIGT-EDITOR"), Classes = { "eyebrow" } });
        SermonPanel.Children.Add(new WrapPanel { Children = { new Border { Classes = { "pill" }, Child = pick, Margin = new(0, 0, 8, 4) }, neu } });

        // head fields
        TextBox Field(string label, string value, Action<string> set, bool multi = false, string? hint = null)
        {
            var box = new TextBox { Text = value, AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, MinHeight = multi ? 60 : 0, PlaceholderText = hint };
            box.TextChanged += (_, _) => set(box.Text ?? "");
            SermonPanel.Children.Add(new TextBlock { Text = label, Classes = { "caption" }, Margin = new(0, 4, 0, 0) });
            SermonPanel.Children.Add(box);
            return box;
        }
        Field(L("Titel"), _sermon.Title, v => _sermon.Title = v, hint: L("z. B. Treue im Exil"));
        var passage = Field(L("Predigttext"), _sermon.Passage, v => _sermon.Passage = v, hint: L("z. B. Daniel 1,1–21"));
        var useCurrent = new Button { Content = L("Aktuellen Vers als Predigttext"), HorizontalAlignment = HorizontalAlignment.Left };
        useCurrent.Click += (_, _) => passage.Text = _selected is int v ? $"{BookName(_curBook)} {Loc.Place(_curChapter, v)}" : $"{BookName(_curBook)} {_curChapter}";
        SermonPanel.Children.Add(useCurrent);
        Field(L("Kernaussage (ein Satz)"), _sermon.Message, v => _sermon.Message = v, multi: true, hint: L("Was sollen alle mitnehmen?"));

        var total = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        void UpdateTotal()
        {
            var sum = _sermon.Sections.Sum(s => s.Minutes);
            total.Text = L("Geplant: {0} min von {1} min", sum, _sermon.Minutes) + (sum > _sermon.Minutes ? L(" – {0} min zu viel", sum - _sermon.Minutes) : sum < _sermon.Minutes ? L(" – {0} min frei", _sermon.Minutes - sum) : L(" – passt genau"));
        }
        var goal = new NumericUpDown { Minimum = 5, Maximum = 180, Value = _sermon.Minutes, FormatString = "0", Width = 120, Increment = 5 };
        goal.ValueChanged += (_, _) => { _sermon.Minutes = (int)(goal.Value ?? 30); UpdateTotal(); };
        SermonPanel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = L("Zielzeit (min)"), VerticalAlignment = VerticalAlignment.Center }, goal } });
        SermonPanel.Children.Add(total);

        // sections
        SermonPanel.Children.Add(new TextBlock { Text = L("GLIEDERUNG"), Classes = { "eyebrow" }, Margin = new(0, 8, 0, 0) });
        for (var i = 0; i < _sermon.Sections.Count; i++)
        {
            var sec = _sermon.Sections[i]; var idx = i;
            var head = new TextBox { Text = sec.Heading, PlaceholderText = L("Überschrift"), FontWeight = FontWeight.SemiBold };
            head.TextChanged += (_, _) => sec.Heading = head.Text ?? "";
            var min = new NumericUpDown { Minimum = 0, Maximum = 120, Value = sec.Minutes, FormatString = "0", Width = 100 };
            ToolTip.SetTip(min, L("Minuten für diesen Teil"));
            min.ValueChanged += (_, _) => { sec.Minutes = (int)(min.Value ?? 0); UpdateTotal(); };
            var notes = new TextBox { Text = sec.Notes, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80, PlaceholderText = L("Gedanken, Erklärung, Beispiele …") };
            notes.TextChanged += (_, _) => sec.Notes = notes.Text ?? "";

            var verses = new WrapPanel();
            void DrawVerses()
            {
                verses.Children.Clear();
                foreach (var key in sec.Verses.ToList())
                {
                    var k = key; var p = k.Split('|');
                    var chip = FilterChip(VerseLabel(k), false, null, async () => { if (p.Length == 3) await GoToAsync(p[0], int.Parse(p[1]), int.Parse(p[2])); }, L("Springt zur Stelle"));
                    var del = new Button { Classes = { "tool" }, Width = 22, Height = 24, Content = new Icon { Data = Geometry.Parse("M18 6L6 18 M6 6l12 12"), IconSize = 10 }, Margin = new(0, 0, 6, 4) };
                    del.Click += (_, _) => { sec.Verses.Remove(k); DrawVerses(); };
                    verses.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { chip, del } });
                }
            }
            DrawVerses();

            var addVerse = new Button { Content = L("＋ Vers") };
            ToolTip.SetTip(addVerse, L("Den angeklickten Vers dieser Stelle zuordnen"));
            addVerse.Click += (_, _) => { if (_selected is int v) { var key = $"{_curBook}|{_curChapter}|{v}"; if (!sec.Verses.Contains(key)) sec.Verses.Add(key); DrawVerses(); } else StatusText.Text = L("Klicke zuerst im Bibeltext einen Vers an."); };
            var addText = new Button { Content = L("＋ Verstext zitieren") };
            ToolTip.SetTip(addText, L("Fügt den angeklickten Vers als Zitat in die Notizen ein"));
            addText.Click += async (_, _) =>
            {
                if (_selected is not int v || TranslationBox.SelectedItem is not TranslationInfo t) { StatusText.Text = L("Klicke zuerst im Bibeltext einen Vers an."); return; }
                var ch = await _provider.GetChapterAsync(t.Id, _curBook, _curChapter);
                var text = ch.Verses.FirstOrDefault(x => x.Number == v)?.Text.Trim() ?? "";
                var quote = $"{Loc.Quote(text)} ({BookName(_curBook)} {Loc.Place(_curChapter, v)}, {t.ShortName})";
                notes.Text = string.IsNullOrWhiteSpace(notes.Text) ? quote : notes.Text.TrimEnd() + "\n\n" + quote;
            };
            var up = new Button { Content = "▲", Classes = { "tool" }, Width = 30 }; var down = new Button { Content = "▼", Classes = { "tool" }, Width = 30 };
            var remove = new Button { Content = L("Teil löschen"), Classes = { "tool" }, Width = double.NaN, Padding = new(10, 0) };
            up.Click += (_, _) => { if (idx > 0) { (_sermon.Sections[idx - 1], _sermon.Sections[idx]) = (_sermon.Sections[idx], _sermon.Sections[idx - 1]); BuildSermonUi(); } };
            down.Click += (_, _) => { if (idx < _sermon.Sections.Count - 1) { (_sermon.Sections[idx + 1], _sermon.Sections[idx]) = (_sermon.Sections[idx], _sermon.Sections[idx + 1]); BuildSermonUi(); } };
            remove.Click += (_, _) => { _sermon.Sections.RemoveAt(idx); BuildSermonUi(); };

            var top = new DockPanel();
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { min, up, down } };
            DockPanel.SetDock(tools, Dock.Right); top.Children.Add(tools); top.Children.Add(head);
            SermonPanel.Children.Add(new Border
            {
                Classes = { "card" },
                Child = new StackPanel { Spacing = 6, Children = { top, notes, verses, new ButtonRow { Children = { addVerse, addText, remove } } } },
            });
        }
        var addSection = new Button { Content = L("＋ Teil hinzufügen"), HorizontalAlignment = HorizontalAlignment.Left };
        addSection.Click += (_, _) => { _sermon.Sections.Add(new SermonSection { Heading = L("Punkt {0}", _sermon.Sections.Count), Minutes = 5 }); BuildSermonUi(); };
        SermonPanel.Children.Add(addSection);
        UpdateTotal();

        // save / export
        var save = new Button { Content = L("Speichern"), Classes = { "primary" } };
        save.Click += (_, _) => SaveSermon();
        var export = new Button { Content = L("Als Handout (HTML) exportieren") };
        export.Click += (_, _) => ExportSermon();
        var print = new Button { Content = L("Drucken / PDF") };
        print.Click += (_, _) => PrintSermon();
        var listeners = new Button { Content = L("Handout für Hörer (Drucken / PDF)") };
        listeners.Click += async (_, _) => await PrintListenerHandoutAsync();
        var slides = new Button { Content = L("Als Folien (HTML) zeigen") };
        slides.Click += async (_, _) => await ExportSlidesAsync();
        SermonPanel.Children.Add(new ButtonRow { Margin = new(0, 8, 0, 0), Children = { save, export, print, listeners, slides } });
        SermonPanel.Children.Add(new TextBlock { Text = L("Die Predigt wird als Dokument mit dem Tag „Predigt“ im aktuellen Vault gespeichert und ist dort auch durchsuchbar und verlinkbar."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
    }

    void LoadSermon(Document d)
    {
        var i = d.Body.LastIndexOf(SermonMark, StringComparison.Ordinal);
        if (i < 0) return;
        try
        {
            var json = d.Body[(i + SermonMark.Length)..];
            json = json[..json.IndexOf("-->", StringComparison.Ordinal)];
            _sermon = JsonSerializer.Deserialize<SermonData>(json, SermonJson) ?? NewSermon();
            _sermonDocId = d.Id; _sermonStored = d; _sermonWas = SermonState(_sermon);
            _sermonLoading = true; BuildSermonUi(); _sermonLoading = false;
            StatusText.Text = L("Predigt „{0}“ geöffnet.", _sermon.Title);
        }
        catch (Exception ex) { StatusText.Text = L("Predigt nicht lesbar: ") + NetError.Describe(ex); }
    }

    string SermonMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {(_sermon.Title.Length > 0 ? _sermon.Title : "Predigt")}").AppendLine();
        if (_sermon.Passage.Length > 0) sb.AppendLine(L("**Predigttext:** {0}  ", _sermon.Passage));
        sb.AppendLine(L("**Zielzeit:** {0} min", _sermon.Minutes)).AppendLine();
        if (_sermon.Message.Length > 0) sb.AppendLine($"> {_sermon.Message.ReplaceLineEndings(" ")}").AppendLine();
        foreach (var s in _sermon.Sections)
        {
            sb.AppendLine($"## {s.Heading} ({s.Minutes} min)").AppendLine();
            if (s.Verses.Count > 0) sb.AppendLine(L("Verse: ") + string.Join(", ", s.Verses.Select(VerseLabel))).AppendLine();
            if (s.Notes.Length > 0) sb.AppendLine(s.Notes).AppendLine();
        }
        sb.AppendLine(SermonMark + JsonSerializer.Serialize(_sermon, SermonJson) + "-->");
        return sb.ToString();
    }

    void SaveSermon()
    {
        StatusText.Text = L("Gespeichert: {0}", StoreSermon());
        BuildSermonUi();
    }

    /// <summary>Writes the sermon into the vault, without touching the editor; returns the title of its document.</summary>
    string StoreSermon()
    {
        var title = L("Predigt: ") + (_sermon.Title.Length > 0 ? _sermon.Title : L("ohne Titel"));
        var body = SermonMarkdown();
        if (_sermonDocId is long id && _vault.GetDocuments().FirstOrDefault(d => d.Id == id) is { } now)
        {
            // changed on another device (or in the document editor) while it was open here: that state stays beside this one as a copy
            if (_sermonStored is { } was && now.Body != was.Body && now.Body != body) _vault.AddDocument(now.Title + L(" (Kopie)"), now.Body, null, now.IsTemplate, now.Tags, now.FolderId);
            // the folder and further tags it was given stay
            string[] tags = now.Tags.Contains("Predigt", StringComparer.OrdinalIgnoreCase) ? [.. now.Tags] : [.. now.Tags, "Predigt"];
            _vault.UpdateDocument(id, title, body, now.Path, now.IsTemplate, tags, now.FolderId);
        }
        else _sermonDocId = _vault.AddDocument(title, body, null, false, ["Predigt"]);
        _sermonStored = _vault.GetDocuments().FirstOrDefault(d => d.Id == _sermonDocId);
        _sermonWas = SermonState(_sermon);
        RefreshDocs();
        return title;
    }

    /// <summary>The vault changed from outside: an open sermon without unsaved changes shows its new state.</summary>
    void RefreshOpenSermon()
    {
        if (_sermonVault != _vault.Name || _sermonDocId is not long id || SermonChanged() || SermonPanel.IsKeyboardFocusWithin) return;
        if (_vault.GetDocuments().FirstOrDefault(d => d.Id == id) is { } now && now.Body != _sermonStored?.Body) LoadSermon(now);
    }

    /// <summary>True when the sermon on screen differs from what is saved (or, for a new one, from an empty sermon).</summary>
    bool SermonChanged() => SermonState(_sermon) != _sermonWas;

    /// <summary>Before another sermon is opened: unsaved work is saved or thrown away only when the user says so.</summary>
    async Task<bool> SermonMayBeLeftAsync()
    {
        if (!SermonChanged()) return true;
        var answer = await AskAsync(L("Predigt nicht gespeichert"), L("Die Änderungen an „{0}“ sind noch nicht gespeichert.", _sermon.Title.Length > 0 ? _sermon.Title : L("ohne Titel")),
            L("Speichern"), L("Verwerfen"), L("Abbrechen"));
        if (answer == 0) SaveSermon();
        return answer is 0 or 1;
    }

    /// <summary>The vault is about to change or the program is left: a changed sermon is saved into the vault it belongs to (like an open document).</summary>
    void SaveSermonBeforeVaultChange()
    {
        if (_sermonVault == _vault.Name && SermonChanged()) StoreSermon();
    }

    void ExportSermon()
    {
        static string H(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder("<!doctype html><html lang=\"" + Loc.Code + "\"><meta charset=\"utf-8\"><title>" + H(_sermon.Title) + "</title><style>body{font-family:Georgia,serif;max-width:720px;margin:40px auto;line-height:1.55;color:#222}h1{margin-bottom:0}h2{border-bottom:1px solid #ccc;padding-bottom:4px;margin-top:28px}.meta{color:#666}blockquote{border-left:4px solid #c9a227;margin:16px 0;padding:4px 14px;background:#faf6e8}.v{color:#555;font-style:italic}small{color:#888}</style>");
        sb.Append($"<h1>{H(_sermon.Title)}</h1><p class=\"meta\">{H(_sermon.Passage)} · {_sermon.Minutes} min</p>");
        if (_sermon.Message.Length > 0) sb.Append($"<blockquote>{H(_sermon.Message)}</blockquote>");
        foreach (var s in _sermon.Sections)
        {
            sb.Append($"<h2>{H(s.Heading)} <small>({s.Minutes} min)</small></h2>");
            if (s.Verses.Count > 0) sb.Append($"<p class=\"v\">{H(string.Join(" · ", s.Verses.Select(VerseLabel)))}</p>");
            foreach (var para in s.Notes.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)) sb.Append($"<p>{H(para).Replace("\n", "<br>")}</p>");
        }
        sb.Append("</html>");
        var dir = ExportFolder;   // the same folder as every other export (and the test folder in automated tests)
        var name = string.Concat((_sermon.Title.Length > 0 ? _sermon.Title : "Predigt").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var path = Path.Combine(dir, name + ".html");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        StatusText.Text = L("Handout gespeichert: {0}", path);
        try { Shell.Open(path); } catch { /* no default browser: the path is in the status line */ }
    }
}
