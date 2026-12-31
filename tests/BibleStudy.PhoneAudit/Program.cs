using System.Collections;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BibleStudy.App;
using BibleStudy.Core.Models;

// The phone layout on a PC: phone sizes (iPhone 14/15, iPhone SE, a small Android), the app filled with data, every screen scrolled page by
// page, the bottom sheets, the pickers and menus, small tap targets, and a finger (raw touch input) in the explorer and the reader.
// Run: dotnet run -c Release --project tests/BibleStudy.PhoneAudit -- <folder for the pictures>. AUDIT_TOUCH_ONLY=1: only the finger tests at 390.
// Limit: Avalonia.Headless raises no Holding gesture, so "hold to open the menu" can only be checked on a device.
Environment.SetEnvironmentVariable("BIBLESTUDY_PHONE", "1");
Environment.SetEnvironmentVariable("BIBLESTUDY_NOAUTOLOAD", "1");   // no basic equipment loaded in the background while the audit runs
// the Glassy Look (on by default) is drawn on the CPU here, seconds per frame: off unless asked for with BIBLESTUDY_GLASS=1
if (Environment.GetEnvironmentVariable("BIBLESTUDY_GLASS") is null) Environment.SetEnvironmentVariable("BIBLESTUDY_GLASS", "0");
Environment.SetEnvironmentVariable("BIBLESTUDY_BACKUPDIR", Path.Combine(Path.GetTempPath(), "bs_phoneaudit_backup"));   // never into the real backup folder
var bin = AppContext.BaseDirectory;
File.WriteAllText(Path.Combine(bin, "portable.flag"), "");
var data = Path.Combine(bin, "Data");
var shots = args.Length > 0 ? args[0] : Path.Combine(bin, "phone-shots");
Directory.CreateDirectory(shots);
var touchOnly = Environment.GetEnvironmentVariable("AUDIT_TOUCH_ONLY") == "1";
// AUDIT_COVER=1: only the check for what the bottom bar or an edge hides for good (Covered.cs), with and without the Glassy Look and the simple mode,
// without pictures. AUDIT_COVER=glass, plain, glass-easy or plain-easy: the pages in one of these looks; glass-cards or plain-cards: the cards, bars, columns
// and dialogs that come over a page. They can run side by side, each from its own copy of the bin folder.
var coverMode = Environment.GetEnvironmentVariable("AUDIT_COVER") ?? "";
var coverOnly = coverMode != "";
var sizes = touchOnly ? new[] { (390, 844) } : new[] { (390, 844), (375, 667), (360, 740) };
if (coverOnly) sizes = [.. sizes, (740, 360)];   // held across too: there the least room is left
// one size only (AUDIT_WIDTH=375): the three can run side by side, each from its own copy of the bin folder
if (int.TryParse(Environment.GetEnvironmentVariable("AUDIT_WIDTH"), out var onlyWidth)) sizes = [.. sizes.Where(s => s.Item1 == onlyWidth)];

AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();
MainWindow.NoShell = true;
const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
void Pump(int n = 6) { for (var i = 0; i < n; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); } }
void Settle(int ms) { var until = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < until) { Pump(2); Thread.Sleep(30); } }
var report = new List<string>();
var openPopups = new List<Popup>();
Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((p, e) => { if (p.IsOpen) { if (!openPopups.Contains(p)) openPopups.Add(p); } else openPopups.Remove(p); });

