using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>Knowledge base: own notes, linked files, templates, links between documents and to verses, and the knowledge graph.</summary>
public partial class MainWindow
{
    Document? _doc;
    long? _newDocFolder;   // folder preset for a document created from the folder tree
    string? _docTag;

    void InitKnowledge()
    {
        DocSearchBox.TextChanged += (_, _) => RefreshDocs();
        DocFilterBox.SelectionChanged += (_, _) => RefreshDocs();
        BuildDocMenus();
        InitAutosave();
        InitDocTree();
        InitDocEditor();
        // the start page shows no chapter: book and chapter in the top bar would only name the last one read ("Daniel 9"); they come back with the text
        Home.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) BookPill.IsVisible = !Home.IsVisible; };
        BookPill.IsVisible = !Home.IsVisible;
        DocGraphBtn.Click += (_, _) => ShowKnowledgeGraph();
        DocBackBtn.Click += (_, _) => CloseDocument();
        DocSaveBtn.Click += (_, _) => SaveDocument();
        KnowledgePane.CloseRequested += ShowReader;
        KnowledgePane.NotesToggled += on => { _graphNotes = on; ShowKnowledgeGraph(); };
        KnowledgePane.NodeOpened += async node =>
        {
            if (node.Kind == "doc" && long.TryParse(node.Key, out var id) && _vault.GetDocuments().FirstOrDefault(d => d.Id == id) is { } d)
            { ShowReader(); SideTabs.SelectedIndex = KnowledgeTab; OpenDocument(d); }
            else if (node.Kind is "verse" or "note" && node.Key.Split('|') is [var book, var chapter, var verse]) await GoToAsync(book, int.Parse(chapter), int.Parse(verse));
        };
        RefreshDocs();
    }

    // ---- list ---------------------------------------------------------------------------------------------------------

    void RefreshDocs()
    {
        if (_vault is null) return;
        var query = DocSearchBox.Text?.Trim();
        var docs = _vault.GetDocuments(string.IsNullOrEmpty(query) ? null : query, tag: _docTag, templates: DocFilterBox.SelectedIndex == 1 ? true : null);
        DocWelcome.IsVisible = _vault.GetDocuments().Count == 0;
        UpdateDocTrashBtn();
        _dropTargets.Clear();
        BuildCategoryChips();
        if (_docCategory is not null) docs = docs.Where(d => _docCategory.Length == 0 ? CategoryOf(d) is null : InCategory(d, _docCategory)).ToList();
        BuildDocTagChips();
        if (DocFilterBox.SelectedIndex == 2)
        {
            if (_selected is int v) { var r = new VerseRef(_curBook, _curChapter, v); docs = docs.Where(d => BibleStudy.Core.Storage.OwnSearch.Mentions(d.Body, r)).ToList(); DocInfo.Text = L("Dokumente, die {0} erwähnen: {1}", Label(r), docs.Count); }
            else { docs = []; DocInfo.Text = L("Erst einen Vers anklicken."); }
        }
        else DocInfo.Text = (docs.Count == 1 ? L("1 Dokument") : L("{0} Dokumente", docs.Count));
        var foreign = BuildDocTree(docs, flat: !string.IsNullOrEmpty(query) || DocFilterBox.SelectedIndex == 2);
        // "all vaults": the documents of the others stand below the own ones; the count above says so (it said "0 Dokumente" before, as if nothing were there)
        if (foreign > 0) { DocInfo.Text += "  ·  " + L("{0} aus anderen Vaults (unten)", foreign); DocWelcome.IsVisible = false; }
    }

    void BuildDocTagChips()
    {
        DocTagChips.Children.Clear();
        foreach (var g in _vault.GetDocuments().SelectMany(d => d.Tags).Where(t => !IsCategoryTag(t)).GroupBy(t => t, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(14))
        {
            var tag = g.Key; var active = string.Equals(_docTag, tag, StringComparison.OrdinalIgnoreCase);
            DocTagChips.Children.Add(FilterChip($"#{tag} {g.Count()}", active, null, () => { _docTag = active ? null : tag; RefreshDocs(); }));
        }
    }

    void InsertIntoDoc(string? text, string? hint)
    {
        if (text is null) { DocPathText.Text = hint ?? ""; return; }
        if (DocReadBtn.IsChecked == true) DocReadBtn.IsChecked = false;
        RestoreDocSelection();   // the menu that inserts took the focus: the place is where the user left the text
        Splice(_docSel.End, _docSel.End, text);
        DocBodyBox.Focus();
    }

    // ---- editor -------------------------------------------------------------------------------------------------------

    void OpenDocument(Document d)
    {
        var sameDocument = _doc is { } previous && previous.Id == d.Id && d.Id > 0 && DocEditorPanel.IsVisible;
        if (!sameDocument && _doc is not null && DocEditorPanel.IsVisible) AutoSaveDocument();   // following a link must not lose what was just typed
        // what the caller holds can be old (a button made before another document was renamed, which changed the links in this one)
        if (d.Id > 0 && _vault.GetDocuments().FirstOrDefault(x => x.Id == d.Id) is { } fresh) d = fresh;
        _doc = d;
        DocTitleBox.Text = d.Title; DocBodyBox.Text = d.Body;
        if (!sameDocument) _docSel = (0, 0); DocTagsBox.Text = string.Join(", ", d.Tags.Where(t => !IsCategoryTag(t)));
        FillCategoryBox(d);
        DocTemplateCheck.IsChecked = d.IsTemplate;
        var folders = FolderTree(_vault.GetFolders());
        DocFolderBox.ItemsSource = new List<object> { L("(kein Ordner)") }.Concat(folders).ToList();
        var fid = d.FolderId ?? _newDocFolder;
        DocFolderBox.SelectedIndex = fid is long f2 && folders.FindIndex(x => x.Id == f2) is var fi and >= 0 ? fi + 1 : 0;
        DocPathText.Text = d.Path is null ? "" : L("Verknüpfte Datei: ") + d.Path;
        _miOpenFile.IsVisible = d.Path is not null;
        _miFromTemplate.IsVisible = d.IsTemplate && d.Id > 0;
        _miDelete.IsVisible = _miCopy.IsVisible = _miVersions.IsVisible = d.Id > 0;
        DocMoreBtn.IsVisible = d.Id > 0 || d.Path is not null;   // a document that is not saved yet has nothing in this menu
        DocListPanel.IsVisible = false; DocEditorPanel.IsVisible = true;
        if (!sameDocument)   // saving keeps the mode; a document that exists opens in the finished view (read, click links), a new one in writing mode
        {
            var read = d.Id > 0;
            if (DocReadBtn.IsChecked == read) { if (read) RenderPreview(); }
            else DocReadBtn.IsChecked = read;
        }
        else if (DocReadBtn.IsChecked == true) RenderPreview();
        RefreshDocChips(d);
        UpdateDocStatus();
        _docSnapshot = DocState();
        if (!sameDocument) AnimateIn(DocPage, 0, 10);
        if (d.Id == 0) DocTitleBox.Focus();
    }

    void CloseDocument()
    {
        AutoSaveDocument();
        _doc = null; _newDocFolder = null;
        DocEditorPanel.IsVisible = false; DocListPanel.IsVisible = true;
        RefreshDocs();
    }

    void SaveDocument()
    {
        if (_doc is null) return;
        var title = DocTitleBox.Text?.Trim() ?? "";
        if (title.Length == 0) { DocInfo.Text = ""; DocPathText.Text = L("Bitte einen Titel eingeben."); return; }
        var tags = (DocTagsBox.Text ?? "").Split(',', ';').Where(t => !IsCategoryTag(t.Trim())).Concat(SelectedCategoryTag()).ToArray();
        var body = DocBodyBox.Text ?? "";
        var template = DocTemplateCheck.IsChecked == true;
        var folderId = DocFolderBox.SelectedItem is Folder fo ? fo.Id : (long?)null;
        if (_doc.Id == 0) { var id = _vault.AddDocument(title, body, _doc.Path, template, tags, folderId); _doc = _vault.GetDocuments().First(d => d.Id == id); }
        else
        {
            _vault.UpdateDocument(_doc.Id, title, body, _doc.Path, template, tags, folderId);
            _doc = _vault.GetDocuments().First(d => d.Id == _doc.Id);
        }
        OpenDocument(_doc);
        RefreshCollection();
        DocPathText.Text = (_doc.Path is null ? "" : L("Verknüpfte Datei: ") + _doc.Path + "\n") + L("Gespeichert.");
    }

    /// <summary>Verse references, [[links]] and backlinks of the document, as clickable chips.</summary>
    void RefreshDocChips(Document d)
    {
        DocVerseChips.Children.Clear(); DocLinkChips.Children.Clear(); DocBackChips.Children.Clear();
        var trId = (TranslationBox.SelectedItem as TranslationInfo)?.Id ?? "";
        foreach (var r in DocumentLinks.VerseRefs(d.Body))
            DocVerseChips.Children.Add(Chip(Label(r), () => _ = GoToAsync(r.Book, r.Chapter, r.Verse), trId, null));
        if (DocVerseChips.Children.Count == 0) DocVerseChips.Children.Add(new TextBlock { Text = "–", Opacity = 0.6 });

        var all = _vault.GetDocuments();
        foreach (var link in DocumentLinks.Links(d.Body).DistinctBy(l => (l.Id, l.Title)))
        {
            var target = VaultStore.Resolve(all, link);
            var title = link.Title;
            var text = target is null ? L("„{0}“ (neu anlegen)", title) : target.Title;
            DocLinkChips.Children.Add(Chip(text, () =>
            {
                if (target is not null) OpenDocument(target);
                else OpenDocument(new Document(0, title, "", null, false, DateTime.Now, []));
            }, trId, null));
        }
        if (DocLinkChips.Children.Count == 0) DocLinkChips.Children.Add(new TextBlock { Text = "–", Opacity = 0.6 });

        foreach (var other in all.Where(x => x.Id != d.Id && DocumentLinks.LinksTo(x.Body, d.Id, d.Title)))
            DocBackChips.Children.Add(Chip(other.Title, () => OpenDocument(other), trId, null));
        if (DocBackChips.Children.Count == 0) DocBackChips.Children.Add(new TextBlock { Text = "–", Opacity = 0.6 });
    }

    // ---- creating documents -------------------------------------------------------------------------------------------

    /// <summary>A new document with the chosen verses (all of them when several are chosen) quoted at the top.</summary>
    void NewDocumentFromVerse()
    {
        var verses = ChosenVerses();
        if (verses.Count == 0 || _curChapterData is null) { DocInfo.Text = L("Erst einen Vers anklicken."); return; }
        var r = new VerseRef(_curBook, _curChapter, verses[0]);
        var place = PlaceOf(verses);
        var translation = (TranslationBox.SelectedItem as TranslationInfo)?.ShortName ?? "";
        var body = $"## {place}\n\n> {(verses.Count == 1 ? VerseTextOf(verses[0]) : PassageQuote(verses))}\n> ({translation})\n\n{L("Gedanken:")}\n\n";
        OpenDocument(new Document(0, place, body, null, false, DateTime.Now, AutoTags(r).ToList()));
    }

    async Task LinkFileAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L("Datei verknüpfen"), AllowMultiple = true });
        foreach (var file in files)
        {
            if (await file.LocalPathAsync() is not { } path) continue;
            var body = "";
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".txt" or ".md" or ".markdown" && new FileInfo(path).Length < 2_000_000) body = await File.ReadAllTextAsync(path); // text files become searchable
            var id = _vault.AddDocument(System.IO.Path.GetFileName(path), body, path, false, []);
            if (files.Count == 1) OpenDocument(_vault.GetDocuments().First(d => d.Id == id));
        }
        RefreshDocs();
        DocInfo.Text = L("{0} Datei(en) verknüpft. Die Dateien bleiben, wo sie sind; nur der Verweis wird gespeichert.", files.Count);
    }

    /// <summary>Files that run something when they are opened (a program, a script, a shortcut).</summary>
    static readonly HashSet<string> RunnableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp", ".scr", ".pif", ".lnk", ".url",
        ".hta", ".cpl", ".jar", ".reg", ".sh", ".command", ".app", ".appref-ms", ".application", ".msc", ".scf", ".inf",
        ".msix", ".msixbundle", ".appx", ".appxbundle", ".appinstaller", ".settingcontent-ms",
        // macOS and Linux
        ".tool", ".terminal", ".workflow", ".action", ".scpt", ".applescript", ".pkg", ".mpkg", ".dmg", ".desktop", ".appimage", ".run", ".bin",
        ".deb", ".rpm", ".py", ".pl", ".rb", ".bash", ".zsh", ".csh", ".fish",
    };

    /// <summary>
    /// A program or script: by its ending, or on a Mac or Linux a file without an ending that is marked as executable (a Mac opens such a file
    /// in the Terminal and runs it).
    /// </summary>
    static bool IsRunnable(string path)
    {
        if (RunnableExtensions.Contains(System.IO.Path.GetExtension(path))) return true;
        if (OperatingSystem.IsWindows() || AppPlatform.IsMobile || System.IO.Path.GetExtension(path).Length > 0) return false;
        try { return (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    async void OpenLinkedFile()
    {
        if (_doc?.Path is not { } path) return;
        if (!File.Exists(path)) { DocPathText.Text = L("Die Datei wurde nicht gefunden: ") + path; return; }
        // a link can also be set from outside (the AI tools can create documents): a program or script only runs when the user says so
        if (IsRunnable(path)
            && await AskAsync(L("Programm starten?"), L("Die verknüpfte Datei ist ein Programm oder Skript:\n{0}\n\nStarte sie nur, wenn du sie selbst verknüpft hast und ihr vertraust.", path), L("Abbrechen"), L("Starten")) != 1)
            return;
        try { Shell.Open(path); }
        catch (Exception ex) { DocPathText.Text = L("Öffnen nicht möglich: ") + NetError.Describe(ex); }
    }

    // ---- knowledge graph ----------------------------------------------------------------------------------------------

    bool _graphNotes = true;

    void ShowKnowledgeGraph()
    {
        var docs = _vault.GetDocuments();
        var nodes = new List<KnowledgeNode>(); var edges = new List<(int, int)>();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int Node(string key, Func<KnowledgeNode> make) { if (!index.TryGetValue(key, out var i)) { i = nodes.Count; nodes.Add(make()); index[key] = i; } return i; }
        var gold = Color.Parse("#E3B65F");
        foreach (var d in docs) Node("doc:" + d.Id, () => new KnowledgeNode("doc", d.Title, d.Id.ToString(), gold));
        foreach (var d in docs)
        {
            var from = index["doc:" + d.Id];
            foreach (var link in DocumentLinks.Links(d.Body))
                if (VaultStore.Resolve(docs, link) is { } t && t.Id != d.Id) edges.Add((from, index["doc:" + t.Id]));
            foreach (var r in DocumentLinks.VerseRefs(d.Body))
                edges.Add((from, Node($"v:{r.Book}|{r.Chapter}|{r.Verse}", () => new KnowledgeNode("verse", Label(r), $"{r.Book}|{r.Chapter}|{r.Verse}", HomeView.ColorOf(r.Book)))));
            foreach (var tag in d.Tags)
                edges.Add((from, Node("t:" + tag, () => new KnowledgeNode("tag", "#" + tag, tag, Color.Parse("#9a9890")))));
        }
        // notes on verses: a note links to its verse, to verses it mentions and to documents it links with [[Title]]
        var green = Color.Parse("#6BBF8A");
        foreach (var n in _graphNotes ? _vault.GetNotes() : [])
        {
            var key = $"{n.Ref.Book}|{n.Ref.Chapter}|{n.Ref.Verse}";
            var from = Node("n:" + key, () => new KnowledgeNode("note", n.Text.Replace('\n', ' ').Trim() is { Length: > 28 } s ? s[..28] + "…" : n.Text.Trim(), key, green));
            edges.Add((from, Node("v:" + key, () => new KnowledgeNode("verse", Label(n.Ref), key, HomeView.ColorOf(n.Ref.Book)))));
            foreach (var r in DocumentLinks.VerseRefs(n.Text).Where(r => r != n.Ref))
                edges.Add((from, Node($"v:{r.Book}|{r.Chapter}|{r.Verse}", () => new KnowledgeNode("verse", Label(r), $"{r.Book}|{r.Chapter}|{r.Verse}", HomeView.ColorOf(r.Book)))));
            foreach (var link in DocumentLinks.Links(n.Text))
                if (VaultStore.Resolve(docs, link) is { } t) edges.Add((from, index["doc:" + t.Id]));
        }
        Home.IsVisible = false; ReaderHost.IsVisible = false; GraphPane.IsVisible = false; MapPane.IsVisible = false; TimelinePane.IsVisible = false; FamilyPane.IsVisible = false; KnowledgePane.IsVisible = true;
        KnowledgePane.SetData(nodes, edges);
    }
}