foreach (var (w, h) in sizes)
{
    // the vault of the size before still holds its database files open in the pool: let go of them, then the folder can go
    Type.GetType("Microsoft.Data.Sqlite.SqliteConnection, Microsoft.Data.Sqlite")?.GetMethod("ClearAllPools")?.Invoke(null, null);
    GC.Collect(); GC.WaitForPendingFinalizers();
    try { if (Directory.Exists(data)) Directory.Delete(data, true); } catch (IOException) { report.Add("  ! data folder still in use: the data of the size before stays"); }
    // not the very first start: its introduction and setup lie over the app, and no finger reaches anything below them
    Directory.CreateDirectory(data);
    File.WriteAllText(Path.Combine(data, "settings.json"), """{"SetupDone":true,"IntroSeen":true,"ReadGesturesSeen":true,"ScenesAsked":true,"ErrorReportsAsked":true,"TourPending":false}""");
    var win = new MainWindow { MinWidth = 0, MinHeight = 0, Width = w, Height = h };
    win.Show();
    Pump(20);
    var startWait = DateTime.Now;
    while ((DateTime.Now - startWait).TotalSeconds < 40)
    {
        Settle(100);
        var st = win.FindControl<TextBlock>("StatusText")?.Text ?? "";
        if ((DateTime.Now - startWait).TotalSeconds > 4 && !st.StartsWith("Lade")) break;
    }
    Settle(2500);

    object? Get(string name) => typeof(MainWindow).GetField(name, All)?.GetValue(win) ?? typeof(MainWindow).GetProperty(name, All)?.GetValue(win);
    object? Invoke(object target, string name, params object?[] a)
    {
        // what is left out gets its default, as in a normal call
        var m = target.GetType().GetMethods(All).Where(m => m.Name == name && m.GetParameters() is var p && p.Length >= a.Length && p.Skip(a.Length).All(x => x.IsOptional))
            .OrderBy(m => m.GetParameters().Length).First();
        var r = m.Invoke(target, [.. a, .. m.GetParameters().Skip(a.Length).Select(p => p.DefaultValue)]);
        if (r is Task t) { var until = DateTime.Now.AddSeconds(25); while (!t.IsCompleted && DateTime.Now < until) Settle(50); }
        return r;
    }
    object? Call(string name, params object?[] a)
    {
        try { return Invoke(win, name, a); }
        catch (Exception e) { report.Add($"  ! {name}: {(e.InnerException ?? e).GetType().Name}: {(e.InnerException ?? e).Message}"); return null; }
    }
    void Quiet(string name, params object?[] a) { try { Invoke(win, name, a); } catch { } }
    void CloseAll()
    {
        foreach (var p in openPopups.ToList()) p.IsOpen = false;
        Quiet("ShowSheet", null, Array.Empty<Control>());
        Pump(4);
    }
    var n = 0;
    void Shot(string file, bool scanToo = true)
    {
        using (var f = win.CaptureRenderedFrame()) f?.Save(Path.Combine(shots, file + ".png"));
        report.Add($"== {file}");
        if (scanToo) foreach (var line in Scan(win, w, h)) report.Add("  " + line);
        var pi = 0;
        foreach (var p in openPopups.Where(p => p.IsOpen).ToList())
        {
            if ((typeof(Popup).GetProperty("Host", All)?.GetValue(p) as TopLevel ?? (p.Child is { } pc ? TopLevel.GetTopLevel(pc) : null)) is { } tl && tl != win)
            {
                pi++;
                using (var f = tl.CaptureRenderedFrame()) f?.Save(Path.Combine(shots, $"{file}_popup{pi}.png"));
                var cw = p.Child?.Bounds.Width ?? 0; var ch = p.Child?.Bounds.Height ?? 0;
                report.Add($"  POPUP{pi} {p.Child?.GetType().Name} {cw:0}x{ch:0} (screen {w}x{h})" + (cw > w ? "  WIDER THAN SCREEN" : "") + (ch > h ? "  TALLER THAN SCREEN" : ""));
                foreach (var line in Scan(tl, w, h, popup: true)) report.Add("    " + line);
            }
        }
    }
    // the screen, then page by page down its main scrolling area
    void Screen(string name, int settle = 700)
    {
        Settle(settle);
        var file = $"{w}x{h}_{n++:00}_{name}";
        Shot(file);
        var sv = win.GetVisualDescendants().OfType<ScrollViewer>()
            .Where(s => s.IsEffectivelyVisible && s.Viewport.Height > 150 && s.Extent.Height - s.Viewport.Height > 60 && !s.GetVisualAncestors().OfType<Popup>().Any())
            .OrderByDescending(s => s.Viewport.Width * s.Viewport.Height).FirstOrDefault();
        if (sv is null) return;
        var page = 1;
        report.Add($"  (scrolls: content {sv.Extent.Height:0} high, view {sv.Viewport.Height:0})");
        while (page < 8 && sv.Offset.Y < sv.Extent.Height - sv.Viewport.Height - 2)
        {
            sv.Offset = new Vector(sv.Offset.X, Math.Min(sv.Extent.Height - sv.Viewport.Height, sv.Offset.Y + sv.Viewport.Height * 0.85));
            Settle(250);
            Shot($"{file}_s{page++}");
        }
        sv.Offset = new Vector(sv.Offset.X, 0);
        Pump(4);
    }

    // ---- a Bible of its own: without a network (a test machine, the cloud) the reader stayed empty and every check of the text failed -----
    try
    {
        var local = (BibleStudy.Core.Import.LocalBibleStore)Get("_local")!;
        var verses = new List<BibleStudy.Core.Import.ParsedVerse>();
        foreach (var (b, c) in new[] { ("GEN", 1), ("JHN", 1), ("JHN", 3), ("ROM", 8) })
            for (var v = 1; v <= 30; v++) verses.Add(new(b, c, v, [new Segment($"Das Licht scheint in der Finsternis ({b} {c},{v}).")]));
        var tid = local.Save(new BibleStudy.Core.Import.ParsedBible("Prüfbibel", "PRÜF", "de", verses, []));
        Invoke(win, "ReloadTranslationsAsync", tid);
        if (win.FindControl<ComboBox>("TranslationBox") is { } tbox && (tbox.SelectedItem as TranslationInfo)?.Id != tid)
            tbox.SelectedItem = tbox.Items.OfType<TranslationInfo>().First(x => x.Id == tid);
        Settle(600);
        Invoke(win, "GoToAsync", "JHN", 1, (int?)1);
        Settle(800);
    }
    catch (Exception e) { report.Add($"  ! own Bible: {(e.InnerException ?? e).Message}"); }

    // ---- the app filled with data, like after a few weeks of use --------------------------------------------------------
    try
    {
        var vault = Get("_vault")!;
        var book = (string)Get("_curBook")!;
        var chapter = (int)Get("_curChapter")!;
        var trans = (win.FindControl<ComboBox>("TranslationBox")?.SelectedItem as TranslationInfo)?.Id ?? "";
        string[] colors = ["#F5C542", "#5B8DEF", "#3FB27F", "#E0607E", "#8E6CE0"];
        for (var v = 1; v <= 14; v++)
        {
            var r = new VerseRef(book, chapter, v);
            if (v % 2 == 1) Invoke(vault, "SetNote", r, $"Notiz zu Vers {v}: Das Wort war am Anfang – ein ziemlich langer Gedanke, der über mehrere Zeilen geht und auf Joh 3,16 und 1. Mose 1,1 verweist.");
            Invoke(vault, "AddMark", trans, r, 0, 12, "Im Anfang war", colors[v % colors.Length], v % 3 == 0 ? "Wichtig für die Predigt" : "", null, (IEnumerable<string>)(v % 2 == 0 ? new[] { "Predigt", "Christus" } : new[] { "Licht" }), 0);
            if (v % 3 == 0) Invoke(vault, "ToggleBookmark", r, "Im Anfang war das Wort, und das Wort war bei Gott, und das Wort war Gott.");
        }
        foreach (var f in new[] { "Predigtreihe Johannes", "Hauskreis", "Wortstudien Griechisch" }) Invoke(vault, "AddFolder", f);
        foreach (var (title, tag) in new[] { ("Das Wort wurde Fleisch – Predigt zu Johannes 1,1-18", "Predigt"), ("Logos: Wortstudie", "Wortstudie"), ("Johannes der Täufer", "Personenstudie"), ("Gebetsabend 12. März", "Gebet"), ("Fragen aus dem Hauskreis", "Frage"), ("Licht und Finsternis im Johannesevangelium – Themenstudie", "Themenstudie") })
            Invoke(vault, "AddDocument", title, $"# {title}\n\nText mit Joh 1,1 und [[Logos: Wortstudie]]. " + string.Concat(Enumerable.Repeat("Ein Absatz zum Ausprobieren. ", 20)), null, false, (IEnumerable<string>)new[] { tag }, null);
        for (var i = 1; i <= 6; i++) Invoke(vault, "AddTodo", $"To-do {i}: Römer {i + 2} vergleichen und Notizen für den Hauskreis machen", i % 2 == 0 ? new VerseRef(book, chapter, i) : null, null, i % 3 == 0 ? DateOnly.FromDateTime(DateTime.Today.AddDays(i)) : null);
        for (var i = 1; i <= 5; i++) Invoke(vault, "AddPrayer", $"Gebetsanliegen {i}: für die Familie, die Gemeinde und die Menschen im Hauskreis, die gerade krank sind", i % 2 == 0 ? new VerseRef(book, chapter, i) : null);
        Invoke(vault, "AddToQueue", (IEnumerable<(VerseRef, string)>)Enumerable.Range(1, 10).Select(v => (new VerseRef(book, chapter, v), $"Johannes {chapter},{v}")).ToList());
        foreach (var m in new[] { "RefreshLists", "RefreshBookmarks", "RefreshTodos", "RefreshDocs", "RefreshQueue", "RefreshCollection", "RefreshNotesTree", "RefreshExplorer", "RefreshVaultUi" }) Quiet(m);
        Quiet("ShowChapterAsync", null, false);
        var sb = win.FindControl<TextBox>("SearchBox");
        if (sb is not null) { sb.Text = "Licht"; Call("SearchAsync"); }
        Settle(1500);
    }
    catch (Exception e) { report.Add($"  ! seeding: {(e.InnerException ?? e).Message}"); }

    var pTitle = Get("_pTitle") as Control;
    var pTrans = Get("_pTrans") as Control;

    // ---- nothing hidden for good: every page scrolled to its end stands clear of the bottom bar and of every edge ----------------------
    if (coverOnly)
    {
        var settings = (BibleStudy.Core.Storage.AppSettings)Get("_settings")!;
        settings.Animations = false;
        // (as on a phone, where every popup lies in the window itself)
        win.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<Popup>(x)) { Setters = { new Avalonia.Styling.Setter(Popup.ShouldUseOverlayLayerProperty, true) } });
        var side = win.FindControl<Control>("SidePanel")!; var main = win.FindControl<Control>("MainArea")!;
        var pages = 0;
        void Rest() { for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); } }
        foreach (var glass in new[] { true, false })
        foreach (var easy in new[] { false, true })
        {
            var look = (glass ? "glass" : "plain") + (easy ? "-easy" : "");
            if (coverMode != "1" && coverMode != look && coverMode != look + "-cards") continue;
            CloseAll(); Call("ShowReader");
            settings.GlassLook = glass; Call("ApplyGlassLook"); Call("SetEasyMode", easy, true); Rest();
            void Cover(string name, Control? part = null, bool overBar = false)
            {
                for (var until = DateTime.Now.AddMilliseconds(120); DateTime.Now < until; Thread.Sleep(5)) Rest();
                foreach (var o in win.OwnedWindows.ToList()) o.Close();
                if (part != Get("_notices")) (Get("_notices") as Panel)?.Children.Clear();   // (a note that came meanwhile goes again by itself)
                var sheet = Get("_sheetLayer") as Control; var bar = Get("_pNav") as Control;
                Visual root = part ?? openPopups.LastOrDefault(p => p.IsOpen && p.Child is not null && TopLevel.GetTopLevel(p.Child) == win)?.Child ?? (sheet is { IsVisible: true } ? (Control)Get("_sheetBox")! : side.IsVisible ? side
                    : win.FindControl<Panel>("LeftArea")!.Children.LastOrDefault(c => c.IsVisible && c is UserControl or Grid) ?? main);
                pages++; if (Environment.GetEnvironmentVariable("AUDIT_TIMES") == "1") Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} {name}");
                var found = Covered.Check(win, root, sheet is { IsVisible: true } || overBar || part is null && openPopups.Any(p => p.Child == root) ? null : bar, Rest, glass ? null : () => { Rest(); Pump(3); });
                report.Add($"== {w}x{h} {(glass ? "glass" : "plain")}{(easy ? " easy" : "")} {name}  [{(root as Control)?.Name ?? root.GetType().Name}]");
                foreach (var line in found.Take(25)) report.Add("  COVER FAIL  " + line);
            }
            if (coverMode.EndsWith("-cards") || coverMode == "1" && !easy) Cards();
            if (coverMode.EndsWith("-cards")) continue;
            Call("ShowHome"); Cover("start");
            Call("ShowReader"); Cover("reader");
            Call("SelectVerse", 3); Cover("reader, verse chosen");
            Call("ShowVerseMenu", 3, pTitle!, null); Cover("verse menu"); CloseAll();
            Call("ShowToolsSheet"); Cover("sheet Werkzeuge"); CloseAll();
            Call("ShowMoreSheet"); Cover("sheet Mehr"); CloseAll();
            Call("ShowFontBar"); Cover("sheet Schrift"); CloseAll();
            Call("ShowBookPicker", pTitle, pTitle); Cover("picker Buch"); CloseAll();
            Call("ShowChapterPicker", pTitle); Cover("picker Kapitel"); CloseAll();
            Call("ShowTranslationPicker", pTrans); Cover("picker Übersetzung"); CloseAll();
            Call("ShowLanguagePicker"); Cover("picker Sprache"); CloseAll();
            // every tab, in the side panel and in a page of its own (the way from "Mehr")
            foreach (var g in (Array)typeof(MainWindow).GetField("NavGroups", All)!.GetValue(null)!)
            {
                var gName = (string)g.GetType().GetProperty("Name")!.GetValue(g)!;
                foreach (var t in (Array)g.GetType().GetProperty("Tabs")!.GetValue(g)!)
                {
                    var index = (int)t.GetType().GetProperty("Index")!.GetValue(t)!; var label = (string)t.GetType().GetProperty("Label")!.GetValue(t)!;
                    CloseAll(); Call("ShowReader"); Quiet("SelectVerse", 3); Call("RevealSideTab", index); Cover($"{gName} › {label}");
                    if (easy) continue;
                    Call("ShowReader"); Call("OpenWork", g, (int?)index); Cover($"{gName} › {label} (page)");
                    if (_windowsOf(win) is { } open) foreach (var d in open.Values.Cast<object>().ToList()) Quiet("Restore", d);
                }
            }
            if (win.FindControl<Panel>("Rail") is { } areas)
                foreach (var b in areas.Children.OfType<Button>().Where(b => b.Tag is "adv" && b.IsVisible).ToList())
                {
                    CloseAll(); Call("ShowReader"); b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(300);
                    Cover("area " + (b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "?"));
                }
            foreach (var wonder in Enum.GetValues<Wonder>()) { CloseAll(); Call("ShowReader"); Call("ShowWonderAsync", wonder); Cover("wonder " + wonder); }
            var more = ((Array)typeof(MainWindow).GetField("NavGroups", All)!.GetValue(null)!).Cast<object>().First(g => (string)g.GetType().GetProperty("Name")!.GetValue(g)! == "Mehr");
            var settingsIndex = (int)typeof(MainWindow).GetField("SettingsTab", All)!.GetValue(null)!;
            for (var area = 0; area < ((Array)typeof(MainWindow).GetField("SettingsAreas", All)!.GetValue(null)!).Length; area++)
            {
                CloseAll(); Call("ShowReader"); Call("OpenWork", more, (int?)settingsIndex); Call("ShowSettingsArea", (int?)area); Cover($"settings {area}");
            }
            Call("ShowSettingsArea", (int?)null);
            CloseAll(); Call("ShowReader"); Call("ShowFeatures"); Cover("all features"); Call("OnPhoneBack");

            // what comes over a page (cards, notes, players) or changes the reader, and the dialogs, which are pages of the whole screen on a phone
            void Cards()
            {
                object? Fire(string name, params object?[] a)
                {
                    try
                    {
                        var m = typeof(MainWindow).GetMethods(All).Where(m => m.Name == name && m.GetParameters() is var p && p.Length >= a.Length && p.Skip(a.Length).All(x => x.IsOptional)).OrderBy(m => m.GetParameters().Length).First();
                        return m.Invoke(win, [.. a, .. m.GetParameters().Skip(a.Length).Select(p => p.DefaultValue)]);
                    }
                    catch (Exception e) { report.Add($"  ! {name}: {(e.InnerException ?? e).Message}"); return null; }
                }
                Control? Part(string field) => Get(field) as Control;
                void Card(string name, string field, bool overBar = false)
                {
                    if (Part(field) is { } card && TopLevel.GetTopLevel(card) == win) Cover(name, card, overBar);
                    else report.Add($"  COVER FAIL  {name} did not come up");
                }
                var planning = ((Array)typeof(MainWindow).GetField("NavGroups", All)!.GetValue(null)!).Cast<object>().First(g => (string)g.GetType().GetProperty("Name")!.GetValue(g)! == "Planen");
                Func<Task> nothing = () => Task.CompletedTask; Action none = () => { };
                Call("ShowReader");
                Fire("ShowUndoToast", "3 Einträge gelöscht", nothing, null, true); Card("undo, reader", "_undoToast"); Call("HideUndoToast"); Rest();
                Call("OpenWork", planning, null); Fire("ShowUndoToast", "3 Einträge gelöscht", nothing, null, true); Card("undo, page", "_undoToast"); Call("HideUndoToast"); Rest();
                Call("ShowReader"); Fire("NotifyMessage", "Neue Version", "Es gibt eine neue Version mit vielen Verbesserungen.", "Öffnen", none, "Später", none); Card("notice", "_notices");
                (Get("_notices") as Panel)?.Children.Clear();
                Fire("ShowBookDone", "JHN"); Card("book done", "_bookDone"); Call("HideBookDone");
                Fire("ShowReadGestures", false); Card("gestures card", "_gestureCard"); Fire("CloseReadGestures", true);
                Fire("ShowIntroAsync"); for (var i = 0; i < 4; i++) { Card($"introduction {i}", "_introLayer", true); if (Part("_introLayer")?.GetVisualDescendants().OfType<Button>().LastOrDefault(b => b.Classes.Contains("primary")) is { } on) { on.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Rest(); } }
                if (Part("_introLayer") is not null) Fire("CloseIntro");
                Fire("OpenPalette"); Cover("palette", win.GetVisualDescendants().OfType<Control>().LastOrDefault(c => c.GetType().Name.Contains("Palette")) ?? main, true); Quiet("ClosePalette");
                win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Rest();
                // every card of the tours: a long text on a small screen
                for (var tab = 0; tab < 60; tab++)
                    if (typeof(MainWindow).GetMethod("TabTourSteps", All)?.Invoke(typeof(MainWindow).GetMethod("TabTourSteps", All)!.IsStatic ? null : win, [tab]) is Array steps)
                        for (var i = 0; i < steps.Length; i++) { Fire("ShowTabTour", tab, i); Card($"tab tour {tab}/{i}", "_tabTourCard", true); }
                Fire("CloseTabTour", false);
                if (Fire("DeepTourSteps") is Array deep)
                {
                    for (var i = 0; i < deep.Length; i++) { Fire("BuildDeepCard", deep.GetValue(i), i, deep.Length); Card($"deep tour {i}", "_deepCard", true); }
                    Fire("CloseDeepTour", false); Rest();
                }
                CloseAll(); foreach (var o in win.OwnedWindows.ToList()) o.Close();
                // the players between the page and the bottom bar
                foreach (var name in new[] { "AudioBar", "QueueBar" })
                {
                    win.FindControl<Control>(name)!.IsVisible = true; Call("ShowReader"); Cover("reader + " + name); Cover(name, win.FindControl<Control>(name)); Call("OpenWork", planning, null); Cover("page + " + name);
                    win.FindControl<Control>(name)!.IsVisible = false;
                }
                Call("ShowReader"); Call("ShowThread", true); Cover("reader + thread graph"); Call("ShowThread", false);
                // the dialogs: a page as wide as the screen and as high as what its title bar leaves (one that fits its content scrolls there, see AndroidWindow)
                foreach (var name in new[] { "ShowBackupCleanupAsync", "ShowCalculatorAsync", "ShowChapterReportAsync", "ShowChiasmFinderAsync", "ShowDownloadAll", "ShowMessageCenter", "ShowPathsAsync", "ShowQuiz", "ShowVersionPickerAsync", "ShowKeysWindow",
                    "ShowWordStatsAsync", "ShowWhatsNewAsync", "ShowErrorReports", "ShowSourcesNoticeAsync", "ShowVerseEditsAsync", "OpenMyFeedback", "ShowQuiet", "ShowSetupAsync", "ShowReminder" })
                {
                    if (!typeof(MainWindow).GetMethods(All).Any(m => m.Name == name)) continue;
                    Fire(name); Settle(400);
                    var dialog = win.OwnedWindows.LastOrDefault();
                    if (dialog is null) { report.Add($"  (no dialog from {name})"); if (name == "ShowQuiet") Fire("EndQuiet"); continue; }
                    if (dialog.SizeToContent == SizeToContent.Manual)
                    {
                        dialog.MinWidth = dialog.MinHeight = 0; dialog.Width = w; dialog.Height = h - 52; Settle(200);
                        pages++;
                        report.Add($"== {w}x{h} dialog {name}");
                        void Lay() { for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); } }
                        foreach (var line in Covered.Check(dialog, dialog, null, Lay, () => { Lay(); Pump(3); }).Take(25)) report.Add("  COVER FAIL  " + line);
                    }
                    dialog.Close(); Rest();
                }
            }
        }
        report.Add($"{pages} pages checked");
        win.Close(); Pump(10);
        continue;
    }

    if (!touchOnly)
    {
        Call("ShowHome"); Screen("start");
        Call("ShowReader"); Screen("reader");
        Call("SelectVerse", 3); Screen("reader_verse_selected");
        Call("ShowVerseMenu", 3, pTitle!, null); Screen("verse_menu"); CloseAll();
        Call("ShowToolsSheet"); Screen("sheet_Werkzeuge"); CloseAll();
        Call("ShowMoreSheet"); Screen("sheet_Mehr"); CloseAll();
        Call("ShowFontBar"); Screen("sheet_Schrift"); CloseAll();
        Call("ShowBookPicker", pTitle, pTitle); Screen("picker_Buch"); CloseAll();
        Call("ShowChapterPicker", pTitle); Screen("picker_Kapitel"); CloseAll();
        Call("ShowTranslationPicker", pTrans); Screen("picker_Übersetzung"); CloseAll();
        Call("ShowLanguagePicker"); Screen("picker_Sprache"); CloseAll();

        // every tab of every area, a verse selected, with data
        var groups = (Array)typeof(MainWindow).GetField("NavGroups", All)!.GetValue(null)!;
        var done = new HashSet<int>();
        foreach (var g in groups)
        {
            var gName = (string)g.GetType().GetProperty("Name")!.GetValue(g)!;
            foreach (var t in (Array)g.GetType().GetProperty("Tabs")!.GetValue(g)!)
            {
                var index = (int)t.GetType().GetProperty("Index")!.GetValue(t)!;
                var label = (string)t.GetType().GetProperty("Label")!.GetValue(t)!;
                if (!done.Add(index)) continue;
                CloseAll();
                Call("ShowReader"); Quiet("SelectVerse", 3);
                Call("RevealSideTab", index);
                Screen($"{Safe(gName)}_{Safe(label)}", 1500);
            }
        }
        // the areas of the "More" sheet that are no tab group (graph, map, timeline …): pressed like a person would
        if (win.FindControl<Panel>("Rail") is { } rail)
            foreach (var b in rail.Children.OfType<Button>().Where(b => b.Tag is "adv").ToList())
            {
                var label = b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "adv";
                CloseAll(); Call("ShowReader");
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Screen($"Bereich_{Safe(label)}", 2500);
            }
        // the settings: every area there is
        var settingsTab = (int)(typeof(MainWindow).GetField("SettingsTab", All)?.GetValue(null) ?? -1);
        if (settingsTab >= 0)
            for (var area = 0; area < ((Array)typeof(MainWindow).GetField("SettingsAreas", All)!.GetValue(null)!).Length; area++)
            {
                CloseAll(); Call("ShowReader"); Call("RevealSideTab", settingsTab); Call("ShowSettingsArea", (int?)area);
                Screen($"settings_{area}");
            }
        // a document in the editor
        CloseAll(); Call("ShowReader");
        var knowledge = (int)typeof(MainWindow).GetField("KnowledgeTab", All)!.GetValue(null)!;
        Call("RevealSideTab", knowledge);
        var doc = new BibleStudy.Core.Storage.Document(0, "Ein ziemlich langer Titel für ein Dokument zum Ausprobieren", "Text mit Joh 3,16\n\n" + string.Concat(Enumerable.Repeat("Ein Absatz zum Ausprobieren, damit der Editor voll ist. ", 40)), null, false, DateTime.Now, []);
        // the canvas: its list, and one with cards
        Call("ShowWonderAsync", Wonder.Canvas); Screen("canvas_list");
        var boards = (BibleStudy.Core.Storage.VaultStore)Get("_vault")!; var boardUid = boards.AddCanvas("Aus Gnade").Uid;
        CloseAll(); Call("PutOnCanvas", boards.GetCanvases().First(c => c.Uid == boardUid), new List<(string, string)> { ("JHN 3:16", "Denn also hat Gott die Welt geliebt"), ("EPH 2:8", "Denn aus Gnade seid ihr selig geworden") });
        Call("ShowWonderAsync", Wonder.Canvas); Screen("canvas"); Call("ShowReader");
        // the structure of a passage: its list, one that is open, a chosen line
        Call("ShowWonderAsync", Wonder.Thoughts); Screen("thoughts_list");
        var words = BibleStudy.Core.Thoughts.ThoughtText.Of([(3, 16, "Denn also hat Gott die Welt geliebt, dass er seinen eingeborenen Sohn gab, damit jeder, der an ihn glaubt, nicht verloren gehe, sondern ewiges Leben habe."), (3, 17, "Denn Gott hat seinen Sohn nicht in die Welt gesandt, damit er die Welt richte.")]);
        var thoughts = win.FindControl<WonderView>("WonderPane")!.Thoughts;
        thoughts.Open(boards.AddThought("Johannes 3,16–17", "JHN 3:16-17", "LUT", BibleStudy.Core.Thoughts.ThoughtMap.Propose(words, "de")).Uid); Screen("thoughts"); Call("ShowReader");
        Call("OpenDocument", doc); Screen("doc_editor");
        CloseAll(); Call("ShowReader"); Call("RevealSideTab", (int)typeof(MainWindow).GetField("ExplorerTab", All)!.GetValue(null)!); Call("SetExPick", true, null); Screen("explorer_pick");
        Call("SetExPick", false, null);
        CloseAll();
    }

    // ---- the arrows of a row that scrolls sideways ("Weiterarbeiten") stay under a sheet that comes up over it -----------------------------
    try
    {
        report.Add($"== {w}x{h}_arrows");
        CloseAll(); Call("ShowHome"); Settle(900);
        var home = win.FindControl<Control>("Home")!;
        List<Control> Arrows() => win.GetVisualDescendants().OfType<Control>().Where(c => c.GetType().Name == "ScrollHint").ToList();
        ScrollViewer? Row() => home.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(s => s.IsEffectivelyVisible && s.Extent.Width > s.Viewport.Width + 2 && s.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled);
        var row = Row();
        var inRow = row is not null && Arrows().Any(a => row.IsVisualAncestorOf(a));
        report.Add($"  FUNC {(inRow ? "PASS" : "FAIL")}  Startseite: die Pfeile gehören zur Reihe „Weiterarbeiten“  (Reihe {row is not null}, Pfeile {Arrows().Count})");
        if (row is not null)
        {
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
            {
                win.RequestedThemeVariant = theme; Settle(700);
                // the row where the head of the sheet will lie, moved a little: both arrows show (the page is built anew for each theme)
                row = Row()!;
                if (row.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() is { } page) page.Offset = new Vector(0, Math.Max(0, page.Offset.Y + row.TranslatePoint(default, win)!.Value.Y - h * 0.55));
                row.Offset = new Vector(40, 0); Settle(500);
                Shot($"{w}x{h}_arrows_{theme}", false);
                Call("ShowToolsSheet"); Settle(900);
                Shot($"{w}x{h}_arrows_{theme}_sheet", false);
                var loose = Arrows().Count(a => a.GetVisualAncestors().OfType<AdornerLayer>().Any());
                report.Add($"  FUNC {(loose == 0 ? "PASS" : "FAIL")}  Werkzeuge-Blatt ({theme}): keine Pfeile in der Ebene über allem  ({loose})");
                CloseAll(); Settle(500);
            }
        }
        Call("ShowReader");
    }
    catch (Exception e) { report.Add($"  ! arrows: {(e.InnerException ?? e).Message}"); }

    // ---- what a person does: a passage and a word searched, as typed on the phone (the field, its keyboard, Enter) ----------------------
    {
        void Func(string what, bool ok, string detail) => report.Add($"  FUNC {(ok ? "PASS" : "FAIL")}  {what}  ({detail})");
        string At() => $"{Get("_curBook")} {Get("_curChapter")}";
        void Type(TextBox box, string text)
        {
            box.Text = "";
            box.Focus(); Pump(4);
            win.KeyTextInput(text); Pump(4);
            win.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); win.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Settle(1500);
        }
        report.Add($"== {w}x{h}_functions");
        // how far one is in the chapter: a tint in the bottom bar that is clearly seen, begins empty and ends at the right edge
        try
        {
            CloseAll(); Call("ShowReader"); Settle(500);
            var nav = (Control)Get("_pNav")!; var text = win.FindControl<ScrollViewer>("ReaderScroll")!;
            var wash = ((List<Border>)Get("_readingWashes")!).Single(b => nav.IsVisualAncestorOf(b));
            static double Lum(Color c) { static double L(byte b) { var v = b / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); } return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B); }
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
            {
                win.RequestedThemeVariant = theme; Settle(500);
                double At01() => ((ScaleTransform)wash.RenderTransform!).ScaleX;
                text.Offset = default; Settle(200); var start = At01();
                text.ScrollToEnd(); Settle(300); var end = At01();
                Func($"Lesefortschritt ({theme}): oben leer, am Ende voll", wash.IsVisible && start < 0.01 && end > 0.99, $"{wash.IsVisible} {start:0.00} {end:0.00}");
                var tint = Lum(((LinearGradientBrush)wash.Background!).GradientStops[1].Color); win.TryFindResource("BsSurface", theme, out var surface); var bar = Lum(((ISolidColorBrush)surface!).Color);
                var seen = (Math.Max(tint, bar) + 0.05) / (Math.Min(tint, bar) + 0.05);
                Func($"Lesefortschritt ({theme}): hebt sich von der Leiste ab", seen >= 1.35, $"{seen:0.00}");
            }
            text.Offset = default; Settle(200);
        }
        catch (Exception e) { report.Add($"  FUNC FAIL  Lesefortschritt: {(e.InnerException ?? e).Message}"); }
        try
        {
            CloseAll(); Call("ShowReader"); Call("GoToAsync", "GEN", 1, (int?)1); Settle(400);
            // the search tab: a passage opens, and the reader comes to the front
            Call("PhoneGoto", "Suchen"); Settle(600);
            var sbox = win.FindControl<TextBox>("SearchBox")!;
            Type(sbox, "Joh 3,16");
            Func("Suche: „Joh 3,16“ + Enter schlägt die Stelle auf", At() == "JHN 3" && win.FindControl<Control>("ReaderHost")!.IsEffectivelyVisible && !win.FindControl<Control>("SidePanel")!.IsVisible, $"jetzt {At()}, Suche offen {win.FindControl<Control>("SidePanel")!.IsVisible}");
            // a word: hits, and a tap on one opens it
            Call("PhoneGoto", "Suchen"); Settle(600);
            Type(sbox, "Licht");
            var hits = ((System.Collections.IEnumerable?)win.FindControl<ListBox>("SearchList")!.ItemsSource)?.Cast<object>().Count() ?? 0;
            Func("Suche: ein Wort findet Verse", hits > 0, $"{hits} Treffer, „{win.FindControl<TextBlock>("SearchInfo")?.Text}“");
            // the collection of all features: a row opens, its button leads there, and the back key goes back to the help page
            Call("ShowFeatures"); Settle(1500);
            var features = (Grid)Get("_features")!;
            List<Button> Listed() => features.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("listrow") && b.IsEffectivelyVisible).ToList();
            var listed = Listed().Count;
            if (listed > 2) Listed()[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(400); Shot($"{w}x{h}_features");
            Func("Hilfe: alle Funktionen stehen da und erklären sich", listed == BibleStudy.Core.Features.FeatureGuide.All.Count && features.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == "Mehr › Gehe zu und Befehle"), $"{listed} Zeilen");
            Call("OnPhoneBack"); Settle(500);
            Func("Hilfe: Zurück führt von den Funktionen zur Hilfe", !features.IsVisible && win.FindControl<Button>("TourBtn")!.IsEffectivelyVisible, $"{features.IsVisible}");
            // the row of views: the open one stands in it to be seen, also the last one of a long row
            foreach (var (tab, label) in new[] { ("StatsTab", "Statistik"), ("SynopsisTab", "Synopse"), ("PlanTab", "Lesepläne"), ("XrefTab", "Querverweise") })
            {
                var index = typeof(MainWindow).GetField(tab, All)?.GetValue(null) as int? ?? 4;   // (the cross references have no constant of their own)
                Call("RevealSideTab", index); Settle(700);
                var chosen = win.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("seg") && b.Classes.Contains("active") && b.IsEffectivelyVisible && (b.Content as string == label || b.Tag is int t && t == index));
                var x = chosen?.TranslatePoint(default, win)?.X ?? -1;
                Func($"Ansichten-Reihe: „{label}“ ist zu sehen", chosen is not null && x >= 0 && x + chosen.Bounds.Width <= w, $"x={x:0}..{x + (chosen?.Bounds.Width ?? 0):0} von {w}");
            }
            // a book the open Bible does not contain has a name all the same
            var missing = (string)Call("Label", new VerseRef("COL", 1, 16))!;
            Func("Buch, das der Bibel fehlt, hat einen Namen", !missing.Contains("COL"), missing);
            // the title at the top: the book picker takes a whole passage too
            CloseAll(); Call("ShowReader"); Settle(300);
            Call("ShowBookPicker", pTitle, pTitle); Settle(600);
            var pickerBox = openPopups.Where(pp => pp.IsOpen).SelectMany(pp => pp.Child?.GetVisualDescendants().OfType<TextBox>() ?? []).FirstOrDefault();
            if (pickerBox is not null)
            {
                pickerBox.Focusable = true;
                Type(pickerBox, "Röm 8,28");
                Func("Titel oben: „Röm 8,28“ + Enter öffnet die Stelle", At() == "ROM 8", $"jetzt {At()}");
            }
            else Func("Titel oben: Suchfeld in der Buchauswahl gefunden", false, "kein Feld");
            CloseAll();
        }
        catch (Exception e) { report.Add($"  ! functions: {(e.InnerException ?? e).GetType().Name}: {(e.InnerException ?? e).Message}"); }
    }

    // ---- a finger: raw touch input as the phone sends it (down, moves, up), measured against what the app does ------------------
    try
    {
        var impl = typeof(TopLevel).GetProperty("PlatformImpl", All)!.GetValue(win)!;
        var input = (Action<RawInputEventArgs>)impl.GetType().GetProperty("Input", All)!.GetValue(impl)!;
        var touch = (TouchDevice)Activator.CreateInstance(typeof(TouchDevice), nonPublic: true)!;
        var ctor = typeof(RawTouchEventArgs).GetConstructors(All).First(c => c.GetParameters().Length == 7 && c.GetParameters()[4].ParameterType == typeof(Point));
        object root = win is IInputRoot ? win : (typeof(TopLevel).GetProperties(All).FirstOrDefault(pp => typeof(IInputRoot).IsAssignableFrom(pp.PropertyType))?.GetValue(win) ?? win);
        long id = 1;
        void T(RawPointerEventType type, Point p)
        {
            input((RawInputEventArgs)ctor.Invoke([touch, (ulong)Environment.TickCount64, root, type, p, RawInputModifiers.None, id]));
            Pump(3);
        }
        void Tap(Point p) { T(RawPointerEventType.TouchBegin, p); Settle(80); T(RawPointerEventType.TouchEnd, p); Settle(300); id++; }
        void Drag(Point from, double dy, int holdAfterMs)
        {
            T(RawPointerEventType.TouchBegin, from);
            for (var i = 1; i <= 10; i++) { T(RawPointerEventType.TouchUpdate, new Point(from.X, from.Y + dy * i / 10)); Settle(16); }
            Settle(holdAfterMs);   // the finger rests after the scroll
            T(RawPointerEventType.TouchEnd, new Point(from.X, from.Y + dy)); Settle(300); id++;
        }
        int Picked() => ((IList)Get("_exSel")!).Count;
        bool Picking() => (bool)Get("_exPick")!;
        bool MenuOpen() => openPopups.Any(p => p.IsOpen) || win.GetVisualDescendants().OfType<ContextMenu>().Any(c => c.IsOpen);
        List<Point> Rows()
        {
            var list = (Panel)Get("_exList")!;
            return list.Children.Where(c => c.IsEffectivelyVisible && c.Bounds.Height > 20 && c.TranslatePoint(default, win) is { } p && p.Y > 60 && p.Y + c.Bounds.Height < h - 80)
                .Select(c => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), win)!.Value).ToList();
        }
        void Check(string what, bool ok, string detail) => report.Add($"  TOUCH {(ok ? "PASS" : "FAIL")}  {what}  ({detail})");
        void OpenExplorer() { CloseAll(); Call("ShowReader"); Call("RevealSideTab", (int)typeof(MainWindow).GetField("ExplorerTab", All)!.GetValue(null)!); Settle(1200); }

        report.Add($"== {w}x{h}_touch");
        // the lists of the drop-downs: swiping scrolls them and chooses nothing, wherever the list stands; only a tap chooses
        {
            // (as on a phone, where every popup lies in the window itself)
            win.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<Popup>(x)) { Setters = { new Avalonia.Styling.Setter(Popup.ShouldUseOverlayLayerProperty, true) } });
            CloseAll(); Call("ShowReader"); Call("RevealSideTab", (int)typeof(MainWindow).GetField("SettingsTab", All)!.GetValue(null)!); Call("ShowSettingsArea", (int?)5); Settle(700);   // reading and marking
            var drop = win.FindControl<ComboBox>("ReminderTimeBox")!;
            drop.IsEnabled = true; drop.BringIntoView(); Settle(500);
            var last = drop.ItemCount - 1;
            foreach (var (where, start, dy, sway) in new[] { ("Mitte, hoch", 24, -160.0, 0.0), ("Mitte, runter", 24, 160.0, 0.0), ("Mitte, kurz", 24, -14.0, 0.0), ("Mitte, schräg", 24, -120.0, 40.0), ("ganz unten, weiter hoch", last, -160.0, 0.0), ("ganz unten, kurz hoch", last, -14.0, 0.0), ("ganz unten, runter", last, 160.0, 0.0), ("ganz oben, weiter runter", 0, 160.0, 0.0), ("ganz oben, kurz runter", 0, 14.0, 0.0), ("ganz oben, hoch", 0, -160.0, 0.0) })
            {
                drop.SelectedIndex = start; Settle(100);
                Tap(drop.TranslatePoint(new Point(drop.Bounds.Width / 2, drop.Bounds.Height / 2), win)!.Value); Settle(500);
                var items = drop.GetRealizedContainers().OfType<ComboBoxItem>().Where(c => TopLevel.GetTopLevel(c) == win).ToList();
                if (!drop.IsDropDownOpen || items.Count == 0) { Check($"Auswahlliste ({where}): geht auf", false, $"offen={drop.IsDropDownOpen}, {items.Count} Einträge im Fenster"); continue; }
                var list = items[0].FindAncestorOfType<ScrollViewer>()!;
                var from = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height / 2), win)!.Value; var was = list.Offset.Y;
                T(RawPointerEventType.TouchBegin, from);
                for (var i = 1; i <= 10; i++) { T(RawPointerEventType.TouchUpdate, new Point(from.X + sway * i / 10, from.Y + dy * i / 10)); Settle(16); }
                T(RawPointerEventType.TouchEnd, new Point(from.X + sway, from.Y + dy)); Settle(400); id++;
                var room = dy < 0 ? list.Extent.Height - list.Viewport.Height - was : was;
                Check($"Auswahlliste ({where}): wischen wählt nichts", drop.IsDropDownOpen && drop.SelectedIndex == start && (room < 2 || Math.Abs(list.Offset.Y - was) > 2), $"offen={drop.IsDropDownOpen}, gewählt {start}→{drop.SelectedIndex}, gescrollt {was:0}→{list.Offset.Y:0} von {list.Extent.Height - list.Viewport.Height:0}");
                drop.IsDropDownOpen = false; Settle(300);
            }
            Tap(drop.TranslatePoint(new Point(drop.Bounds.Width / 2, drop.Bounds.Height / 2), win)!.Value); Settle(500);
            var other = drop.GetRealizedContainers().First(c => drop.IndexFromContainer(c) == 3);
            Tap(other.TranslatePoint(new Point(other.Bounds.Width / 2, other.Bounds.Height / 2), win)!.Value);
            Check("Auswahlliste: Tippen wählt den Eintrag", !drop.IsDropDownOpen && drop.SelectedIndex == 3, $"offen={drop.IsDropDownOpen}, gewählt {drop.SelectedIndex}");

            // a menu: a swipe that ends on an entry does nothing, a tap runs it
            var ran = 0;
            var entries = Enumerable.Range(1, 4).Select(i => new MenuItem { Header = $"Eintrag {i}" }).ToList();
            foreach (var m in entries) m.Click += (_, _) => ran++;
            var flyout = new MenuFlyout { ItemsSource = entries };
            flyout.ShowAt(drop); Settle(600);
            Point Entry(int i) => entries[i].TranslatePoint(new Point(entries[i].Bounds.Width / 2, entries[i].Bounds.Height / 2), win)!.Value;
            var inWindow = TopLevel.GetTopLevel(entries[0]) == win;
            if (inWindow) Drag(Entry(3), Entry(1).Y - Entry(3).Y, 0);
            Check("Menü: wischen führt nichts aus", inWindow && ran == 0 && flyout.IsOpen, $"im Fenster={inWindow}, ausgeführt {ran}, offen={flyout.IsOpen}");
            if (!flyout.IsOpen) { flyout.ShowAt(drop); Settle(600); }
            ran = 0;
            if (inWindow) Tap(Entry(2));
            Check("Menü: Tippen führt den Eintrag aus", ran == 1 && !flyout.IsOpen, $"ausgeführt {ran}, offen={flyout.IsOpen}");
            CloseAll();
        }
        {
            // the bar while the voice reads aloud: the speed buttons and a tap beside them leave it standing, only × closes it
            CloseAll(); Call("ShowReader"); Settle(400);
            var bar = win.FindControl<Border>("AudioBar")!;
            Point Mid(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), win)!.Value;
            var settings = (BibleStudy.Core.Storage.AppSettings)Get("_settings")!;
            var rate = settings.SpeakRate = 0;
            Call("ShowBarMode", true); bar.IsVisible = true; Settle(500);
            Shot($"{w}x{h}_vorlesen");
            foreach (var (name, want) in new[] { ("AudioFasterBtn", 1), ("AudioFasterBtn", 2), ("AudioSlowerBtn", 1), ("AudioSpeedBtn", 0), ("AudioTitle", 0) })
            {
                Tap(Mid(win.FindControl<Control>(name)!)); Settle(700);
                Check($"Vorlesen: Leiste bleibt nach Tipp auf {name}", bar.IsVisible && (bool)Get("_speechMode")! && settings.SpeakRate == want, $"sichtbar={bar.IsVisible}, Tempo {settings.SpeakRate}");
            }
            var close = win.FindControl<Button>("AudioCloseBtn")!;
            Tap(Mid(close));
            Check("Vorlesen: × beendet und schließt die Leiste", !bar.IsVisible && !(bool)Get("_speechMode")! && Mid(close).X < w, $"sichtbar={bar.IsVisible}, × bei x={Mid(close).X:0}");
            settings.SpeakRate = rate;
        }
        {
            // the three dots on a tile of the canvas list open their menu and not the canvas behind them
            var vault = (BibleStudy.Core.Storage.VaultStore)Get("_vault")!;
            if (vault.GetCanvases().Count == 0) vault.AddCanvas("Aus Gnade");
            CloseAll(); Call("ShowWonderAsync", Wonder.Canvas); Settle(500);
            var canvases = win.GetVisualDescendants().OfType<CanvasView>().First();
            canvases.ShowList(); Settle(400);
            var tile = canvases.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<Button>().Any());
            var dots = tile.GetVisualDescendants().OfType<Button>().First();
            Tap(dots.TranslatePoint(new Point(dots.Bounds.Width / 2, dots.Bounds.Height / 2), win)!.Value);
            Check("Canvas: die drei Punkte einer Kachel öffnen nur das Menü", MenuOpen() && canvases.OpenUid is null, $"Menü={MenuOpen()}, Canvas offen={canvases.OpenUid is not null}");
            CloseAll();
        }
        OpenExplorer();
        var rows = Rows();
        report.Add($"  (explorer rows on screen: {rows.Count})");
        if (rows.Count >= 3)
        {
            // 1. scrolling with a finger that rests on a row at the end: no menu, no choosing
            Drag(rows[^1], -(rows[^1].Y - rows[0].Y), 1000);
            Check("Explorer: wischen und danach 1 s halten öffnet kein Menü", !MenuOpen(), MenuOpen() ? "Menü ist offen" : "kein Menü");
            Check("Explorer: wischen startet keinen Auswahlmodus", !Picking() && Picked() <= 1, $"Auswahlmodus={Picking()}, gewählt={Picked()}");
            CloseAll();
            // 2. choosing: each tap ticks exactly one row; a scroll ticks nothing
            OpenExplorer(); Call("SetExPick", true, null); Settle(400);
            foreach (var s in win.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible)) s.Offset = default;
            Settle(300);
            var list0 = (Panel)Get("_exList")!;
            var tickable = list0.Children.Where(c => c.IsEffectivelyVisible && c.Bounds.Height > 20 && c.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "✓") && !c.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("(0)") == true) && c.TranslatePoint(default, win) is { } p && p.Y > 60 && p.Y + c.Bounds.Height < h - 200).ToList();
            Point Mid(Control c) => c.TranslatePoint(new Point(c.Bounds.Width * 0.6, c.Bounds.Height / 2), win)!.Value;
            var before = Picked();
            if (tickable.Count >= 2)
            {
                var a = tickable[0]; var b = tickable[1];
                Tap(Mid(a));
                Check("Auswahlmodus: 1 Tippen hakt genau 1 Eintrag an", Picked() == before + 1, $"vorher {before}, nachher {Picked()}");
                Tap(Mid(b));
                Check("Auswahlmodus: 2. Tippen hakt genau 1 weiteren an", Picked() == before + 2, $"jetzt {Picked()}");
                Tap(Mid(a));
                Check("Auswahlmodus: nochmal Tippen auf A hakt A wieder ab", Picked() == before + 1, $"jetzt {Picked()}");
            }
            else Check("Auswahlmodus: anhakbare Einträge gefunden", false, $"{tickable.Count}");
            rows = Rows();
            var beforeScroll = Picked();
            Drag(rows[^1], -(rows[^1].Y - rows[0].Y), 0);
            Check("Auswahlmodus: wischen hakt nichts an/ab", Picked() == beforeScroll, $"vorher {beforeScroll}, nachher {Picked()}");
            Call("SetExPick", false, null); CloseAll();
            // 3. a tap (not choosing) opens the row and chooses nothing
            OpenExplorer(); rows = Rows();
            Tap(rows[0]);
            Check("Explorer: Tippen (ohne Auswahlmodus) startet keinen Auswahlmodus", !Picking(), $"Auswahlmodus={Picking()}");
            CloseAll();
        }
        else Check("Explorer: genug Einträge für den Test", false, $"{rows.Count} Zeilen sichtbar");

        // the to-dos from the top bar: a sheet with every button on the screen (the window was wider than the phone); closed while one is edited, what was typed stays
        {
            CloseAll(); Quiet("SetTodosAllVaults", true); Call("ShowTodoPopup"); Settle(700);
            var todoList = (StackPanel)Get("_todoPopupList")!;
            var beyond = todoList.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.TranslatePoint(new Point(b.Bounds.Width, 0), win) is { } p && p.X > w).ToList();
            Check("To-dos: alle Knöpfe liegen im Bild", todoList.Children.Count > 0 && beyond.Count == 0, $"{todoList.Children.Count} Blöcke, {beyond.Count} Knöpfe rechts draußen");
            var store = (BibleStudy.Core.Storage.VaultStore)Get("_vault")!;
            var first = store.GetTodos().First(t => !t.Done);
            typeof(MainWindow).GetField("_todoEditing", All)!.SetValue(win, store.Name + "|" + first.Id);
            Quiet("RefreshTodos"); Settle(300);
            var edit = ((StackPanel)Get("_todoPopupList")!).GetVisualDescendants().OfType<TextBox>().First(t => t.Text == first.Text);
            edit.Focus(); edit.Text = "Am Handy geändert"; Call("CloseSheet"); Settle(600);
            Check("To-dos: Schließen beim Bearbeiten speichert", store.GetTodos().Any(t => t.Id == first.Id && t.Text == "Am Handy geändert"), store.GetTodos().First(t => t.Id == first.Id).Text);
            CloseAll();
        }

        // the timeline: one finger pulls it, two zoom, a tap on a label opens the card
        CloseAll(); Call("ShowReader"); Settle(400); win.FindControl<Button>("TimelineBtn")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(1200);
        var line = win.GetVisualDescendants().OfType<TimelineCanvas>().First();
        Point On(double x, double y) => line.TranslatePoint(new Point(line.Bounds.Width * x, line.Bounds.Height * y), win)!.Value;
        double Span() => line.Window.To - line.Window.From;
        line.ShowEpoch(BibleStudy.Core.Models.Timeline.Load().Epochs[9]); Settle(900);
        var (left, wide) = (line.Window.From, Span());
        T(RawPointerEventType.TouchBegin, On(0.8, 0.9)); for (var i = 1; i <= 8; i++) T(RawPointerEventType.TouchUpdate, On(0.8 - 0.06 * i, 0.9)); T(RawPointerEventType.TouchEnd, On(0.32, 0.9)); Settle(900); id++;
        Check("Zeitleiste: wischen bewegt sie", line.Window.From > left + 1 && line.Chosen is null, $"von {left:0.0} nach {line.Window.From:0.0}");
        var (one, two) = (id, id + 1);
        void Two(RawPointerEventType type, double far) { id = one; T(type, On(0.5 - far, 0.5)); id = two; T(type, On(0.5 + far, 0.5)); }
        Two(RawPointerEventType.TouchBegin, 0.1); for (var i = 1; i <= 8; i++) Two(RawPointerEventType.TouchUpdate, 0.1 + 0.03 * i); Two(RawPointerEventType.TouchEnd, 0.34); id = two + 1; Settle(700);
        Check("Zeitleiste: zwei Finger zoomen", Span() < wide * 0.5 && line.Chosen is null, $"von {wide:0.0} auf {Span():0.0}");
        var baptism = BibleStudy.Core.Models.Timeline.Load().Items.First(i => i.Id.StartsWith("john-baptizes-jesus"));
        line.GoTo(baptism, 20); Settle(1200);
        if (line.BoxOf(baptism) is { } label) Tap(line.TranslatePoint(label.Center, win)!.Value);
        Check("Zeitleiste: Tippen öffnet die Karte", line.Chosen?.Id == baptism.Id, line.Chosen?.Name ?? "nichts gewählt");
        Settle(500);
        Check("Zeitleiste: der gewählte Eintrag bleibt über der Karte sichtbar", line.BoxOf(baptism) is { } box && box.Top >= 0 && box.Bottom < line.Bounds.Height && box.Center.X > 0 && box.Center.X < line.Bounds.Width, $"{line.BoxOf(baptism)} in {line.Bounds.Size}");
        Call("ShowReader"); Settle(300);

        // the reader: a tap selects one verse, a scroll selects none
        CloseAll(); Call("ShowReader"); Settle(800);
        var verses = win.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible && t.TranslatePoint(default, win) is { } p && p.Y > 80 && p.Y < h - 120 && p.X >= 0)
            .Select(t => t.TranslatePoint(new Point(Math.Min(60, t.Bounds.Width / 2), t.Bounds.Height / 2), win)!.Value).ToList();
        if (verses.Count >= 3)
        {
            Quiet("SelectVerse", 0);
            var sel0 = Get("_selected");
            Drag(verses[^1], -(verses[^1].Y - verses[0].Y), 1000);
            var sel1 = Get("_selected");
            Check("Lesen: wischen + halten wählt keinen Vers", Equals(sel0, sel1) && !MenuOpen(), $"vorher {sel0 ?? "-"}, nachher {sel1 ?? "-"}, Menü {MenuOpen()}");
            CloseAll();
            Tap(verses[1]);
            Check("Lesen: Tippen wählt einen Vers", Get("_selected") is int, $"gewählt {Get("_selected") ?? "-"}");
            CloseAll();
        }
        else Check("Lesen: Verse gefunden", false, $"{verses.Count}");

        // a commentary in the text: the small menu with "copy" comes only for a finger that rests long, never while the page scrolls
        // (no main loop runs here: while nothing else happens the timers must be moved on by hand)
        void Rest(int ms) { for (var until = Environment.TickCount64 + ms; Environment.TickCount64 < until;) { typeof(Dispatcher).GetMethod("PromoteTimers", All)!.Invoke(Dispatcher.UIThread, null); Settle(50); } }
        CloseAll(); Call("ShowReader"); Settle(400);
        var scroll = win.FindControl<ScrollViewer>("ReaderScroll")!;
        var comment = Activator.CreateInstance(typeof(MainWindow).GetNestedType("ChapterComment", All)!, new CommentaryInfo("audit", "Prüfkommentar", "", "de"), 1, 1, string.Join(" ", Enumerable.Repeat("Ein Kommentar zum Prüfen des langen Drückens.", 12)));
        win.FindControl<Panel>("ReaderPanel")!.Children.Insert(0, (Control)Call("InlineCommentCard", comment, true)!);
        scroll.Offset = default; Settle(500);
        var text = win.GetVisualDescendants().OfType<SelectableTextBlock>().First(t => t.IsEffectivelyVisible && t.Text?.StartsWith("Ein Kommentar zum") == true);
        Point OnComment() => text.TranslatePoint(new Point(text.Bounds.Width / 2, text.Bounds.Height * 0.75), win)!.Value;
        // slow at first: the page takes the finger after a few pixels, and the window hears nothing of it any more
        var at = OnComment(); var y = 0.0; var popped = false;
        T(RawPointerEventType.TouchBegin, at);
        for (var until = Environment.TickCount64 + 2200; Environment.TickCount64 < until;) { y -= 1; T(RawPointerEventType.TouchUpdate, new Point(at.X, at.Y + y)); Rest(16); popped |= MenuOpen(); }
        T(RawPointerEventType.TouchEnd, new Point(at.X, at.Y + y)); Settle(300); id++;
        Check("Kommentar: langsam scrollen öffnet kein Menü", !popped && !MenuOpen() && scroll.Offset.Y > 5, $"Menü {popped || MenuOpen()}, gescrollt {scroll.Offset.Y:0}");
        CloseAll(); scroll.Offset = default; Settle(500); at = OnComment();
        T(RawPointerEventType.TouchBegin, at);
        T(RawPointerEventType.TouchUpdate, new Point(at.X, at.Y - 4)); T(RawPointerEventType.TouchUpdate, new Point(at.X, at.Y - 8)); T(RawPointerEventType.TouchUpdate, new Point(at.X, at.Y - 9));
        T(RawPointerEventType.TouchEnd, new Point(at.X, at.Y - 9)); id++; Rest(2000);
        Check("Kommentar: kurz anschieben und loslassen öffnet danach kein Menü", !MenuOpen(), $"Menü {MenuOpen()}");
        CloseAll(); scroll.Offset = default; Settle(500); at = OnComment();
        T(RawPointerEventType.TouchBegin, at); Rest(1100);
        var early = MenuOpen(); Rest(900);
        Check("Kommentar: Menü erst nach langem Ruhen", !early && MenuOpen(), $"nach 1,1 s {early}, nach 2 s {MenuOpen()}");
        T(RawPointerEventType.TouchEnd, at); id++; CloseAll();
    }
    catch (Exception e) { report.Add($"  ! touch: {(e.InnerException ?? e).GetType().Name}: {(e.InnerException ?? e).Message}"); }

    win.Close();
    Pump(10);
}
File.WriteAllLines(Path.Combine(shots, "report.txt"), report);
Console.WriteLine($"{report.Count} lines, {report.Count(l => l.Contains("TOUCH FAIL"))} touch failures, {report.Count(l => l.Contains("FUNC FAIL"))} function failures, {report.Count(l => l.Contains("COVER FAIL"))} hidden parts, {report.Count(l => l.TrimStart().StartsWith("KEY"))} key hints");
return report.Any(l => l.Contains("TOUCH FAIL") || l.Contains("FUNC FAIL") || l.Contains("COVER FAIL")) ? 1 : 0;

static IDictionary? _windowsOf(MainWindow win) => typeof(MainWindow).GetField("_windows", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(win) as IDictionary;

static string Safe(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray());

/// <summary>What reaches out of the screen sideways, text cut off without "…", and tap targets smaller than 32 px.</summary>
static IEnumerable<string> Scan(TopLevel win, double width, double height, bool popup = false)
{
    var seen = 0; var small = 0; var keys = 0;
    foreach (var v in win.GetVisualDescendants().OfType<Control>())
    {
        if (!v.IsEffectivelyVisible || v.Bounds.Width <= 0 || v.Bounds.Height <= 0) continue;
        if (v.TranslatePoint(default, win) is not { } tl) continue;
        if (tl.Y > win.Bounds.Height || tl.Y + v.Bounds.Height < 0) continue;
        if (!popup && v.GetVisualAncestors().OfType<Popup>().Any()) continue;
        var sideways = v.GetVisualAncestors().Any(a => a is ScrollViewer { HorizontalScrollBarVisibility: not ScrollBarVisibility.Disabled } sv && sv.Extent.Width > sv.Viewport.Width + 1
            || a is ScrollContentPresenter { CanHorizontallyScroll: true });
        var right = tl.X + v.Bounds.Width;
        string What() => v.GetType().Name + (v.Name is { Length: > 0 } nm ? "#" + nm : "") + (v is TextBlock tb ? " \"" + Cut(tb.Text ?? "") + "\"" : v is ContentControl { Content: string c } ? " \"" + Cut(c) + "\"" : v is ContentControl { Content: Control cc } && cc.GetVisualDescendants().Prepend(cc).OfType<TextBlock>().FirstOrDefault()?.Text is { Length: > 0 } inner ? " \"" + Cut(inner) + "\"" : "");
        if (!sideways && (right > width + 1.5 || tl.X < -1.5) && v is TextBlock or Button or TextBox or ComboBox or Border { Child: not null } or Image)
        {
            if (seen++ < 60) yield return $"OUT  {What()}  x={tl.X:0}..{right:0} (screen {width:0})";
        }
        else if (v is TextBlock t && t.TextWrapping == TextWrapping.NoWrap && t.TextTrimming == TextTrimming.None && !sideways && t.Text is { Length: > 0 }
                 && t.DesiredSize.Width > t.Bounds.Width + 2)
        {
            if (seen++ < 60) yield return $"CUT  {What()}  needs {t.DesiredSize.Width:0}, has {t.Bounds.Width:0}";
        }
        // a phone has no keyboard: no "Strg+K", "(Enter)", "Esc …" in what it shows (texts, hints in empty fields, tips)
        foreach (var text in new[] { (v as TextBlock)?.Text, (v as TextBox)?.PlaceholderText, (v as ContentControl)?.Content as string, ToolTip.GetTip(v) as string })
            if (text is { Length: > 0 } && KeyText.IsMatch(text) && keys++ < 30) yield return $"KEY  {What()}  \"{Cut(text)}\"";
        if (v is Button or ToggleButton or CheckBox or ComboBox or TextBox && tl.Y >= 0 && tl.Y + v.Bounds.Height <= height && (v.Bounds.Height < 32 || v.Bounds.Width < 32) && v.IsHitTestVisible
            && !v.GetVisualAncestors().OfType<ScrollBar>().Any() && v is not RepeatButton)
        {
            if (small++ < 25) yield return $"SMALL {What()}  {v.Bounds.Width:0}x{v.Bounds.Height:0} at y={tl.Y:0}";
        }
    }
    static string Cut(string s) => s.Length > 40 ? s[..40] + "…" : s;
}

partial class Program
{
    internal static readonly System.Text.RegularExpressions.Regex KeyText = new(@"\b(?:Strg|Ctrl|Cmd|Alt|Umschalt|Shift)\s?\+|\(Enter\)|\+ Enter\b|\bEsc\b|\bEnter (?:sendet|zum|sends|to )|Mausrad|mouse wheel");
}
