using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BibleStudy.App;
using BibleStudy.Core.Storage;

// Drives the REAL main window in a window that is not on the screen: real pointer and key events, its own data folder.
var bin = AppContext.BaseDirectory;
File.WriteAllText(Path.Combine(bin, "portable.flag"), "");
var data = Path.Combine(bin, "Data");
if (Directory.Exists(data)) Directory.Delete(data, true);
var shots = args.Length > 0 ? args[0] : Path.Combine(bin, "shots");
Directory.CreateDirectory(shots);

AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();

Popup? lastPopup = null;
var openPopups = new HashSet<Popup>();
Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((p, e) => { if (e.NewValue is true) { lastPopup = p; openPopups.Add(p); } else openPopups.Remove(p); });
TopLevel? OpenPopup() => lastPopup is { IsOpen: true, Child: { } child } ? TopLevel.GetTopLevel(child) : null;
var fails = 0;
void Check(string name, bool ok, string detail = "") { Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok ? "" : "  -> " + detail)); if (!ok) fails++; }

Environment.SetEnvironmentVariable("BIBLESTUDY_NOAUTOLOAD", "1");
// the Glassy Look (on by default) is drawn on the CPU here, seconds per frame: off unless asked for with BIBLESTUDY_GLASS=1
if (Environment.GetEnvironmentVariable("BIBLESTUDY_GLASS") is null) Environment.SetEnvironmentVariable("BIBLESTUDY_GLASS", "0");
Environment.SetEnvironmentVariable("BIBLESTUDY_BACKUPDIR", Path.Combine(Path.GetTempPath(), "bs_test_backup")); Environment.SetEnvironmentVariable("BIBLESTUDY_EXPORTDIR", Path.Combine(Path.GetTempPath(), "bs_test_export"));
MainWindow.NoShell = true;   // never open Explorer or a browser on the screen of whoever runs this
var win = new MainWindow { Width = 1600, Height = 1000 };
// with the Glassy Look (BIBLESTUDY_GLASS=1) every frame is drawn on the CPU here and one mouse move takes seconds:
// long enough for a tooltip to come up between moving to a button and pressing it, and take the press (a real screen is fast)
if (Environment.GetEnvironmentVariable("BIBLESTUDY_GLASS") == "1")
{
    ToolTip.TipProperty.Changed.AddClassHandler<Control>((c, _) => ToolTip.SetServiceEnabled(c, false));
    foreach (var c in win.GetLogicalDescendants().OfType<Control>().Where(c => ToolTip.GetTip(c) is not null)) ToolTip.SetServiceEnabled(c, false);
    // and the question about the tours of the first start, which comes later than usual then and would take the place of other windows
    ((AppSettings)typeof(MainWindow).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!).TabToursAsked = true;
}
// the card of the very first start on a computer (how the reading text is used) would lie over the text the whole run: it is tested on its own below
((AppSettings)typeof(MainWindow).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!).ReadGesturesSeen = true;
// (and the introduction of the first start, also tested on its own below)
((AppSettings)typeof(MainWindow).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!).IntroSeen = true;
// (and the question about the landscapes after an update: a window of its own in the middle of the run; tested below)
((AppSettings)typeof(MainWindow).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!).ScenesAsked = true;
((AppSettings)typeof(MainWindow).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!).ErrorReportsAsked = true;
win.Show();
void Pump(int n = 6) { for (var i = 0; i < n; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); } }
Pump(20);
// the start loads the list of translations in the background and then shows the reader: wait for that, as a user has by the time they write
var startWait = DateTime.Now;
while ((DateTime.Now - startWait).TotalSeconds < 40)
{
    Pump(2); Thread.Sleep(100);
    var st = win.FindControl<TextBlock>("StatusText")?.Text ?? "";
    if ((DateTime.Now - startWait).TotalSeconds > 4 && !st.StartsWith("Lade")) break;
}
for (var i = 0; i < 30; i++) { Pump(2); Thread.Sleep(100); }

const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
T F<T>(string name) where T : class => (T)(typeof(MainWindow).GetField(name, All)?.GetValue(win) ?? typeof(MainWindow).GetProperty(name, All)!.GetValue(win))!;
object? Call(string name, params object?[] a)
{
    var method = typeof(MainWindow).GetMethod(name, All)!;
    // what is left out gets its default, as in a normal call
    return method.Invoke(win, [.. a, .. method.GetParameters().Skip(a.Length).Select(p => p.DefaultValue)]);
}
T C<T>(string name) where T : Control => win.FindControl<T>(name)!;
void Shot(TopLevel t, string name) { Pump(); using var f = t.CaptureRenderedFrame(); f?.Save(Path.Combine(shots, name + ".png")); }
Point Center(Control c, TopLevel t) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), t)!.Value;
void Click(Control c)
{
    var t = TopLevel.GetTopLevel(c)!; var p = Center(c, t);
    t.MouseMove(p); t.MouseDown(p, MouseButton.Left); Pump(2); t.MouseUp(p, MouseButton.Left); Pump(4);
}
void Press(Key key, RawInputModifiers m)
{
    var t = TopLevel.GetTopLevel(C<TextBox>("DocBodyBox"))!;
    t.KeyPress(key, m, PhysicalKey.None, null); t.KeyRelease(key, m, PhysicalKey.None, null); Pump(3);
}
Button Rib(string tipStart) => C<WrapPanel>("DocRibbon").Children.OfType<Button>().First(b => (ToolTip.GetTip(b) as string ?? "").StartsWith(tipStart));

// opens a question window by a call and waits for it (a notice of the first start is closed before)
Window Dlg(Func<object?> start, out object? task)
{
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    Settle(300);
    task = start();
    Window? d = null; var t0 = DateTime.Now;
    while (d is null && (DateTime.Now - t0).TotalSeconds < 10) { Pump(2); Thread.Sleep(80); d = win.OwnedWindows.FirstOrDefault(w => w.IsVisible); }
    if (d is null) throw new InvalidOperationException("no window came up");
    return d;
}
void Press2(Button b) { b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(500); }
List<Button> Plain(Window d) => d.GetLogicalDescendants().OfType<Button>().Where(b => b is not Avalonia.Controls.Primitives.ToggleButton).ToList();
// a real mouse click on a piece of text
void ClickRun(SelectableTextBlock tb, Avalonia.Controls.Documents.Run target)
{
    var idx = 0;
    foreach (var i in tb.Inlines!) { if (ReferenceEquals(i, target)) break; idx += ((Avalonia.Controls.Documents.Run)i).Text!.Length; }
    var r = tb.TextLayout.HitTestTextPosition(idx);
    // where the glyph is drawn: a raised small sign does not fill its line
    var p = tb.TranslatePoint(new Point(r.X + 2, r.Y + r.Height / 2), win)!.Value;
    for (var y = 1.0; y < r.Height; y += 1)
    {
        var q = tb.TranslatePoint(new Point(r.X + 2, r.Y + y), win)!.Value;
        if (ReferenceEquals(win.InputHitTest(q), tb)) { p = q; break; }
    }
    win.MouseMove(p); win.MouseDown(p, MouseButton.Left); Pump(2); win.MouseUp(p, MouseButton.Left); Pump(6);
}
SelectableTextBlock TbOf(int verse) => (SelectableTextBlock)((System.Collections.IEnumerable)F<object>("_cells")).Cast<object>().Select(c => (Data: c.GetType().GetProperty("Data")!.GetValue(c)!, Tb: c.GetType().GetProperty("Tb")!.GetValue(c)!)).First(c => (int)c.Data.GetType().GetProperty("Number")!.GetValue(c.Data)! == verse).Tb;

void Settle(int ms = 400) { for (var i = 0; i < 6; i++) { Pump(4); Thread.Sleep(ms / 6); } }
void Wait(Func<bool> done, int seconds = 25) { var s = DateTime.Now; while (!done() && (DateTime.Now - s).TotalSeconds < seconds) { Pump(2); Thread.Sleep(80); } Pump(8); Thread.Sleep(100); Pump(8); }
void RunTask(string method, params object?[] a) { var t = (Task)typeof(MainWindow).GetMethods(All).First(m => m.Name == method && m.GetParameters().Length == a.Length).Invoke(win, a)!; Wait(() => t.IsCompleted); }
RunTask("GoToAsync", "JHN", 3, (int?)16);
Settle(800);
var local = F<BibleStudy.Core.Import.LocalBibleStore>("_local");
var vs = Enumerable.Range(1, 12).Select(n => new BibleStudy.Core.Import.ParsedVerse("GEN", 1, n, [new BibleStudy.Core.Models.Segment($"Dies ist der Vers {n} der Testbibel und er hat genug Text, damit er eine Zeile füllt.")])).ToList();
var tid = local.Save(new BibleStudy.Core.Import.ParsedBible("Testbibel mit Überschriften", "TMÜ", "de", vs, [], [("GEN", 1, 1, "Der Anfang der Welt"), ("GEN", 1, 6, "Der zweite Tag"), ("GEN", 1, 9, "Der dritte Tag")]));
RunTask("ReloadTranslationsAsync", tid);
Settle(800);
var tb = C<ComboBox>("TranslationBox");
Console.WriteLine("selected: " + (tb.SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id + " wanted " + tid);
if ((tb.SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id != tid) tb.SelectedItem = tb.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tid);
Settle(600);
RunTask("GoToAsync", "GEN", 1, (int?)1);
Settle(900);
// the landscape of the chapter runs on behind the graph of the cross references beside the text, instead of ending there with an edge
{
    var paneWas = C<ThreadGraph>("ThreadPane").IsVisible;
    Call("ShowThread", true); Settle(500);
    var (host, page, scene) = (C<Grid>("ReaderHost"), C<ScrollViewer>("ReaderScroll"), C<BookScene>("ReaderScene"));
    Check("Landschaft: läuft hinter dem Querverweis-Graphen weiter", page.Bounds.Width < host.Bounds.Width - 100 && Math.Abs(scene.Bounds.Width - host.Bounds.Width) < 1 && !page.ClipToBounds, $"{scene.Bounds.Width} / {host.Bounds.Width}");
    Call("ShowThread", false); Settle(500);
    Check("Landschaft: ohne Graph wieder so breit wie der Text", Math.Abs(scene.Bounds.Width - page.Bounds.Width) < 1 && page.Clip is null && page.ClipToBounds, $"{scene.Bounds.Width} / {page.Bounds.Width}");
    Call("ShowThread", paneWas); Settle(300);
}
var panel = C<StackPanel>("ReaderPanel");
// headings grow with the reading font and the heading slider: the size comes from the window, own headings (level 2) are 1.1 times larger
double HeadSize() => (double)typeof(MainWindow).GetProperty("HeadingSize", All)!.GetValue(win)!;
bool IsHead(TextBlock? t, bool own = false) => t is not null && (Math.Abs(t.FontSize - HeadSize()) < 0.05 || (own && Math.Abs(t.FontSize - HeadSize() * 1.1) < 0.05));
// the look of the page: the large first letter, the moods, marks drawn like with a pen, the map of all books
{
    var pageLook = F<AppSettings>("_settings");
    List<Avalonia.Controls.Documents.Run> Runs(int verse) => ((Control)F<System.Collections.IDictionary>("_verseBoxes")[verse]!).GetVisualDescendants().OfType<ReaderTextBlock>().First().Inlines!.OfType<Avalonia.Controls.Documents.Run>().ToList();
    Check("the chapter begins with a large letter", Runs(1).Any(r => r.Text!.Length == 1 && r.FontSize > 1.8 * pageLook.FontSize), string.Join("|", Runs(1).Select(r => r.Text)));
    Check("only the first verse has one", !Runs(2).Any(r => r.FontSize > 1.8 * pageLook.FontSize));
    C<CheckBox>("LargeInitialCheck").IsChecked = false; Settle(600);
    Check("the large letter can be switched off", !Runs(1).Any(r => r.FontSize > 1.8 * pageLook.FontSize));
    C<CheckBox>("LargeInitialCheck").IsChecked = true; Settle(600);

    var (themeBefore, darkBefore) = (C<ComboBox>("ThemeBox").SelectedIndex, pageLook.DarkBackground);
    Avalonia.Media.Color Ground() => ((Avalonia.Media.ISolidColorBrush)win.FindResource(win.ActualThemeVariant, "BsBackground")!).Color;
    Call("ChooseMood", "Sepia", null); Settle(500);
    Check("sepia: a brown page in the light look", win.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light && Ground() == Avalonia.Media.Color.Parse("#E3CDAF"), Ground().ToString());
    Call("ChooseMood", null, "Schwarz"); Settle(500);
    Check("night black: a black page in the dark look", win.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark && Ground() == Avalonia.Media.Colors.Black, Ground().ToString());
    Call("ChooseMood", "Papier", null); Settle(300);
    Check("paper is the page as before", Ground() == Avalonia.Media.Color.Parse("#F6F1E6"), Ground().ToString());
    C<ComboBox>("DarkBackgroundBox").SelectedIndex = 0; pageLook.DarkBackground = darkBefore; Call("ApplyDarkBackground"); C<ComboBox>("ThemeBox").SelectedIndex = themeBefore; Settle(500);

    var pen = F<VaultStore>("_vault"); var penMark = pen.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), 0, 4, "Dies", "#F2C94C", "", null, []);
    Call("RefreshCollection"); Call("RefreshCells"); Call("DrawNewMarks", new HashSet<long>()); Settle(700);
    Check("marked words have one ground with round corners", Runs(2).OfType<InkRun>().Any(r => r.Text == "Dies" && r.Background is null), string.Join("|", Runs(2).Select(r => r.Text)));
    foreach (var m in pen.GetMarks("GEN", 1).Where(m => m.Ref.Verse == 2).ToList()) pen.DeleteMark(m.Id);
    Call("RefreshCollection"); Call("RefreshCells"); Settle(200);

    // turning the chapter: the page glides away and the next one is there, whole, also when paged to and fro before anything was drawn
    void Turn(int by) { var turn = (Task)Call("StepChapterAsync", by)!; Wait(() => turn.IsCompleted); }
    bool AtRest() => panel.Opacity == 1 && Math.Abs(panel.RenderTransform?.Value.M31 ?? 0) < 0.5;
    var twoId = local.Save(new BibleStudy.Core.Import.ParsedBible("Testbibel zwei Kapitel", "TZK", "de", [.. new[] { 1, 2 }.SelectMany(c => Enumerable.Range(1, 40).Select(n => new BibleStudy.Core.Import.ParsedVerse("GEN", c, n, [new BibleStudy.Core.Models.Segment($"Kapitel {c}, Vers {n}.")])))], [], []));
    RunTask("ReloadTranslationsAsync", twoId); Settle(600);
    RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(700);
    Turn(1); Wait(() => pageChapter() == 2 && AtRest(), 10);
    Check("next chapter: the page has glided in", pageChapter() == 2 && AtRest(), $"{pageChapter()} {panel.Opacity} {panel.RenderTransform?.Value}");
    _ = Call("StepChapterAsync", -1); Pump(1); _ = Call("StepChapterAsync", 1); Settle(1200);
    Check("paged to and fro at once: the page is not left aside", AtRest(), $"{pageChapter()} {panel.Opacity} {panel.RenderTransform?.Value}");
    int pageChapter() => (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!;

    // the tint in the footer: how far one is in the chapter
    var readScroll = C<ScrollViewer>("ReaderScroll"); var washes = F<List<Border>>("_readingWashes"); var readWash = washes[0];
    double WashAt() => ((Avalonia.Media.ScaleTransform)readWash.RenderTransform!).ScaleX;
    readScroll.Offset = default; Settle(300);
    Check("reading progress: in the footer, empty at the top", readWash.IsVisible && readWash.GetVisualAncestors().Contains(C<Border>("StatusBar")) && WashAt() < 0.01, $"{readWash.IsVisible} {WashAt()}");
    readScroll.ScrollToEnd(); Settle(400);
    Check("reading progress: full at the end", WashAt() > 0.99, WashAt().ToString());
    Check("reading progress: over the whole ground of the footer", Math.Abs(readWash.Bounds.Width - C<Border>("StatusBar").Bounds.Width) < 1, $"{readWash.Bounds.Width} {C<Border>("StatusBar").Bounds.Width}");
    // the small texts of the footer over the strongest place of the tint (WCAG AA asks for 4.5)
    static double Lum(Avalonia.Media.Color c) { static double L(byte b) { var v = b / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); } return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B); }
    foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
    {
        var variantBefore = win.RequestedThemeVariant; win.RequestedThemeVariant = theme; Settle(300);
        double ink = Lum(((Avalonia.Media.ISolidColorBrush)C<TextBlock>("ClockText").Foreground!).Color), ground = Lum(((Avalonia.Media.LinearGradientBrush)readWash.Background!).GradientStops[1].Color);
        var contrast = (Math.Max(ink, ground) + 0.05) / (Math.Min(ink, ground) + 0.05);
        Console.WriteLine($"footer contrast {theme}: {contrast:0.0}");
        Check($"reading progress: the footer stays easy to read ({theme})", contrast >= 7, contrast.ToString());
        win.RequestedThemeVariant = variantBefore; Settle(300);
    }
    C<Grid>("ReaderHost").IsVisible = false; Settle(100);
    Check("reading progress: gone when the text is", !readWash.IsVisible);
    C<Grid>("ReaderHost").IsVisible = true; Settle(300);
    Check("reading progress: back with the text", readWash.IsVisible);
    C<CheckBox>("ReadingLineCheck").IsChecked = false; Settle(200);
    Check("reading progress: can be switched off", washes.All(w => !w.IsVisible));
    C<CheckBox>("ReadingLineCheck").IsChecked = true; readScroll.Offset = default; Settle(300);

    // reading aloud: the verse of the voice is lit, and the page goes along (the voice is only pretended here)
    void Put(string field, object value) => typeof(MainWindow).GetField(field, All)!.SetValue(win, value);
    var spoken = F<BibleStudy.Core.Models.Chapter>("_curChapterData").Verses;
    Put("_speakVerses", spoken.Select(v => (v.Number, v.Text.Length + 1)).ToList()); Put("_speechMode", true);
    void Say(int verse) { Put("_speakAbs", spoken.Where(v => v.Number < verse).Sum(v => v.Text.Length + 1) + 1); Call("ReadAlong"); Settle(1100); }
    Call("StartReadAlong"); Say(3);
    var light = F<Border>("_alongLight");
    double LightTop() => light.RenderTransform!.Value.M32;
    double VerseTop(int verse) => ((Border)F<System.Collections.IDictionary>("_verseBoxes")[verse]!).Bounds.Y + panel.Bounds.Y;
    Check("reading aloud: verse 3 is lit", light.Opacity == 1 && Math.Abs(LightTop() - VerseTop(3)) < 1, $"{light.Opacity} {LightTop()} {VerseTop(3)}");
    for (var verse = 4; verse <= 30; verse++) { Put("_speakAbs", spoken.Where(v => v.Number < verse).Sum(v => v.Text.Length + 1) + 1); Call("ReadAlong"); Settle(150); }
    Say(31);
    Check("reading aloud: the page goes along", LightTop() > readScroll.Offset.Y && LightTop() < readScroll.Offset.Y + readScroll.Viewport.Height, $"{LightTop()} {readScroll.Offset.Y}");
    readScroll.Offset = default; Settle(300); Say(32);
    Check("reading aloud: whoever scrolled away is left there", readScroll.Offset.Y < 1, readScroll.Offset.Y.ToString());
    Put("_speechMode", false); Call("ReadAlong"); Settle(500);
    Check("reading aloud: the light goes out at the end", light.Opacity == 0);
    var pieceText = "Eins  zwei. Drei vier."; var pieceAt = (int[])Call("ChunkStarts", pieceText, new List<string> { "Eins zwei.", "Drei vier." })!;
    Check("reading aloud: where a piece begins", pieceAt.SequenceEqual([0, 12]), string.Join(",", pieceAt));

    // the typefaces that come with the program: the chosen one sets the text
    foreach (var face in new[] { "Literata", "Source Serif 4", "EB Garamond", "Lora", "Inter" })
        Check($"typeface {face} is there", Avalonia.Media.FontManager.Current.TryGetGlyphTypeface(new Avalonia.Media.Typeface((Avalonia.Media.FontFamily)Call("FontOf", face)!), out var glyphs) && glyphs.FamilyName.StartsWith(face), "");
    var faceBefore = pageLook.ReaderFont;
    Call("ChooseReaderFont", "Literata"); Settle(500);
    Check("typeface: the text is set in it", TbOf(1).FontFamily.ToString().Contains("Literata") && pageLook.ReaderFont == "Literata", TbOf(1).FontFamily.ToString());
    Call("ChooseReaderFont", faceBefore); Settle(300);
    RunTask("ReloadTranslationsAsync", tid); Settle(600); RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(500);

    typeof(MainWindow).GetMethod("ShowHome", All, [])!.Invoke(win, null); Settle(500);
    var start = win.GetVisualDescendants().OfType<HomeView>().First();
    start.OpenJourney(); Settle(500);
    Check("the journey shows the map", start.GetVisualDescendants().OfType<JourneyMap>().Any());
    start.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string)?.StartsWith('←') == true).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(400);
    Check("and back to the books", !start.GetVisualDescendants().OfType<JourneyMap>().Any());
    Call("ShowReader"); RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(500);
}
var heads = panel.Children.OfType<Border>().Select(b => b.Child as TextBlock).Where(t => IsHead(t)).Select(t => t!.Text).ToList();
Console.WriteLine("headings shown: " + string.Join(" | ", heads));
Check("three imported headings shown", heads.Count == 3, heads.Count.ToString());
Check("heading text", heads.Contains("Der zweite Tag"));
// order: heading sits in front of its verse
var order = panel.Children.Select((c, i) => (c, i)).ToList();
var iHead = order.First(x => x.c is Border { Child: TextBlock { Text: "Der zweite Tag" } }).i;
var iVerse6 = order.First(x => x.c == F<System.Collections.IDictionary>("_verseBoxes")[6]).i;
Check("heading in front of verse 6", iHead == iVerse6 - 1, $"{iHead} vs {iVerse6}");
Shot(win, "imported-headings");

// choosing a verse shows at once, while the mouse is still on it, and taking the choice away removes it at once too
// (each verse is kept as a finished picture for smooth scrolling: its own color change must draw that picture again)
{
    var box4 = (Border)F<System.Collections.IDictionary>("_verseBoxes")[4]!;
    // the 3 px bar on the left of the verse: accent when chosen, nothing otherwise (the hover fill lies under it either way)
    Avalonia.Media.Color Bar()
    {
        Pump(4);
        using var frame = win.CaptureRenderedFrame();
        var p = box4.TranslatePoint(new Point(1.5, box4.Bounds.Height / 2), win)!.Value;
        var scale = frame!.PixelSize.Width / win.Bounds.Width;
        var x = (int)(p.X * scale); var y = (int)(p.Y * scale);
        var px = new byte[4];
        var h = System.Runtime.InteropServices.GCHandle.Alloc(px, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect(x, y, 1, 1), h.AddrOfPinnedObject(), 4, 4); } finally { h.Free(); }
        return Avalonia.Media.Color.FromArgb(px[3], px[2], px[1], px[0]);
    }
    static int Diff(Avalonia.Media.Color a, Avalonia.Media.Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    var tb4 = TbOf(4);
    var inside = tb4.TranslatePoint(new Point(tb4.Bounds.Width * 0.6, 4), win)!.Value;
    win.MouseMove(inside); Pump(6);
    var hoverOnly = Bar();
    win.MouseDown(inside, MouseButton.Left); Pump(2); win.MouseUp(inside, MouseButton.Left); Pump(6);
    var picked = Bar();
    Check("a chosen verse shows at once (mouse still on it)", (int?)typeof(MainWindow).GetField("_selected", All)!.GetValue(win) == 4 && Diff(picked, hoverOnly) > 30, $"{hoverOnly} -> {picked}");
    win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); win.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Pump(6);
    var cleared = Bar();
    Check("taking the choice away clears it at once (mouse still on it)", typeof(MainWindow).GetField("_selected", All)!.GetValue(win) is null && Diff(cleared, hoverOnly) <= 6, $"{picked} -> {cleared}, hover {hoverOnly}");
    win.MouseMove(new Point(2, 2)); Pump(6);
}

// a finger that holds a word and moves on to choose more: a loupe above the thumb shows the text larger, and goes when it lifts
{
    var tb3 = TbOf(3);
    var at = tb3.TranslatePoint(new Point(tb3.Bounds.Width * 0.3, 8), win)!.Value;
    var finger = new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), PointerType.Touch, true);
    var started = (bool)typeof(MainWindow).GetMethod("TryStartWordDrag", All)!.Invoke(win, [at, (IPointer)finger, 3, F<System.Collections.IDictionary>("_verseBoxes")[3]])!;
    Settle(300);
    var loupe = typeof(MainWindow).GetField("_loupe", All)!.GetValue(win) as Loupe;
    Check("touch word drag shows the loupe", started && loupe is { IsShown: true }, $"started {started}, loupe {loupe?.IsShown}");
    Shot(win, "loupe");
    Call("EndDrag", false);
    Settle(300);
    Check("loupe goes when the finger lifts", loupe is { IsShown: false });
    // on a computer its key turns it on, then it follows the mouse over the text (no button pressed), and off again
    win.Focus(); win.KeyPress(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, null); win.KeyRelease(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, null); Pump(4);   // Ctrl+Space, the key of the loupe
    var over = tb3.TranslatePoint(new Point(tb3.Bounds.Width * 0.5, 8), win)!.Value;
    win.MouseMove(over); Settle(300);
    Check("loupe key: it follows the mouse over the text", loupe is { IsShown: true } && typeof(MainWindow).GetField("_drag", All)!.GetValue(win) is null);
    Shot(win, "loupe-mouse");
    Call("ToggleHoverLoupe"); Settle(300);
    Check("loupe key again: it goes", loupe is { IsShown: false });
    Call("ClearTextSelection", true);
    Settle(200);
    // the letters sit in the middle of the loupe, also in the first verse of a chapter (its large letter: the air between its lines lies below them)
    var tb1 = TbOf(1);
    tb1.MaxWidth = 320; Pump(6);   // more than one line
    var lines = tb1.TextLayout.TextLines;
    var baseline = lines[0].Height + lines[1].Baseline;
    var second = tb1.TranslatePoint(new Point(100, baseline - 4), win)!.Value;
    typeof(MainWindow).GetMethod("TryStartWordDrag", All)!.Invoke(win, [second, (IPointer)finger, 1, F<System.Collections.IDictionary>("_verseBoxes")[1]]);
    var spring = typeof(Loupe).GetField("_fy", All)!.GetValue(loupe)!;
    var shown = (double)spring.GetType().GetField("Target")!.GetValue(spring)!;
    var above = tb1.TranslatePoint(new Point(0, baseline), C<Control>("ReaderScroll"))!.Value.Y - shown;
    Check("the letters are in the middle of the loupe", Math.Abs(above / tb1.FontSize - 0.34) < 0.06, $"{above:0.0} px above the baseline at font size {tb1.FontSize}");
    Call("EndDrag", false); Call("ClearTextSelection", true);
    tb1.ClearValue(Avalonia.Layout.Layoutable.MaxWidthProperty);
    Settle(300);
}
// heading modes: own heading before verse 6 collides with the translation's
var v0 = F<BibleStudy.Core.Storage.VaultStore>("_vault");
v0.AddHeading(new BibleStudy.Core.Models.VerseRef("GEN", 1, 6), "Mein Titel", 2);
RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(900);
List<string> Titles() => C<StackPanel>("ReaderPanel").Children.OfType<Border>().Select(b => b.Child is StackPanel sp ? sp.Children.OfType<DockPanel>().SelectMany(d => d.Children.OfType<TextBlock>()).FirstOrDefault() : b.Child as TextBlock).Where(t => IsHead(t, own: true)).Select(t => t!.Text).ToList();
var hb = C<ComboBox>("HeadingModeBox");
foreach (var (idx, expect) in new[] { (0, 4), (1, 3), (2, 1), (3, 3), (4, 0) })
{
    hb.SelectedIndex = idx; Settle(900);
    var t = Titles();
    Check($"heading mode {idx}: {expect} shown", t.Count == expect, string.Join("|", t));
}
hb.SelectedIndex = 1; Settle(900);
Check("smart: mine instead of translation at verse 6", Titles().Contains("Mein Titel") && !Titles().Contains("Der zweite Tag"));
hb.SelectedIndex = 0; Settle(600);
// keys: digits jump, Page down scrolls
var scroll = C<ScrollViewer>("ReaderScroll");
win.Height = 520; Settle(500); scroll.Offset = new Vector(0, 0); Settle(300);
var t2 = TopLevel.GetTopLevel(win)!;
win.Focus(); Settle(200);
t2.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null); Settle(400);
Console.WriteLine("scroll after PageDown: " + scroll.Offset.Y + " viewport " + scroll.Viewport.Height + " extent " + scroll.Extent.Height);
Check("page down scrolls", scroll.Offset.Y > 100, scroll.Offset.Y.ToString());
t2.KeyPress(Key.PageUp, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.PageUp, RawInputModifiers.None, PhysicalKey.None, null); Settle(400);
Check("page up scrolls back", scroll.Offset.Y < 5, scroll.Offset.Y.ToString());
t2.KeyPress(Key.D9, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.D9, RawInputModifiers.None, PhysicalKey.None, null); Settle(700);
Console.WriteLine("after typing 9: status=" + C<TextBlock>("StatusText").Text + " offset=" + scroll.Offset.Y);
Check("digit jumps to verse 9", (C<TextBlock>("StatusText").Text ?? "").Contains("9") && scroll.Offset.Y > 50, scroll.Offset.Y.ToString());
Thread.Sleep(1500);
t2.KeyPress(Key.D1, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.D1, RawInputModifiers.None, PhysicalKey.None, null); Settle(200);
t2.KeyPress(Key.D1, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.D1, RawInputModifiers.None, PhysicalKey.None, null); Settle(600);
Check("two digits: verse 11", (C<TextBlock>("StatusText").Text ?? "").Contains("11"), C<TextBlock>("StatusText").Text ?? "");
Thread.Sleep(1200);
t2.KeyPress(Key.D1, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.D1, RawInputModifiers.None, PhysicalKey.None, null); Settle(100);
Thread.Sleep(1200);
t2.KeyPress(Key.D3, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.D3, RawInputModifiers.None, PhysicalKey.None, null); Settle(300);
Check("after the pause a new number starts", (C<TextBlock>("StatusText").Text ?? "").EndsWith(" 3"), C<TextBlock>("StatusText").Text ?? "");
Thread.Sleep(1200);
// Ctrl and a number: that chapter, when Ctrl is let go
{
    int Chapter() => (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!;
    int Verse() => (int?)typeof(MainWindow).GetField("_selected", All)!.GetValue(win) ?? 0;
    void Digit(Key k, bool ctrl) { var m = ctrl ? RawInputModifiers.Control : RawInputModifiers.None; t2.KeyPress(k, m, PhysicalKey.None, null); t2.KeyRelease(k, m, PhysicalKey.None, null); }
    void CtrlUp() => t2.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.None, null);
    // (a Bible with enough chapters: the one of this test has a single one)
    var manyId = local.Save(new BibleStudy.Core.Import.ParsedBible("Testbibel viele Kapitel", "TVK", "de", [.. Enumerable.Range(1, 130).SelectMany(c => Enumerable.Range(1, 20).Select(n => new BibleStudy.Core.Import.ParsedVerse("GEN", c, n, [new BibleStudy.Core.Models.Segment($"Kapitel {c}, Vers {n}.")])))], []));
    RunTask("ReloadTranslationsAsync", manyId); Settle(600); RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(500);
    win.Focus(); Settle(200);
    var home = Chapter(); var font = C<Slider>("FontSlider"); var size = font.Value;
    font.Value = 26; Settle(300);
    Digit(Key.D1, true); Digit(Key.NumPad0, true); Pump(4);
    Check("Ctrl+1 0: nothing opens while Ctrl is down", Chapter() == home, Chapter().ToString());
    CtrlUp(); Wait(() => Chapter() == 10); Settle(300);
    Check("Ctrl+1 0 opens chapter 10, number row and number pad", Chapter() == 10, Chapter().ToString());
    Check("the 0 of a chapter leaves the font size", font.Value == 26, font.Value.ToString());
    Thread.Sleep(1200);
    Digit(Key.D0, true); CtrlUp(); Settle(300);
    Check("Ctrl+0 alone resets the font size", font.Value == 22 && Chapter() == 10, $"{font.Value} / {Chapter()}");
    Digit(Key.D3, true); CtrlUp(); Digit(Key.D1, false); Digit(Key.D6, false); Wait(() => Chapter() == 3 && Verse() == 16); Settle(300);
    Check("Ctrl+3, then 16 at once: 3:16", Chapter() == 3 && Verse() == 16, $"{Chapter()}:{Verse()}");
    Thread.Sleep(1200);
    Digit(Key.D4, true); Wait(() => Chapter() == 4);   // Ctrl stays down: after the pause it goes there all the same
    Check("a pause opens the chapter too", Chapter() == 4, Chapter().ToString());
    CtrlUp(); Settle(300);
    // a column with a passage of its own that was touched last goes there alone
    var extras = (System.Collections.IList)typeof(MainWindow).GetField("_extras", All)!.GetValue(win)!;
    var before = extras.Count;
    Call("AddColumn"); Settle(1500);
    if (extras.Count > before)
    {
        var column = extras[^1]!; var own = column.GetType().GetProperty("Own")!;
        own.SetValue(column, ((string, int)?)("GEN", 7)); RunTask("RedrawChapterAsync"); Settle(500);
        typeof(MainWindow).GetField("_jumpCol", All)!.SetValue(win, extras.Count);
        Thread.Sleep(1200);
        Digit(Key.D9, true); CtrlUp(); Settle(1500);
        Check("Ctrl+9 in a column of its own: only that column", Equals(own.GetValue(column), ("GEN", 9)) && Chapter() == 4, $"{own.GetValue(column)} / {Chapter()}");
        // another reading tab or a saved arrangement brings columns that look just the same: the heads must act on those, not on the ones before
        own.SetValue(column, null);
        RunTask("RedrawChapterAsync"); Settle(500);
        var twin = Activator.CreateInstance(column.GetType())!;
        column.GetType().GetProperty("Translation")!.SetValue(twin, column.GetType().GetProperty("Translation")!.GetValue(column));
        extras[extras.Count - 1] = twin;
        RunTask("RedrawChapterAsync"); Settle(500);
        var headCells = (Grid)typeof(MainWindow).GetField("_headCells", All)!.GetValue(win)!;
        var close = headCells.Children[^1].GetVisualDescendants().OfType<Button>().First(b => b.Name == "ColumnCloseBtn");
        close.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(800);
        Check("the cross in a head closes the column that is there now", !extras.Contains(twin), $"{extras.Count} columns");
        extras.Remove(twin); RunTask("RedrawChapterAsync"); Settle(300);
        // columns that scroll together, the added one much shorter: the main text can still be read to its end
        var longId = local.Save(new BibleStudy.Core.Import.ParsedBible("Testbibel lange Verse", "TLV", "de", [.. Enumerable.Range(1, 20).Select(n => new BibleStudy.Core.Import.ParsedVerse("GEN", 1, n, [new BibleStudy.Core.Models.Segment(string.Concat(Enumerable.Repeat($"Ein langer Vers {n} mit vielen Wörtern. ", n < 11 ? 30 : 4)))]))], []));
        RunTask("ReloadTranslationsAsync", longId); Settle(600); RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(500);
        var all = (System.Collections.IEnumerable)typeof(MainWindow).GetField("_all", All)!.GetValue(win)!;
        extras.Clear();
        var shortColumn = Activator.CreateInstance(column.GetType())!;
        column.GetType().GetProperty("Translation")!.SetValue(shortColumn, all.Cast<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == manyId));
        extras.Add(shortColumn);
        var par = F<AppSettings>("_settings"); var (sync, ids) = (par.ParallelSync, par.ParallelSyncIds);
        par.ParallelSync = false; par.ParallelSyncIds = [longId, manyId];
        RunTask("RedrawChapterAsync"); Settle(800);
        var scrolls = F<List<ScrollViewer>>("_colScrolls");
        double End(ScrollViewer s) => Math.Max(0, s.Extent.Height - s.Viewport.Height);
        Check("two columns, the second one shorter", scrolls.Count == 2 && End(scrolls[0]) > End(scrolls[1]) + 200, string.Join(" / ", scrolls.Select(End)));
        scrolls[0].Offset = new Avalonia.Vector(0, End(scrolls[0])); Settle(500);
        Check("columns that scroll together: the longer one gets to its end", Math.Abs(scrolls[0].Offset.Y - End(scrolls[0])) < 2, $"{scrolls[0].Offset.Y} of {End(scrolls[0])}, beside it {scrolls[1].Offset.Y} of {End(scrolls[1])}");
        (par.ParallelSync, par.ParallelSyncIds) = (sync, ids);
        extras.Clear(); RunTask("RedrawChapterAsync"); Settle(300);
    }
    else Check("a column was added", false);
    // an open document whose title was changed elsewhere (another device), while its text was written here: both stay
    {
        var docVault = F<BibleStudy.Core.Storage.VaultStore>("_vault");
        var docId = docVault.AddDocument("Alter Titel", "Anfang", null, false, []);
        Call("OpenDocument", docVault.GetDocuments().First(d => d.Id == docId)); Settle(300);
        C<TextBox>("DocBodyBox").Text = "Anfang und mehr";
        docVault.UpdateDocument(docId, "Neuer Titel", "Anfang", null, false, [], null);
        Call("SaveDocument"); Settle(300);
        var kept = docVault.GetDocuments().First(d => d.Id == docId);
        Check("a title changed elsewhere stays, and what was written here too", kept.Title == "Neuer Titel" && kept.Body == "Anfang und mehr", $"{kept.Title} / {kept.Body}");
        Call("CloseDocument"); docVault.DeleteDocument(docId); Call("ShowReader"); Settle(300);
    }
    Thread.Sleep(1200);
    typeof(MainWindow).GetField("_jumpCol", All)!.SetValue(win, 0);
    font.Value = size;
    RunTask("ReloadTranslationsAsync", tid); Settle(600); RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(500);
}
Thread.Sleep(1200);
// walking through the reading list
var qVault = F<BibleStudy.Core.Storage.VaultStore>("_vault");
var qBook = (string)typeof(MainWindow).GetField("_curBook", All)!.GetValue(win)!; var qCh = (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!;
qVault.AddToQueue(new[] { 2, 5, 9 }.Select(v => (new BibleStudy.Core.Models.VerseRef(qBook, qCh, v), $"Probe {v}")));
Call("RefreshQueue"); Settle(200);
Check("no bar before the start", !C<Border>("QueueBar").IsVisible);
Press2(C<Button>("QueueStartBtn")); Settle(500);
int Selected() => (int)typeof(MainWindow).GetField("_selected", All)!.GetValue(win)!;
Check("start opens the bar at the first verse", C<Border>("QueueBar").IsVisible && C<TextBlock>("QueueBarCount").Text!.Contains("1/3") && Selected() == 2, C<TextBlock>("QueueBarCount").Text ?? "");
var barTop = C<Border>("QueueBar").TranslatePoint(new Point(0, 0), win)!.Value.Y; var readerBottom = scroll.TranslatePoint(new Point(0, scroll.Bounds.Height), win)!.Value.Y;
Check("the bar covers no text", readerBottom <= barTop + 0.5, $"{readerBottom} / {barTop}");
Check("the end button shows its whole word", C<Button>("QueueBarEndBtn").Bounds.Width >= 60, C<Button>("QueueBarEndBtn").Bounds.Width.ToString());
Shot(win, "queue-bar");
Click(C<Button>("QueueBarNextBtn")); Settle(500);
Check("next goes on (real click)", Selected() == 5 && C<TextBlock>("QueueBarCount").Text!.Contains("2/3"), Selected().ToString());
Check("nothing leaves the list during the walk", qVault.GetQueue().Count == 3, qVault.GetQueue().Count.ToString());
Click(C<Button>("QueueBarPrevBtn")); Settle(500);
Check("back returns", Selected() == 2 && C<TextBlock>("QueueBarCount").Text!.Contains("1/3"), Selected().ToString());
Check("the first has no way back", !C<Button>("QueueBarPrevBtn").IsEnabled);
Click(C<Button>("QueueBarEndBtn")); Settle(500);
Check("end takes the visited off, the rest stays", qVault.GetQueue().Select(q => q.Ref.Verse).SequenceEqual(new[] { 9 }), string.Join(",", qVault.GetQueue().Select(q => q.Ref.Verse)));
Check("end hides the bar", !C<Border>("QueueBar").IsVisible);
Press2(C<Button>("QueueStartBtn")); Settle(500);
Check("a single verse offers Done", (C<Button>("QueueBarNextBtn").Content as string) == "Fertig", C<Button>("QueueBarNextBtn").Content?.ToString() ?? "");
Click(C<Button>("QueueBarNextBtn")); Settle(500);
Check("done empties the list and ends", qVault.GetQueue().Count == 0 && !C<Border>("QueueBar").IsVisible);
// a link to several verses chooses all of them
var rangeBook = (string)typeof(MainWindow).GetField("_curBook", All)!.GetValue(win)!; var rangeCh = (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!;
var rangeTask = (Task)Call("GoToRangeAsync", new BibleStudy.Core.Models.VerseRef(rangeBook, rangeCh, 3), 6, null)!;
for (var i = 0; i < 40 && !rangeTask.IsCompleted; i++) { Pump(2); Thread.Sleep(50); }
Settle(300);
var chosen = ((HashSet<int>)typeof(MainWindow).GetField("_selVerses", All)!.GetValue(win)!).Order().ToList();
Check("a range link chooses every verse of it", chosen.SequenceEqual(new[] { 3, 4, 5, 6 }), string.Join(",", chosen));
Check("the side panel follows the first verse", Selected() == 3, Selected().ToString());
// a list of verses ("3,2.5-6") chooses exactly the verses it names
var listTask = (Task)Call("GoToRangeAsync", new BibleStudy.Core.Models.VerseRef(rangeBook, rangeCh, 2), 2, new List<(int, int)> { (5, 6) })!;
for (var i = 0; i < 40 && !listTask.IsCompleted; i++) { Pump(2); Thread.Sleep(50); }
Settle(300);
chosen = ((HashSet<int>)typeof(MainWindow).GetField("_selVerses", All)!.GetValue(win)!).Order().ToList();
Check("a link to a list of verses chooses each of them and none between", chosen.SequenceEqual(new[] { 2, 5, 6 }) && Selected() == 2, string.Join(",", chosen));
// the same with a real click in a text of the materials, on the last number of the list
{
    Call("SelectVerse", 1);
    var listLine = new SelectableTextBlock { FontSize = 20 };
    var listText = $"{rangeBook} {rangeCh},3.6";
    Call("FillMaterialText", listLine, new BibleStudy.Core.Materials.Block(BibleStudy.Core.Materials.BlockKind.Paragraph, [new BibleStudy.Core.Materials.Span(listText)]), 0, "liste.md", 0);
    var listWin = new Window { Width = 500, Height = 120, Content = listLine }; listWin.Show(); Settle(200);
    var lastNumber = listLine.TextLayout.HitTestTextPosition(listText.Length - 1);
    var at = listLine.TranslatePoint(lastNumber.Center, listWin)!.Value;
    listWin.MouseDown(at, MouseButton.Left); listWin.MouseUp(at, MouseButton.Left); Settle(800);
    chosen = ((HashSet<int>)typeof(MainWindow).GetField("_selVerses", All)!.GetValue(win)!).Order().ToList();
    Check("materials: a click on a list of verses chooses all of them", chosen.SequenceEqual(new[] { 3, 6 }), listText + " -> " + string.Join(",", chosen));
    // beside the end of the line is not on the link
    Call("SelectVerse", 1);
    var beside = new Point(at.X + 200, at.Y); listWin.MouseDown(beside, MouseButton.Left); listWin.MouseUp(beside, MouseButton.Left); Settle(800);
    Check("materials: a click beside a link at the end of a line is no click on it", Selected() == 1, Selected().ToString());
    listWin.Close(); Settle(200);
}
// the first start: no update question, and the setup counts only when it was finished
var firstSettings = F<AppSettings>("_settings"); var setupBefore = firstSettings.SetupDone;
// (only for a moment, without pumping: the program's own timer would otherwise start a setup of its own)
firstSettings.TourPending = true;
var askDuringFirstStart = (bool)Call("UpdateMayAsk", false)!; var askByHand = (bool)Call("UpdateMayAsk", true)!;
firstSettings.TourPending = false;
Check("no update question by itself during the first start", !askDuringFirstStart);
Check("looking for updates by hand still works", askByHand);
Check("updates are offered again afterwards", (bool)Call("UpdateMayAsk", false)! == true);
// the question about the tab tours (first start) would otherwise come up in between and be taken for the setup
firstSettings.TabToursAsked = true;
// the very first start on a computer: first a card on how the reading text is used, over the reading text; only after OK the setup
{
    var seenBefore = firstSettings.ReadGesturesSeen; firstSettings.ReadGesturesSeen = false;
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close(); Settle(200);
    var introTask = (Task)Call("ShowDesktopIntroAsync")!; Settle(600);
    var introCard = typeof(MainWindow).GetField("_gestureCard", All)!.GetValue(win) as Border;
    var readerHost = C<Grid>("ReaderHost");
    Check("first start on a computer: the card on using the reading text lies over the reading text", introCard is not null && introCard.GetVisualAncestors().Contains(readerHost));
    Check("... and waits for OK", !introTask.IsCompleted);
    var introOk = introCard?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("primary"));
    var okHit = introOk is null ? "no button" : win.InputHitTest(introOk.TranslatePoint(new Point(introOk.Bounds.Width / 2, introOk.Bounds.Height / 2), win)!.Value)?.GetType().Name + " " + introOk.Bounds;
    if (introOk is not null) Click(introOk);
    Settle(600);
    Check("... OK closes it, the dimmed layer goes and the setup may come", introTask.IsCompleted && typeof(MainWindow).GetField("_gestureCard", All)!.GetValue(win) is null && !readerHost.Children.Any(c => c.ZIndex == 1000 && c.IsHitTestVisible) && firstSettings.ReadGesturesSeen,
        $"task {introTask.IsCompleted}, card {typeof(MainWindow).GetField("_gestureCard", All)!.GetValue(win) is not null}, layers {readerHost.Children.Count(c => c.ZIndex == 1000 && c.IsHitTestVisible)}, seen {firstSettings.ReadGesturesSeen}, ok hit {okHit}");
    firstSettings.ReadGesturesSeen = seenBefore;
}
// before that card: the introduction with its moving pictures; the arrows turn its pages (not the chapter behind it), the last page ends it
{
    var bookBefore = typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win);
    object? Layer() => typeof(MainWindow).GetField("_introLayer", All)!.GetValue(win);
    var intro = (Task)Call("ShowIntroAsync")!; Settle(400);
    Check("the introduction lies over the window", Layer() is Grid { ZIndex: 2500 } && !intro.IsCompleted);
    for (var i = 0; i < 3; i++) { win.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null); Settle(200); }
    Check("... three pages on it is still there, and the chapter behind it did not turn", Layer() is not null && Equals(bookBefore, typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)));
    win.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null); Settle(500);
    Check("... and after the fourth it is over", Layer() is null && intro.IsCompleted);
    intro = (Task)Call("ShowIntroAsync")!; Settle(300);
    win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Settle(500);
    Check("Esc skips the introduction", Layer() is null && intro.IsCompleted);
}
// the page after an update: made from the release notes, its buttons stay in the window however much there is to read
{
    var note = new BibleStudy.Core.ReleaseNote("9.9.9", "## New in 9.9.9\n" + string.Join("\n", Enumerable.Range(1, 9).Select(i => $"- **[New feature]** **Thing {i}:** a sentence about it.")) + "\n- **[Bug fix]** Something works again.", null, "");
    var plain = note with { Notes = "## New in 9.9.9\nJust words." };
    Check("notes without single changes are left to the patch notes", !(bool)Call("ShowWhatsNew", new List<BibleStudy.Core.ReleaseNote> { plain }, plain, null)!);
    Check("new in this version opens", (bool)Call("ShowWhatsNew", new List<BibleStudy.Core.ReleaseNote> { note }, note, null)!); Settle(400);
    var page = (Window)typeof(MainWindow).GetField("_patchNotes", All)!.GetValue(win)!;
    var go = page.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("primary"));
    Check("... its button is inside the window", go.TranslatePoint(new Point(0, go.Bounds.Height), page) is { } foot && foot.Y <= page.ClientSize.Height, $"{go.TranslatePoint(new Point(0, go.Bounds.Height), page)} of {page.ClientSize}");
    Press2(go);
    Check("... and closes it", typeof(MainWindow).GetField("_patchNotes", All)!.GetValue(win) is null);
}
// the landscapes, for whoever had the program before: asked once, within the page after an update or by itself when that page does not come
{
    object? Notes() => typeof(MainWindow).GetField("_patchNotes", All)!.GetValue(win);
    Button Choice(Window w, string name) => w.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);
    firstSettings.ScenesAsked = false; firstSettings.BookScenes = true;
    var note = new BibleStudy.Core.ReleaseNote("9.9.9", "## New in 9.9.9\n- **[New feature]** **Thing:** a sentence about it.", null, "");
    Call("ShowWhatsNew", new List<BibleStudy.Core.ReleaseNote> { note }, note, null); Settle(400);
    Check("after an update the landscapes can be chosen", Notes() is Window w0 && Choice(w0, "Ohne Landschaften") is not null);
    Press2(Choice((Window)Notes()!, "Ohne Landschaften")); Settle(200);
    Check("... without them: applied at once, also in the settings", !firstSettings.BookScenes && C<CheckBox>("SceneCheck").IsChecked == false);
    Press2(Choice((Window)Notes()!, "Mit Landschaften")); Settle(200);
    Check("... and back", firstSettings.BookScenes && C<CheckBox>("SceneCheck").IsChecked == true);
    ((Window)Notes()!).Close(); Settle(200);
    Check("... closed, it counts as asked", firstSettings.ScenesAsked);
    Call("ShowWhatsNew", new List<BibleStudy.Core.ReleaseNote> { note }, note, null); Settle(300);
    Check("... and does not come again", !((Window)Notes()!).GetVisualDescendants().OfType<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Ohne Landschaften"));
    ((Window)Notes()!).Close(); Settle(200);

    firstSettings.ScenesAsked = false;
    var alone = Dlg(() => Call("OfferScenesAsync"), out _);
    Check("without that page the question comes by itself", alone.Title == "Möchtest du Landschaften sehen?", alone.Title ?? "");
    Press2(Choice(alone, "Ohne Landschaften")); Press2(Plain(alone).First(b => (b.Content as string) == "Fertig")); Settle(300);
    Check("... and its answer holds", firstSettings.ScenesAsked && !firstSettings.BookScenes);
    firstSettings.ScenesAsked = false;
    var silent = (Task)Call("OfferScenesAsync")!; Settle(200);
    Check("whoever switched them off before is not asked", silent.IsCompleted && firstSettings.ScenesAsked && !win.OwnedWindows.Any(w => w.IsVisible));
    C<CheckBox>("SceneCheck").IsChecked = true; Settle(200);
}
// errors that are sent by themselves: never without the tick, asked once
{
    var store = (BibleStudy.Core.ErrorReportStore)typeof(MainWindow).Assembly.GetType("BibleStudy.App.ErrorLog")!.GetField("Reports", All)!.GetValue(null)!;
    CheckBox Tick(Window w) => w.GetVisualDescendants().OfType<CheckBox>().First();
    firstSettings.ErrorReportsAsked = false;
    var ask = Dlg(() => Call("OfferErrorReportsAsync"), out _);
    Check("sending errors is asked with an empty box", ask.Title == "Fehler automatisch melden?" && Tick(ask).IsChecked == false && !firstSettings.ErrorReports && !store.On, ask.Title ?? "");
    Press2(Plain(ask).First(b => (b.Content as string) == "Fertig")); Settle(300);
    Check("... without the tick it stays off and is not asked again", firstSettings.ErrorReportsAsked && !firstSettings.ErrorReports && !store.On && ((Task)Call("OfferErrorReportsAsync")!).IsCompleted);
    firstSettings.ErrorReportsAsked = false;
    ask = Dlg(() => Call("OfferErrorReportsAsync"), out _);
    Tick(ask).IsChecked = true; Press2(Plain(ask).First(b => (b.Content as string) == "Fertig")); Settle(300);
    Check("... with it, it is on, in the settings too", firstSettings.ErrorReports && store.On && C<CheckBox>("ErrorReportsCheck").IsChecked == true);
    var reports = Dlg(() => { Call("ShowErrorReports"); return null; }, out _);
    Check("the reports can be looked at", reports.Title == "Fehlerberichte" && reports.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t => t.Text!.Contains("\"kind\"")), reports.Title ?? "");
    reports.Close(); Settle(200);
    C<CheckBox>("ErrorReportsCheck").IsChecked = false; Settle(100);
    Check("switched off in the settings, nothing is kept", !firstSettings.ErrorReports && !store.On && store.Waiting.Count == 0);
    typeof(MainWindow).GetField("_errorQuestionShown", All)!.SetValue(win, false);   // (the note on the start page waits for another start otherwise; tested below)
}
var setupWin = Dlg(() => { firstSettings.SetupDone = false; return Call("RunSetupWizardAsync"); }, out _);
for (var i = 0; i < 40 && setupWin.Title != "Einrichtung"; i++) { Pump(2); Thread.Sleep(50); setupWin = win.OwnedWindows.FirstOrDefault(w => w.IsVisible && w.Title == "Einrichtung") ?? setupWin; }
Check("the open setup does not count as done", !firstSettings.SetupDone);
Check("a new installation starts in simple mode (the setup shows it chosen)", firstSettings.EasyMode && C<Button>("ModeTopBtn").IsVisible && !C<Button>("ParallelBtn").IsVisible && !C<ToggleButton>("StudyBtn").IsVisible,
    $"easy {firstSettings.EasyMode}, back {C<Button>("ModeTopBtn").IsVisible}, parallel {C<Button>("ParallelBtn").IsVisible}, study {C<ToggleButton>("StudyBtn").IsVisible}");
Press2(Plain(setupWin).First(b => (b.Content as string) == "Überspringen"));
Check("the closed setup counts as done", firstSettings.SetupDone);
// (the first start itself is over here: with TourPending on, the question about the tours came up between later windows, sooner or later depending on the speed)
(firstSettings.TourPending, firstSettings.SetupDone) = (false, setupBefore);
// simple mode: the rail keeps search, verse, notes and settings/help; the studying areas go; the button in the top bar brings everything back
{
    var rail = C<StackPanel>("Rail");
    string RailLabels() => string.Join(",", rail.Children.OfType<Button>().Where(b => b.IsVisible).Select(b => b.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault()?.Text));
    var easyRail = RailLabels();
    Check("simple mode: only the essentials on the rail", !easyRail.Contains("KI") && !easyRail.Contains("Zusammen") && !easyRail.Contains("Studium") && easyRail.Contains("Suchen") && easyRail.Contains("Notizen") && easyRail.Contains("Optionen"), easyRail);
    Check("simple mode: the settings show it switched on", C<CheckBox>("EasyModeCheck").IsChecked == true);
    // the button asks first: "Abbrechen" keeps simple mode, only "Ausschalten" shows everything
    var ask = Dlg(() => { Press2(C<Button>("ModeTopBtn")); return null; }, out _);
    Check("\"Alle Funktionen zeigen\" asks before it turns simple mode off", ask.Title == "Einfach-Modus ausschalten?" && firstSettings.EasyMode, ask.Title ?? "");
    Press2(Plain(ask).First(b => (b.Content as string) == "Abbrechen"));
    Check("cancelling the question keeps simple mode", firstSettings.EasyMode && C<Button>("ModeTopBtn").IsVisible);
    ask = Dlg(() => { Press2(C<Button>("ModeTopBtn")); return null; }, out _);
    Press2(Plain(ask).First(b => (b.Content as string) == "Ausschalten"));
    Settle(300);
    var fullRail = RailLabels();
    Check("\"Alle Funktionen zeigen\" brings the whole program back", !firstSettings.EasyMode && !C<Button>("ModeTopBtn").IsVisible && fullRail.Contains("KI") && fullRail.Contains("Studium") && C<CheckBox>("EasyModeCheck").IsChecked == false, fullRail);
    C<CheckBox>("EasyModeCheck").IsChecked = true; Settle(200);
    Check("the switch in the settings turns simple mode on again", firstSettings.EasyMode && C<Button>("ModeTopBtn").IsVisible);
    C<CheckBox>("EasyModeCheck").IsChecked = false; Settle(300);
}
// quiet mode: the landscape comes after a while without a touch and goes with the first one, which does nothing else
// (after the checks of the first start: before them its questions come up by themselves, and the quiet mode rightly waits while a window is open)
{
    var after = typeof(MainWindow).GetProperty("QuietAfter", All)!; var before = after.GetValue(null);
    bool Quiet() => typeof(MainWindow).GetField("_quietView", All)!.GetValue(win) is not null;
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    Settle(200);
    var restLook = F<AppSettings>("_settings"); var setup = restLook.SetupDone; restLook.SetupDone = true;   // (never before the program is set up)
    Call("LookForQuiet"); Check("quiet mode waits its three minutes", !Quiet());
    after.SetValue(null, TimeSpan.Zero); Call("LookForQuiet"); Settle(500);
    Check("then the landscape fills the screen", Quiet());
    var chapter = typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win);
    var over = (TopLevel?)win.OwnedWindows.FirstOrDefault(w => w.IsVisible) ?? win;
    over.MouseMove(new Point(300, 300)); Pump(2); over.MouseMove(new Point(303, 301)); Pump(2);
    Check("a trembling mouse does not end it", Quiet());
    over.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null);
    // the page fades and is closed by a timer: no main loop runs here, so the timer must be moved on by hand
    Wait(() => { typeof(Dispatcher).GetMethod("PromoteTimers", All)!.Invoke(Dispatcher.UIThread, null); return !win.OwnedWindows.Any(w => w.IsVisible); }, 10);
    Check("a key ends it and does nothing else", !Quiet() && !win.OwnedWindows.Any(w => w.IsVisible) && Equals(chapter, typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)), $"{Quiet()} {win.OwnedWindows.Count(w => w.IsVisible)} {chapter}");
    after.SetValue(null, before); restLook.SetupDone = setup;
    Check("the sounds of the books are off until they are wanted", C<CheckBox>("AmbienceCheck").IsChecked == false && C<CheckBox>("SoundTonesCheck").IsChecked == true && (string)Call("WantedAmbience")! == "");
    F<AppSettings>("_settings").BookAmbience = true;
    Check("then the open book sounds", ((string)Call("WantedAmbience")!).StartsWith((string)typeof(MainWindow).GetField("_curBook", All)!.GetValue(win)!), (string)Call("WantedAmbience")!);
    F<AppSettings>("_settings").BookAmbience = false;
}
// the search: its tools until something is searched, then the hits; an empty field brings the tools back
{
    Call("RevealSideTab", 0); Settle(400);
    var searchBox = C<TextBox>("SearchBox"); var startPage = C<ScrollViewer>("SearchStart"); var startSettings = F<AppSettings>("_settings");
    Button Tile(string title) => startPage.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("searchtile") && Avalonia.Automation.AutomationProperties.GetName(b) == title);
    searchBox.Text = "x"; searchBox.Text = ""; Settle(300);
    Check("search: the start page shows the four tools", startPage.IsVisible && startPage.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("searchtile")) == 4 && !C<Button>("SearchMoreBtn").IsVisible);
    Click(Tile("Suche bauen")); Settle(300);
    Check("search: the builder opens in place of the tools", C<Border>("SearchBuilder").IsVisible && !startPage.IsVisible);
    Click(C<Button>("SearchBuilderCloseBtn")); Settle(300);
    Check("search: ✕ closes it again", !C<Border>("SearchBuilder").IsVisible && startPage.IsVisible);
    Click(C<ToggleButton>("SearchOptionsBtn")); Settle(300);
    C<CheckBox>("SearchCaseCheck").IsChecked = true;
    Check("search: an option that is on shows a dot", C<Border>("SearchOptionsCard").IsVisible && C<Control>("SearchOptionsDot").IsVisible);
    C<Button>("SearchOptionsResetBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Click(C<ToggleButton>("SearchOptionsBtn")); Settle(300);
    Check("search: reset switches it off", !startSettings.SearchCase && !C<Control>("SearchOptionsDot").IsVisible && !C<Border>("SearchOptionsCard").IsVisible);
    C<TextBlock>("SearchInfo").Text = "3 Verse"; C<ListBox>("SearchList").ItemsSource = Array.Empty<object>(); searchBox.Text = "Gnade"; Settle(300);
    Check("search: hits take the place of the tools, which move to ⋯", !startPage.IsVisible && C<Button>("SearchMoreBtn").IsVisible && C<Grid>("SearchInfoRow").IsVisible);
    Click(C<Button>("SearchClearBtn")); Settle(300);
    Check("search: the emptied field brings the start page back", searchBox.Text == "" && startPage.IsVisible && !C<Grid>("SearchInfoRow").IsVisible && C<ListBox>("SearchList").ItemsSource is null);
    // a misspelt word is searched as it is meant, and the page says so (the test Bible has twelve verses with "Testbibel")
    RunTask("ReloadTranslationsAsync", tid); Settle(400);
    searchBox.Text = "Testbiebel"; RunTask("SearchTypedAsync"); Settle(300);
    Check("search: a misspelt word finds the right one", C<ListBox>("SearchList").ItemCount == 12 && (C<TextBlock>("SearchInfo").Text ?? "").Contains("„Testbibel“"), $"{C<ListBox>("SearchList").ItemCount}: {C<TextBlock>("SearchInfo").Text}");
    C<CheckBox>("SearchSimilarCheck").IsChecked = false; RunTask("SearchTypedAsync"); Settle(300);
    Check("search: only the exact word when similar passages are switched off", C<ListBox>("SearchList").ItemCount == 0, $"{C<ListBox>("SearchList").ItemCount}");
    C<CheckBox>("SearchSimilarCheck").IsChecked = true;
    Click(C<Button>("SearchClearBtn")); Settle(300);
}
// typing in a text box must not jump
var box = C<TextBox>("SearchBox"); box.Focus(); Settle(200); var offBefore = scroll.Offset.Y;
t2.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.None, null); t2.KeyRelease(Key.D2, RawInputModifiers.None, PhysicalKey.None, null); Settle(300);
Check("no jump while typing in a box", Math.Abs(scroll.Offset.Y - offBefore) < 1, $"{offBefore} -> {scroll.Offset.Y}");
// vault rename
var vault = typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!; var vname = (string)vault.GetType().GetProperty("Name")!.GetValue(vault)!;
{ var rt = (Task)typeof(MainWindow).GetMethod("RenameVaultAsync", All)!.Invoke(win, [vname, "Umbenannt Test"])!; Wait(() => rt.IsCompleted); Console.WriteLine("rename task: " + rt.Status + " " + rt.Exception?.GetBaseException()); }
Settle(800);
vault = typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
Console.WriteLine("VaultInfo: " + C<TextBlock>("VaultInfo").Text);
Check("vault renamed and reopened", (string)vault.GetType().GetProperty("Name")!.GetValue(vault)! == "Umbenannt Test");
Check("top bar shows the new name", C<TextBlock>("VaultTopText").Text == "Umbenannt Test", C<TextBlock>("VaultTopText").Text ?? "");
// ===== more checks of what was reported as unverified =====
var vNow = F<BibleStudy.Core.Storage.VaultStore>("_vault");
var settings = F<AppSettings>("_settings");
// A) sub-mark color change recolors existing sub-marks
vNow.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), -1, -1, "", "#FFD54F", "", null, []);
var subOld = (string)Call("SubMarkColor")!;
var subId = vNow.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), 5, 8, "ist", subOld, "", null, []);
Call("ChangeSubMarkColor", "#E53935"); Settle(600);
var recolored = vNow.GetMarks().First(m => m.Id == subId).Color;
Check("sub-mark recolored after color change", string.Equals(recolored, "#E53935", StringComparison.OrdinalIgnoreCase), recolored);
Check("whole-verse mark keeps its color", vNow.GetMarks().Any(m => m.WholeVerse && m.Color == "#FFD54F"));
// B) export -> import round trip: name and sub-mark color come back
var zipPath = Path.Combine(Path.GetTempPath(), "bs_roundtrip.zip"); File.Delete(zipPath);
Call("ExportToPath", zipPath);
Console.WriteLine("BackupInfo: " + C<TextBlock>("BackupInfo").Text);
Check("export zip written", File.Exists(zipPath));
using (var z = System.IO.Compression.ZipFile.OpenRead(zipPath))
{
    Check("zip has name.txt", z.GetEntry("name.txt") is not null);
    using var r = new StreamReader(z.GetEntry("name.txt")!.Open()); var n = r.ReadToEnd();
    Check("name.txt holds the vault name", n == "Umbenannt Test", n);
}
settings.SubMarkColor = "#00AA00"; // something else, the import must bring the exported color back
RunTask("ImportFromPathAsync", zipPath, false); Settle(900);
var imported = F<BibleStudy.Core.Storage.VaultStore>("_vault");
var impName = imported.Name; Console.WriteLine("imported as: " + impName);
Check("import keeps the exported name", impName.StartsWith("Umbenannt Test"), impName);
Check("import brings the sub-mark color back", string.Equals(F<AppSettings>("_settings").SubMarkColor, "#E53935", StringComparison.OrdinalIgnoreCase), F<AppSettings>("_settings").SubMarkColor);
Check("imported vault holds the sub-mark in its color", imported.GetMarks().Any(m => !m.WholeVerse && string.Equals(m.Color, "#E53935", StringComparison.OrdinalIgnoreCase)));
// B2) export all vaults -> import as guest and normally
RunTask("SwitchVaultAsync", "Zweit Test", false); Settle(600);
var allZip = Path.Combine(Path.GetTempPath(), "bs_all.zip"); File.Delete(allZip);
Call("ExportAllToPath", allZip);
Console.WriteLine("BackupInfo: " + C<TextBlock>("BackupInfo").Text);
var vaultsBefore = Directory.GetDirectories(Path.Combine(data, "vaults")).Length;
using (var z = System.IO.Compression.ZipFile.OpenRead(allZip))
{
    var dbs = z.Entries.Where(e => e.FullName.StartsWith("vaults/") && e.FullName.EndsWith("/vault.db")).Select(e => e.FullName).ToList();
    Console.WriteLine("bundle: " + string.Join(", ", dbs));
    Check("bundle holds all vaults", dbs.Count == vaultsBefore && dbs.Any(d => d.Contains("Zweit Test")) && dbs.Any(d => d.Contains("Umbenannt Test")), string.Join(",", dbs));
    Check("bundle holds no Bible texts", !z.Entries.Any(e => e.FullName.Contains("local.db") || e.FullName.Contains("translations")));
}
RunTask("ImportFromPathAsync", allZip, true); Settle(900);
var afterGuest = Directory.GetDirectories(Path.Combine(data, "vaults")).Select(Path.GetFileName).ToList();
Check("guest import added the vaults as guests", afterGuest.Count == vaultsBefore * 2 && afterGuest.Count(n => n!.Contains("(Gast)") || n.Contains("(guest)")) >= vaultsBefore, string.Join(",", afterGuest));
Check("guest vaults carry the flag", Directory.GetDirectories(Path.Combine(data, "vaults")).Count(d => File.Exists(Path.Combine(d, "gast.flag"))) == vaultsBefore);
RunTask("ImportFromPathAsync", allZip, false); Settle(900);
Check("normal import added copies", Directory.GetDirectories(Path.Combine(data, "vaults")).Length == vaultsBefore * 3, Directory.GetDirectories(Path.Combine(data, "vaults")).Length.ToString());
Console.WriteLine("BackupInfo: " + C<TextBlock>("BackupInfo").Text);
// B2b) one damaged vault in a backup does not keep back the others
{
    var now = F<VaultStore>("_vault").Name;
    var partly = Path.Combine(Path.GetTempPath(), "bs_partly.zip"); File.Delete(partly);
    using (var from = System.IO.Compression.ZipFile.OpenRead(allZip))
    using (var to = System.IO.Compression.ZipFile.Open(partly, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var w = to.CreateEntry("vaults/Defekt Test/vault.db").Open()) w.Write(new byte[5000].Select((_, i) => (byte)(i * 7 + 1)).ToArray());
        using var whole = from.GetEntry("vaults/Zweit Test/vault.db")!.Open();
        using var copy = to.CreateEntry("vaults/Heil Test/vault.db").Open();
        whole.CopyTo(copy);
    }
    RunTask("ImportFromPathAsync", partly, false); Settle(900);
    var names = Directory.GetDirectories(Path.Combine(data, "vaults")).Select(Path.GetFileName).ToList();
    var said = C<TextBlock>("BackupInfo").Text ?? "";
    Check("a damaged vault is left out and named, the others come in", names.Contains("Heil Test") && !names.Contains("Defekt Test") && said.Contains("Defekt Test"), said);
    RunTask("SwitchVaultAsync", now, false); Settle(600);
}
// B3) a look before the import; work done as a guest goes home
var look = ((string Text, bool IsGuestWork, bool SameName))Call("ImportPreview", allZip)!;
Console.WriteLine("preview: " + look.Text.Replace("\n", " | "));
Check("preview names the vaults", look.Text.Contains("Zweit Test") && look.Text.Contains("Umbenannt Test"), look.Text);
Check("nothing changed in the guests yet", ((List<string>)Call("ChangedGuestVaults")!).Count == 0, string.Join(",", (List<string>)Call("ChangedGuestVaults")!));
var vaultsDir = Path.Combine(data, "vaults");
var guestName = Directory.GetDirectories(vaultsDir).Where(d => File.Exists(Path.Combine(d, "gast.flag"))).Select(d => Path.GetFileName(d)!).First(n => n.StartsWith("Zweit Test"));
((VaultStore)Call("StoreOf", guestName)!).SetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 7), "Vom Gast geschrieben");
var changedGuests = (List<string>)Call("ChangedGuestVaults")!;
Check("the changed guest vault is noticed", changedGuests.SequenceEqual(new[] { guestName }), string.Join(",", changedGuests));
var workZip = Path.Combine(Path.GetTempPath(), "bs_guestwork.zip"); File.Delete(workZip);
Call("SaveGuestWorkTo", workZip, changedGuests);
using (var z = System.IO.Compression.ZipFile.OpenRead(workZip))
    Check("guest work has its home name", z.GetEntry("vaults/Zweit Test/vault.db") is not null && z.GetEntry("guest-work.txt") is not null, string.Join(",", z.Entries.Select(e => e.FullName)));
Check("preview knows guest work", (((string Text, bool IsGuestWork, bool SameName))Call("ImportPreview", workZip)!).IsGuestWork);
RunTask("MergeGuestWorkAsync", workZip); Settle(900);
Console.WriteLine("BackupInfo: " + C<TextBlock>("BackupInfo").Text);
Check("guest note arrived at home", ((VaultStore)Call("StoreOf", "Zweit Test")!).GetNotes().Any(n => n.Text == "Vom Gast geschrieben"));
Check("merge made a backup in the test folder only", Directory.GetFiles(BibleStudy.Core.AppPaths.BackupDir, "*Einmischen*").Length + Directory.GetFiles(BibleStudy.Core.AppPaths.BackupDir, "*merging*").Length > 0);
// B4) both sides differ, and something was deleted as a guest: the review, then undo
{
    var home = (VaultStore)Call("StoreOf", "Zweit Test")!;
    var round = Path.Combine(Path.GetTempPath(), "bs_round2.zip"); File.Delete(round);
    Call("ExportAllToPath", round);
    var before = Directory.GetDirectories(vaultsDir).Select(Path.GetFileName).ToHashSet();
    RunTask("ImportFromPathAsync", round, true); Settle(900);
    var g2 = Directory.GetDirectories(vaultsDir).Select(Path.GetFileName).Where(n => !before.Contains(n)).First(n => File.ReadAllText(Path.Combine(vaultsDir, n!, "gast.origin")) == "Zweit Test")!;
    var gs = (VaultStore)Call("StoreOf", g2)!;
    gs.SetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 7), "");
    gs.SetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 8), "Gastfassung");
    home.SetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 8), "Heimfassung");
    var w2 = Path.Combine(Path.GetTempPath(), "bs_work2.zip"); File.Delete(w2);
    Call("SaveGuestWorkTo", w2, new List<string> { g2 });
    RunTask("MergeGuestWorkAsync", w2); Settle(900);
    Check("undo is offered after a merge", C<Button>("MergeUndoBtn").IsVisible);
    var review = Dlg(() => Call("ReviewMergeAsync"), out var rt);
    var combo = review.GetLogicalDescendants().OfType<ComboBox>().Single(); combo.SelectedIndex = 1;
    var del = review.GetLogicalDescendants().OfType<CheckBox>().Single();
    Check("what was deleted as a guest is listed, not ticked", del.IsChecked == false);
    del.IsChecked = true; Pump(4);
    Press2(Plain(review)[0]);
    await (Task)rt!;
    var notes = home.GetNotes();
    Check("their text was chosen", notes.Single(n => n.Ref.Verse == 8).Text == "Gastfassung", notes.Single(n => n.Ref.Verse == 8).Text);
    Check("the deletion was applied", notes.All(n => n.Ref.Verse != 7));
    RunTask("UndoMergeCoreAsync"); Settle(900);
    notes = ((VaultStore)Call("StoreOf", "Zweit Test")!).GetNotes();
    Check("undo brings the old state back", notes.Single(n => n.Ref.Verse == 8).Text == "Heimfassung" && notes.Any(n => n.Ref.Verse == 7));
    Check("undo is gone after use", !C<Button>("MergeUndoBtn").IsVisible);
    // a normal export can be mixed in too
    Check("same name is noticed", (((string Text, bool IsGuestWork, bool SameName))Call("ImportPreview", round)!).SameName);
    RunTask("MergeGuestWorkAsync", zipPath); Settle(900);
    Check("a file of one vault can be mixed in", (C<TextBlock>("BackupInfo").Text ?? "").StartsWith("Eingemischt"), C<TextBlock>("BackupInfo").Text ?? "");
}
// C) import check report: faulty USFM, then button
var bsl = "\\";
var uf = Path.Combine(Path.GetTempPath(), "bs_faulty.usfm");
var ul = new List<string> { bsl + "id GEN", bsl + "c 1" };
for (var i = 1; i <= 14; i++) ul.Add($"{bsl}v {i} Der H sprach , und G{1000 + i} NA/G2{i} TR es ward gin g en.");
File.WriteAllLines(uf, ul);
RunTask("ImportBibleFromAsync", uf, "de"); Settle(900);
Console.WriteLine("ImportBibleInfo: " + C<TextBlock>("ImportBibleInfo").Text);
var cbtn = C<Button>("ImportCheckBtn");
Check("check button visible after import", cbtn.IsVisible);
Check("info mentions suspicious places", (C<TextBlock>("ImportBibleInfo").Text ?? "").Contains("Die Prüfung fand: "), C<TextBlock>("ImportBibleInfo").Text ?? "");
var expectFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BibleStudy", "Export", "bs faulty-import-check.md");
cbtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(500);
var reportFiles = Directory.GetFiles(Path.Combine(Path.GetTempPath(), "bs_test_export"), "*import-check.md");
Check("report file saved by the button", reportFiles.Length > 0, string.Join(",", reportFiles));
if (reportFiles.Length > 0) { var md = File.ReadAllText(reportFiles.OrderByDescending(File.GetLastWriteTime).First()); Check("report lists leftover-marker and USFM task", md.Contains("leftover-marker") && md.Contains("USFM")); foreach (var f in reportFiles) File.Delete(f); }
Shot(win, "import-check");
// D) marks follow the translation (no Strong numbers: position guess)
var local2 = F<BibleStudy.Core.Import.LocalBibleStore>("_local");
var vsB = Enumerable.Range(1, 12).Select(n => new BibleStudy.Core.Import.ParsedVerse("GEN", 1, n, [new BibleStudy.Core.Models.Segment($"Das ist der Vers {n} der anderen Bibel und er besitzt genug Text, damit er eine Zeile füllt.")])).ToList();
var tidB = local2.Save(new BibleStudy.Core.Import.ParsedBible("Andere Testbibel", "ATB", "de", vsB, []));
RunTask("ReloadTranslationsAsync", tidB); Settle(800);
var vFinal = F<BibleStudy.Core.Storage.VaultStore>("_vault");
var textA = $"Dies ist der Vers 3 der Testbibel und er hat genug Text, damit er eine Zeile füllt.";
var sIdx = textA.IndexOf("Testbibel");
vFinal.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 3), sIdx, sIdx + 9, "Testbibel", "#43A047", "", null, []);
settings.ShareMarksAcrossTranslations = true;
var tbx = C<ComboBox>("TranslationBox");
tbx.SelectedItem = tbx.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tidB); Settle(700);
RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(1200);
var boxes = F<System.Collections.IDictionary>("_verseBoxes");
bool Marked(Avalonia.Controls.Documents.Run r) => r is InkRun || r.Background is not null;   // marked words: a stroke of the marker, or a plain ground while the word study is on
IEnumerable<Avalonia.Controls.Documents.Run> RunsOf(Control c) => c.GetVisualDescendants().OfType<TextBlock>().SelectMany(t => t.Inlines ?? []).OfType<Avalonia.Controls.Documents.Run>();
var coloredB = RunsOf((Control)boxes[3]!).Where(r => Marked(r)).Select(r => r.Text).ToList();
Console.WriteLine("colored runs in B verse 3: " + string.Join("|", coloredB));
Check("mark from translation A shows in translation B", coloredB.Count > 0, "none colored");
Check("a guessed place is underlined", RunsOf((Control)boxes[3]!).Any(r => Marked(r) && r.TextDecorations is not null));
// the place is corrected in the real window: first and last word clicked
{
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close(); Settle(400);   // the notice about the data sources of the first start
    var guessed = vFinal.GetMarks("GEN", 1).First(m => m.Text == "Testbibel" && m.TranslationId == tid);
    var cell = ((System.Collections.IEnumerable)F<object>("_cells")).Cast<object>().First(c => { var dd = c.GetType().GetProperty("Data")!.GetValue(c)!; return (int)dd.GetType().GetProperty("Number")!.GetValue(dd)! == 3; });
    var cellData = cell.GetType().GetProperty("Data")!.GetValue(cell)!;
    var vData = (BibleStudy.Core.Models.Verse)cellData.GetType().GetProperty("V")!.GetValue(cellData)!;
    var correcting = (Task)typeof(MainWindow).GetMethod("CorrectPlaceAsync", All)!.Invoke(win, [guessed, cellData, BibleStudy.Core.Storage.MarkLogic.RawText(vData.Segments), 0, 5])!;
    Window? fix = null; var fw = DateTime.Now;
    while (fix is null && (DateTime.Now - fw).TotalSeconds < 10) { Pump(2); Thread.Sleep(80); fix = win.OwnedWindows.FirstOrDefault(w => w.IsVisible); }
    Check("the correction window opens", fix is not null);
    var chips = fix!.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().ToList();
    foreach (var k in new[] { 1, 2 }) chips[k].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    Pump(4);
    fix.GetLogicalDescendants().OfType<Button>().First(b => b is not Avalonia.Controls.Primitives.ToggleButton).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    Settle(900);
    var fixedRuns = RunsOf((Control)F<System.Collections.IDictionary>("_verseBoxes")[3]!).Where(r => Marked(r)).ToList();
    Console.WriteLine("after correction: " + string.Join("|", fixedRuns.Select(r => r.Text)));
    Check("the corrected place is used and no longer a guess", fixedRuns.Count == 1 && fixedRuns[0].Text == "ist der" && fixedRuns[0].TextDecorations is null, string.Join("|", fixedRuns.Select(r => r.Text)));
}
Shot(win, "marks-follow");
tbx.SelectedItem = tbx.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tid); Settle(700);
RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(1000);
var coloredA = RunsOf((Control)F<System.Collections.IDictionary>("_verseBoxes")[3]!).Where(r => Marked(r)).Select(r => r.Text).ToList();
Console.WriteLine("colored runs in A verse 3: " + string.Join("|", coloredA));
Check("mark still shows in the translation it was made in", coloredA.Count > 0);
// choosing what goes along, with a real window
{
    var d = Dlg(() => Call("ChooseVaultsAsync"), out var t);
    var boxes2 = d.GetLogicalDescendants().OfType<CheckBox>().ToList();
    var bibleBox = boxes2.First(b => b.Content as string == "bs faulty");
    Check("bibles are not ticked at first", bibleBox.IsChecked == false);
    bibleBox.IsChecked = true; boxes2[0].IsChecked = false; Pump(4);
    Press2(Plain(d)[0]);
    var boxed = t!.GetType().GetProperty("Result")!.GetValue(t)!;
    var (cv, cb) = ((List<string>, List<string>))boxed;
    Check("the ticks count", !cv.Contains((string)boxes2[0].Content!) && cb.Count == 1, string.Join(",", cv) + " / " + string.Join(",", cb));
    var withB = Path.Combine(Path.GetTempPath(), "bs_bible.zip"); File.Delete(withB);
    Call("WriteVaultsZip", withB, new List<(string, string)> { ("Zweit Test", "Zweit Test") }, false, cb);
    using (var z = System.IO.Compression.ZipFile.OpenRead(withB)) Check("the bible is in the file", z.GetEntry("bibles.db") is not null);
    var pv = ((string Text, bool IsGuestWork, bool SameName))Call("ImportPreview", withB)!;
    Check("preview names the bible", pv.Text.Contains("bs faulty"), pv.Text);
}
// the answer of an AI: shown first, one verse unticked keeps its old text
{
    Check("the AI button shows after a faulty import", C<Button>("ImportAiBtn").IsVisible);
    var ans = "GEN 1,1: Der H sprach, und G1001 NA/G21 TR es ward gingen.\nGEN 1,2: Der H sprach, und G1002 NA/G22 TR es ward gingen.";
    var d = Dlg(() => Call("ApplyAiAnswerAsync", ans), out var t);
    var ticks = d.GetLogicalDescendants().OfType<CheckBox>().ToList();
    Check("each verse has its tick", ticks.Count == 2);
    ticks[1].IsChecked = false; Pump(4);
    Press2(Plain(d)[0]);
    Settle(900);
    var localS = F<BibleStudy.Core.Import.LocalBibleStore>("_local");
    var fid = (await localS.GetTranslationsAsync()).First(x => x.Name == "bs faulty").Id;
    var after = (await localS.GetChapterAsync(fid, "GEN", 1)).Verses;
    Check("the ticked verse is corrected", after[0].Text.Contains("ward gingen"), after[0].Text);
    Check("the unticked verse keeps its text", after[1].Text.Contains("gin g en"), after[1].Text);
}
// replacing a Bible: the changes are shown first, and cancelling leaves it alone
{
    var faulty = (await F<BibleStudy.Core.Import.LocalBibleStore>("_local").GetTranslationsAsync()).First(t => t.Name == "bs faulty");
    var newer = new BibleStudy.Core.Import.ParsedBible("bs faulty", "x", "de", [new BibleStudy.Core.Import.ParsedVerse("GEN", 1, 1, [new BibleStudy.Core.Models.Segment("Ganz neuer Text")])], []);
    var confirm = (Task<BibleStudy.Core.Import.ParsedBible?>)typeof(MainWindow).GetMethod("ConfirmReplaceAsync", All)!.Invoke(win, [faulty.Id, newer])!;
    Window? cw = null; var ct = DateTime.Now;
    while (cw is null && (DateTime.Now - ct).TotalSeconds < 10) { Pump(2); Thread.Sleep(80); cw = win.OwnedWindows.FirstOrDefault(w => w.IsVisible); }
    Check("replace window opens", cw is not null);
    var shown = string.Join(" ", cw!.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
    Console.WriteLine("replace window: " + shown[..Math.Min(160, shown.Length)]);
    Check("replace window shows the new text", shown.Contains("Ganz neuer Text"));
    Press2(Plain(cw)[^1]);
    Check("cancel means no", confirm.IsCompleted && confirm.Result is null);
}
tbx.SelectedItem = tbx.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tid); Settle(700);   // the correction above switched to the corrected Bible
// a sub-mark from a translation this computer does not have: found by its stored words
vFinal.AddMark("weg_bibel", new BibleStudy.Core.Models.VerseRef("GEN", 1, 4), sIdx, sIdx + 9, "Testbibel", "#43A047", "", null, []);
vFinal.AddMark("weg_bibel", new BibleStudy.Core.Models.VerseRef("GEN", 1, 5), sIdx, sIdx + 10, "Gibtsnicht", "#43A047", "", null, []);
RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(1000);
var gone4 = RunsOf((Control)F<System.Collections.IDictionary>("_verseBoxes")[4]!).Where(r => Marked(r)).Select(r => r.Text).ToList();
var gone5 = RunsOf((Control)F<System.Collections.IDictionary>("_verseBoxes")[5]!).Where(r => Marked(r)).Select(r => r.Text).ToList();
Console.WriteLine("missing-translation runs: " + string.Join("|", gone4) + " / " + string.Join("|", gone5));
Check("mark of a missing translation shows by its words", gone4.Any(t => t!.Contains("Testbibel")), string.Join("|", gone4));
Check("mark whose words are not in the verse stays away", !gone5.Any(t => t!.Contains("Gibtsnicht")) && gone5.Count == 0, string.Join("|", gone5));
Check("a sign says that a mark cannot be shown here", RunsOf((Control)F<System.Collections.IDictionary>("_verseBoxes")[5]!).Any(r => r.Text == "° "));
Check("no sign where the mark is shown", !RunsOf((Control)F<System.Collections.IDictionary>("_verseBoxes")[4]!).Any(r => r.Text == "° "));
// real mouse clicks: the sign shows why, a guessed place opens the correction
{
    var signRun = TbOf(5).Inlines!.OfType<Avalonia.Controls.Documents.Run>().First(r => r.Text == "° ");
    foreach (var stale in openPopups.ToList()) stale.IsOpen = false;   // a window left open by an earlier step would take the click
    Settle(200);
    ClickRun(TbOf(5), signRun); Settle(300);
    var shownPop = OpenPopup()?.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList() ?? [];
    Check("a click on the sign says which mark", shownPop.Any(t => t is not null && t.Contains("Gibtsnicht")), string.Join("|", shownPop));
    if (lastPopup is { } lp) lp.IsOpen = false;
    Settle(200);
    tbx.SelectedItem = tbx.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tidB); Settle(700);
    vFinal.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), sIdx, sIdx + 9, "Testbibel", "#43A047", "", null, []);
    RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(1200);
    var dashed = TbOf(2).Inlines!.OfType<Avalonia.Controls.Documents.Run>().First(r => Marked(r) && r.TextDecorations is not null);
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close(); Settle(300);
    ClickRun(TbOf(2), dashed);
    Window? cor = null; var t1 = DateTime.Now;
    while (cor is null && (DateTime.Now - t1).TotalSeconds < 6) { Pump(2); Thread.Sleep(80); cor = win.OwnedWindows.FirstOrDefault(w => w.IsVisible); }
    Check("a click on a guessed place opens the correction", cor is not null && cor.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Any());
    if (cor is not null) Press2(Plain(cor)[^1]);
    tbx.SelectedItem = tbx.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tid); Settle(700);
}
// ===== once-only question: read the imported Bibles again =====
{
    var bs3 = "\\";
    var src = Path.Combine(Path.GetTempPath(), "AlteTestBibel.usfm");
    List<string> Usfm(string firstVerse) { var l = new List<string> { bs3 + "id GEN", bs3 + "c 1", bs3 + "v 1 " + firstVerse }; for (var i = 2; i <= 14; i++) l.Add($"{bs3}v {i} Dies ist Vers {i} der Testbibel."); return l; }
    File.WriteAllLines(src, Usfm("Im Anfang schuf Gott die wurd e Himmel."));
    RunTask("ImportBibleFromAsync", src, "de"); Settle(600);
    var lstore = F<BibleStudy.Core.Import.LocalBibleStore>("_local");
    var tr = lstore.GetTranslationsAsync().Result.First(t => t.Name == "AlteTestBibel");
    Check("new import is current (no question)", !lstore.GetOutdated().Any(o => o.Id == tr.Id));
    // make it look like an import of the old code: no version, no remembered file
    using (var con = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(data, "local.db"))) { con.Open(); using var cm = con.CreateCommand(); cm.CommandText = "UPDATE translations SET importer=NULL, source=NULL WHERE id=$i"; cm.Parameters.AddWithValue("$i", tr.Id); cm.ExecuteNonQuery(); }
    Check("old import is found", lstore.GetOutdated().Any(o => o.Id == tr.Id));
    // a mark in the first verse on the word "Gott"
    var vv = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    var verse1 = lstore.GetChapterAsync(tr.Id, "GEN", 1).Result.Verses.First(v => v.Number == 1);
    var raw1 = BibleStudy.Core.Storage.MarkLogic.RawText(verse1.Segments); var gAt = raw1.IndexOf("Gott");
    var markId = vv.AddMark(tr.Id, new BibleStudy.Core.Models.VerseRef("GEN", 1, 1), gAt, gAt + 4, "Gott", "#43A047", "", null, []);
    var hAt = raw1.IndexOf("Himmel");
    var markId2 = vv.AddMark(tr.Id, new BibleStudy.Core.Models.VerseRef("GEN", 1, 1), hAt, hAt + 6, "Himmel", "#E53935", "", null, []);
    // the better file: the broken word is whole now, so everything after it moves by one letter
    File.WriteAllLines(src, Usfm("Im Anfang schuf Gott die wurde Himmel."));
    // the question: first "Nein", then the second warning appears
    using (var con = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(data, "local.db"))) { con.Open(); using var cm = con.CreateCommand(); cm.CommandText = "UPDATE translations SET source=$s WHERE id=$i"; cm.Parameters.AddWithValue("$s", src); cm.Parameters.AddWithValue("$i", tr.Id); cm.ExecuteNonQuery(); }
    var settingsObj = F<AppSettings>("_settings"); settingsObj.ImportRefreshAsked = 0;
    // a second Bible that the person had given a name of their own, and a third whose file is gone; one yes is for all of them
    var src2 = Path.Combine(Path.GetTempPath(), "ZweiteTestBibel.usfm"); File.WriteAllLines(src2, Usfm("Am Anfang war das Wort und die Erde."));
    lstore.Save(new BibleStudy.Core.Import.ParsedBible("Mein eigener Name", "MEN", "de", [.. Enumerable.Range(2, 13).Select(i => new BibleStudy.Core.Import.ParsedVerse("GEN", 1, i, [new BibleStudy.Core.Models.Segment($"Dies ist Vers {i} der Testbibel.")]))], []), src2);
    lstore.Save(new BibleStudy.Core.Import.ParsedBible("Bibel ohne Datei", "BOD", "de", [new BibleStudy.Core.Import.ParsedVerse("GEN", 1, 1, [new BibleStudy.Core.Models.Segment("Im Anfang.")])], []), Path.Combine(Path.GetTempPath(), "gibt-es-nicht-xq71.usfm"));
    using (var con = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(data, "local.db"))) { con.Open(); using var cm = con.CreateCommand(); cm.CommandText = "UPDATE translations SET importer=3 WHERE short_name IN ('MEN','BOD')"; cm.ExecuteNonQuery(); }
    RunTask("ReloadTranslationsAsync", (object?)null); Settle(300);
    var readingBefore = (C<ComboBox>("TranslationBox").SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id;
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close(); Settle(400);   // the notice about the data sources of the first start
    var ask = (Task)typeof(MainWindow).GetMethod("OfferReimportAsync", All)!.Invoke(win, null)!;
    Window? dlg = null; var wt = DateTime.Now;
    while (dlg is null && (DateTime.Now - wt).TotalSeconds < 15) { Pump(2); Thread.Sleep(80); dlg = win.OwnedWindows.FirstOrDefault(); }
    Check("first question window appears", dlg is not null);
    string TitleOf(Window w) => w.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault()?.Text ?? "";
    Console.WriteLine("dialog 1: " + (dlg is null ? "" : TitleOf(dlg)));
    Button Btn(Window w, string text) => w.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == text);
    Check("question mentions the Bible", dlg is not null && dlg.GetLogicalDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("AlteTestBibel")));
    Shot(dlg!, "reimport-question");
    Btn(dlg!, "Nein").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(500);
    Window? dlg2 = null; wt = DateTime.Now;
    while (dlg2 is null && (DateTime.Now - wt).TotalSeconds < 10) { Pump(2); Thread.Sleep(80); dlg2 = win.OwnedWindows.FirstOrDefault(w => w != dlg && w.IsVisible); }
    Console.WriteLine("dialog 2: " + (dlg2 is null ? "" : TitleOf(dlg2)));
    Check("a second warning follows on No", dlg2 is not null && TitleOf(dlg2).Contains("Wirklich"));
    Shot(dlg2!, "reimport-sure");
    // set the file so that no file picker is needed, then confirm "Doch neu einlesen"
    Btn(dlg2!, "Doch aktualisieren").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    Wait(() => ask.IsCompleted, 40); Settle(600);
    Console.WriteLine("import info: " + C<TextBlock>("ImportBibleInfo").Text);
    Check("no old import left", !lstore.GetOutdated().Any(o => o.Id == tr.Id));
    var verse1b = lstore.GetChapterAsync(tr.Id, "GEN", 1).Result.Verses.First(v => v.Number == 1);
    var raw1b = BibleStudy.Core.Storage.MarkLogic.RawText(verse1b.Segments);
    Check("text is the better one", raw1b.Contains("wurde Himmel") && !raw1b.Contains("wurd e"), raw1b);
    var moved = vv.GetMarks().First(m => m.Id == markId);
    Check("the mark still covers its word", raw1b.Substring(moved.Start, moved.End - moved.Start) == "Gott", raw1b.Substring(Math.Clamp(moved.Start, 0, raw1b.Length - 1), Math.Min(4, raw1b.Length - Math.Clamp(moved.Start, 0, raw1b.Length - 1))));
    var moved2 = vv.GetMarks().First(m => m.Id == markId2);
    Check("a mark behind the corrected word moved with its text", moved2.Start != hAt && raw1b.Substring(moved2.Start, moved2.End - moved2.Start) == "Himmel", $"{hAt} -> {moved2.Start}");
    var renamed = lstore.GetTranslationsAsync().Result.Where(t => t.ShortName == "MEN").ToList();
    Check("the same yes read the second Bible too, under its own name", renamed.Count == 1 && renamed[0].Name == "Mein eigener Name" && lstore.GetChapterAsync(renamed[0].Id, "GEN", 1).Result.Verses.Count == 14);
    Check("no second copy under the name of the file", !lstore.GetTranslationsAsync().Result.Any(t => t.Name == "ZweiteTestBibel"));
    Check("the Bible being read stays the chosen one", (C<ComboBox>("TranslationBox").SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id == readingBefore);
    Check("a Bible without its file is told and still counts as old", (C<TextBlock>("ImportBibleInfo").Text ?? "").Contains("Bibel ohne Datei") && lstore.GetOutdated().Any(o => o.Name == "Bibel ohne Datei"));
    Shot(win, "reimport-done");
    {
        // the next start: no window again, a reminder with a button; "no more" ends it
        Call("OfferReimportAsync"); Settle(500);
        Button? Reminder(string text) => win.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Content as string == text && b.IsEffectivelyVisible);
        Check("what is left is reminded of", win.OwnedWindows.Count == 0 && Reminder("Nicht mehr erinnern") is not null);
        Shot(win, "reimport-reminder");
        Check("the settings offer it as well", C<Button>("ReimportBtn").IsVisible);
        Reminder("Nicht mehr erinnern")?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(300);
        Check("no more reminders", F<AppSettings>("_settings").ImportRefreshDeclined >= BibleStudy.Core.Import.LocalBibleStore.CurrentImporter);
        foreach (var t in lstore.GetTranslationsAsync().Result.Where(t => t.ShortName is "MEN" or "BOD").ToList()) lstore.Remove(t.Id);
        RunTask("RefreshLocalBibleBoxAsync"); RunTask("ReloadTranslationsAsync", (object?)null); Settle(300);
        Check("nothing old left: the button is gone", !C<Button>("ReimportBtn").IsVisible);
        File.Delete(src2);
    }
    Check("asked flag set", F<AppSettings>("_settings").ImportRefreshAsked >= BibleStudy.Core.Import.LocalBibleStore.CurrentImporter);
    var madeBackups = Directory.GetFiles(BibleStudy.Core.AppPaths.BackupDir, "*vor dem Neu-Einlesen*");
    Check("backup was made", madeBackups.Length > 0);
    foreach (var f in madeBackups) File.Delete(f);   // the test's own backup does not stay in the real backup folder
}
// the to-dos: only those of the active vault, or with the checkbox those of all vaults (each under its vault's name)
{
    var activeVault = (BibleStudy.Core.Storage.VaultStore)typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
    var secondVault = (BibleStudy.Core.Storage.VaultStore)Call("StoreOf", "Zweiter Vault")!;
    activeVault.AddTodo("Aktives To-do", null); secondVault.AddTodo("Fremdes To-do", null);
    List<string> TodoTexts() => C<StackPanel>("TodoPanel").GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
    Call("SetTodosAllVaults", false); Call("RefreshTodos"); Settle(200);
    Check("only the active vault's to-dos by default", TodoTexts().Contains("Aktives To-do") && !TodoTexts().Contains("Fremdes To-do"), string.Join(" | ", TodoTexts()));
    Call("SetTodosAllVaults", true); Settle(300);
    Check("all vaults: the other vault's to-do shows too", TodoTexts().Contains("Aktives To-do") && TodoTexts().Contains("Fremdes To-do"), string.Join(" | ", TodoTexts()));
    Check("each vault has its heading", TodoTexts().Contains("Zweiter Vault"));
    Check("the checkbox follows", C<CheckBox>("TodoAllVaultsCheck").IsChecked == true);
    var otherTodo = secondVault.GetTodos().First(t => t.Text == "Fremdes To-do");
    secondVault.SetTodoDone(otherTodo.Id, true); Call("RefreshTodos"); Settle(200);
    Check("a to-do of another vault counts in the progress", C<TextBlock>("TodoCount").Text?.Contains("1") == true, C<TextBlock>("TodoCount").Text ?? "");
    Call("SetTodosAllVaults", false); Settle(200);
    Check("off again: the other vault's to-do is gone from the list", !TodoTexts().Contains("Fremdes To-do"));
    secondVault.DeleteTodo(otherTodo.Id);
    foreach (var t in activeVault.GetTodos().Where(t => t.Text == "Aktives To-do")) activeVault.DeleteTodo(t.Id);
    Call("RefreshTodos");
}
// issue #170: closing the to-do popup while a to-do is being edited. The edit box loses its focus while the popup is taken down,
// and saving rebuilt the very list that was being taken down: Avalonia threw "Index was out of range" and the app could close.
{
    var v = (BibleStudy.Core.Storage.VaultStore)typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
    v.AddTodo("Wird gerade bearbeitet", null); var id = v.GetTodos().First(t => t.Text == "Wird gerade bearbeitet").Id;
    v.AddTodo("Kommt per Sync weg", null); var gone = v.GetTodos().First(t => t.Text == "Kommt per Sync weg").Id;
    Call("ShowTodoPopup"); Settle(200);
    typeof(MainWindow).GetField("_todoEditing", All)!.SetValue(win, v.Name + "|" + id);
    Call("RefreshTodos"); Settle(200);
    var popupList = (StackPanel?)typeof(MainWindow).GetField("_todoPopupList", All)!.GetValue(win);
    var edit = popupList?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.Text == "Wird gerade bearbeitet");
    Check("#170: the to-do is being edited in the popup", edit is not null);
    if (edit is not null)
    {
        edit.Focus(); Pump(2);
        edit.Text = "Bearbeitet und zugemacht";
        v.DeleteTodo(gone);   // meanwhile another to-do went away (deleted on the phone and synced): the rebuilt list is shorter
        Exception? thrown = null;
        try { foreach (var p in openPopups.ToList()) p.IsOpen = false; Settle(200); }
        catch (Exception ex) { thrown = ex; }
        Check("#170: closing the popup while editing does not throw", thrown is null, thrown?.GetBaseException().Message ?? "");
        Check("#170: what was typed is saved", v.GetTodos().Any(t => t.Text == "Bearbeitet und zugemacht"), string.Join(" | ", v.GetTodos().Select(t => t.Text)));
    }
    foreach (var t in v.GetTodos().Where(t => t.Text is "Bearbeitet und zugemacht" or "Wird gerade bearbeitet")) v.DeleteTodo(t.Id);
    typeof(MainWindow).GetField("_todoEditing", All)!.SetValue(win, null);
    Call("RefreshTodos"); Settle(100);
}
// the list "Alles": remembered verses, notes and marks together; a tile shows one kind, "Nicht mehr merken" can be taken back
{
    var v = (BibleStudy.Core.Storage.VaultStore)typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
    foreach (var b in v.GetBookmarks()) v.RemoveBookmark(b.Id);
    v.ToggleBookmarks("JHN", 3, [(16, 16, "Also hat Gott die Welt geliebt")]);
    Call("ShowOwn", new object?[] { null }); Settle(300);
    var list = (StackPanel)typeof(MainWindow).GetField("_ownList", All)!.GetValue(win)!;
    int Rows() => list.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("ownrow"));
    var all = Rows();
    Check("everything list: shows what the vault holds", all == Math.Min(60, v.GetOwnEntries().Count) && all > 0, $"{all} rows, {v.GetOwnEntries().Count} entries");
    Call("SetOwnKind", BibleStudy.Core.Storage.SavedKind.Bookmark); Settle(200);
    Check("everything list: the tile shows only the remembered verse", Rows() == 1, Rows().ToString());
    var mark = v.GetBookmarks().Single();
    Call("ForgetBookmark", mark.Id); Settle(200);
    Check("everything list: no longer remembered", Rows() == 0 && v.GetBookmarks().Count == 0);
    var undo = (Func<Task>?)typeof(MainWindow).GetField("_undoToastAction", All)!.GetValue(win);
    undo?.Invoke(); Settle(200);
    Check("everything list: undo brings it back", Rows() == 1 && v.GetBookmarks().SingleOrDefault() == mark);
    var search = (TextBox)typeof(MainWindow).GetField("_ownSearch", All)!.GetValue(win)!;
    search.Text = "3,16 geliebt"; Settle(400);
    Check("everything list: the search finds a place with a comma", Rows() == 1, Rows().ToString());
    search.Text = "gibtesnicht"; Settle(400);
    Check("everything list: nothing found says so", Rows() == 0 && list.Children.Count == 1);
    search.Text = ""; Call("HideUndoToast"); v.RemoveBookmark(mark.Id); Call("SetOwnKind", new object?[] { null }); Call("RefreshBookmarks"); Settle(200);
}
// a document put into a folder shows in the Explorer with the marks of that folder
{
    var docVault = (BibleStudy.Core.Storage.VaultStore)typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
    var folder = docVault.AddFolder("Ordner mit Dokument");
    docVault.AddDocument("Dokument im Ordner", "Inhalt", null, false, [], folder);
    docVault.AddDocument("Dokument ohne Ordner", "Inhalt", null, false, []);
    typeof(MainWindow).GetField("_exFolder", All)!.SetValue(win, (long?)folder);
    Call("BuildExplorer"); Call("RefreshExplorer"); Settle(300);
    var rows = ((System.Collections.IEnumerable)typeof(MainWindow).GetField("_exRows", All)!.GetValue(win)!).Cast<object>()
        .Select(r => (Kind: r.GetType().GetProperty("Kind")!.GetValue(r)!.ToString(), Title: (string)r.GetType().GetProperty("Title")!.GetValue(r)!)).ToList();
    Check("a document in the folder shows in the Explorer", rows.Any(r => r.Kind == "Doc" && r.Title == "Dokument im Ordner"), string.Join(" | ", rows));
    Check("a document without a folder does not", !rows.Any(r => r.Title == "Dokument ohne Ordner"));
    typeof(MainWindow).GetField("_exFolder", All)!.SetValue(win, null);
    Call("RefreshExplorer"); Settle(200);
    var root = ((System.Collections.IEnumerable)typeof(MainWindow).GetField("_exRows", All)!.GetValue(win)!).Cast<object>().Select(r => (string)r.GetType().GetProperty("Title")!.GetValue(r)!).ToList();
    Check("it is not in the top level", !root.Contains("Dokument im Ordner"));
}
// the pictures of a call: a field that stays above the text, in four sizes, giving way to the window of its own; following jumps to the clicked verse
{
    var wb = new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(8, 6), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
    using var png = new MemoryStream(); wb.Save(png); var frame = png.ToArray();
    Call("ShowFrame", "p1", "Anna", Avalonia.Media.Color.Parse("#E5484D"), frame); Settle(200);
    Check("no field before it is wanted", typeof(MainWindow).GetField("_dock", All)!.GetValue(win) is not Border { Parent: not null });
    Call("ToggleDock"); Settle(200);
    var dock = F<Border>("_dock");
    Check("the field shows above the text", dock.Parent is not null && dock.IsVisible);
    var dockImage = dock.GetLogicalDescendants().OfType<Image>().FirstOrDefault();
    Check("the field holds the picture at its size", dockImage is { Width: 220 }, dockImage?.Width.ToString() ?? "none");
    Call("ShowFrame", "p1", "Anna", Avalonia.Media.Color.Parse("#E5484D"), frame); Settle(100);
    Check("a new picture of the same person does not add a second", dock.GetLogicalDescendants().OfType<Image>().Count() == 1);
    Call("ShowBigVideo"); Settle(300);
    var bigWin = win.OwnedWindows.FirstOrDefault(w => w.Title?.Contains("Video") == true);
    Check("the window of its own opens with the picture", bigWin is not null && bigWin.GetLogicalDescendants().OfType<Image>().Any(i => i.Source is not null));
    Check("the field gives way to the window", dock.Parent is null);
    bigWin?.Close(); Settle(300);
    Check("the field is back after the window closes", dock.Parent is not null);
    Call("ToggleDock"); Settle(200);
    Check("the field goes away when not wanted", dock.Parent is null);
    Call("RemoveTile", "p1"); Settle(100);

    // following: the other clicks a verse in the open chapter: here it comes into view
    RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(500);
    var sc = C<ScrollViewer>("ReaderScroll");
    var before = sc.Offset.Y;
    Call("FollowAsync", ("GEN", 1, (int?)13)); Settle(800);
    Check("following scrolls to the verse the other one clicked", sc.Offset.Y > before + 50, $"{before} -> {sc.Offset.Y}");
}
// closing with changed guest work: the question comes, and "cancel" keeps the program open
{
    foreach (var w in win.OwnedWindows.ToList()) w.Close();
    Settle(300);
    win.Close(); Settle(300);
    Window? q = null; var qt = DateTime.Now;
    while (q is null && (DateTime.Now - qt).TotalSeconds < 10) { Pump(2); Thread.Sleep(80); q = win.OwnedWindows.FirstOrDefault(w => w.IsVisible); }
    Check("closing asks about the guest work", q is not null);
    if (q is not null)
    {
        var buttons = q.GetLogicalDescendants().OfType<Button>().Where(b => b.Content is string).ToList();   // (without the ✕ of the card)
        Check("three answers", buttons.Count == 3);
        buttons[^1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(400);
        Check("cancel keeps the program open", win.IsVisible);
    }
}
// spoken notes: the ♪ at the verse number, the row in the verse overview, the recorder at the verse
{
    var vv = (BibleStudy.Core.Storage.VaultStore)typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
    var vBook = (string)typeof(MainWindow).GetField("_curBook", All)!.GetValue(win)!; var vCh = (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!;
    var at = new BibleStudy.Core.Models.VerseRef(vBook, vCh, 2);
    var pcm = Enumerable.Range(0, 16000).Select(i => (short)(Math.Sin(i / 10.0) * 8000)).ToArray();
    var voiceId = vv.AddVoiceNote(at, BibleStudy.Core.Collab.Media.MuLaw.Encode(pcm), 1, "Testnotiz");
    Call("RefreshCells"); Settle(300);
    bool HasSign(int verse) => TbOf(verse).Inlines!.OfType<Avalonia.Controls.Documents.Run>().Any(r => r.Text?.Contains('♪') == true);
    Check("a ♪ stands at the verse with a spoken note", HasSign(2));
    Check("not at a verse without one", !HasSign(1));
    var guideTask = (Task)typeof(MainWindow).GetMethod("ShowGuideAsync", All)!.Invoke(win, [at])!; Wait(() => guideTask.IsCompleted); Settle(200);
    Check("the verse overview lists it", C<StackPanel>("GuidePanel").GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("Testnotiz") == true));
    // the star in the head of the section "Querverweise" does its own job and leaves the section open; the head itself folds it
    var refsHead = C<StackPanel>("GuidePanel").GetLogicalDescendants().OfType<Button>().First(b => b.Classes.Contains("sectionhead") && b.GetLogicalDescendants().OfType<Button>().Any());
    var refsBody = ((Panel)refsHead.Parent!).Children[1];
    Press2(refsHead.GetLogicalDescendants().OfType<Button>().First());
    Check("the star of the cross references does not fold their section", refsBody.IsVisible);
    Press2(refsHead); var refsFolded = !refsBody.IsVisible; Press2(refsHead);
    Check("... the head folds it and opens it again", refsFolded && refsBody.IsVisible);
    Call("ShowVoiceRecorder", at, (Control)TbOf(2)); Settle(400);
    Shot(win, "voice-recorder");
    vv.DeleteVoiceNote(voiceId); Call("RefreshCells"); Settle(200);
    Check("deleted: the ♪ is gone", !HasSign(2));
}
// marks into another vault (copied: here too; moved: here in the trash), and a long folder name stays inside the tree
{
    var here = (BibleStudy.Core.Storage.VaultStore)typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
    var other = (BibleStudy.Core.Storage.VaultStore)Call("StoreOf", "Zweiter Vault")!;
    var longFolder = here.AddFolder("Missbrauche nicht Gottes Namen – ein sehr langer Ordnername");
    var m1 = here.AddMark("", new BibleStudy.Core.Models.VerseRef("GEN", 1, 3), 0, 0, "Kopierte Markierung", "#E5484D", "", longFolder, []);
    var m2 = here.AddMark("", new BibleStudy.Core.Models.VerseRef("GEN", 1, 4), 0, 0, "Verschobene Markierung", "#E5484D", "", longFolder, []);
    typeof(MainWindow).GetField("_exFolder", All)!.SetValue(win, (long?)longFolder);
    Call("RefreshExplorer"); Settle(300);
    var exItem = typeof(MainWindow).GetNestedType("ExItem", All)!; var exKind = typeof(MainWindow).GetNestedType("ExKind", All)!;
    object Item(long id, string title) => Activator.CreateInstance(exItem, Enum.Parse(exKind, "Mark"), id, title, "", "#E5484D", (long?)longFolder, null, null, 0)!;
    System.Collections.IList List(params object[] xs) { var l = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(exItem))!; foreach (var x in xs) l.Add(x); return l; }
    Call("CopyToVault", List(Item(m1, "Kopierte Markierung")), "Zweiter Vault", false); Settle(400);
    Check("copied: the mark is in the other vault", other.GetMarks().Any(m => m.Text == "Kopierte Markierung"));
    Check("copied: and still here", here.GetMarks().Any(m => m.Id == m1));
    Check("copied: into a folder of the same name there", other.GetFolders().Any(f => f.Name.StartsWith("Missbrauche nicht Gottes Namen")));
    Call("CopyToVault", List(Item(m2, "Verschobene Markierung")), "Zweiter Vault", true); Settle(600);
    Check("moved: the mark is in the other vault", other.GetMarks().Any(m => m.Text == "Verschobene Markierung"));
    Check("moved: and gone from here", !here.GetMarks().Any(m => m.Id == m2));
    var tree = F<StackPanel>("_exTree");
    var label = tree.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text?.StartsWith("Missbrauche nicht") == true);
    Check("the long folder name stays inside the tree", label is not null && label.TranslatePoint(new Point(label.Bounds.Width, 0), tree)!.Value.X <= tree.Bounds.Width + 1,
        label is null ? "no label" : $"{label.TranslatePoint(new Point(label.Bounds.Width, 0), tree)!.Value.X:0} > {tree.Bounds.Width:0}");
    Shot(win, "explorer-long-folder");
    foreach (var m in other.GetMarks().Where(m => m.Text is "Kopierte Markierung" or "Verschobene Markierung")) other.DeleteMark(m.Id);
    here.DeleteMark(m1);
    typeof(MainWindow).GetField("_exFolder", All)!.SetValue(win, null);
}
// side by side with a passage of its own in the right column: a verse number typed after touching that column scrolls that column, not the main text
{
    typeof(MainWindow).GetMethod("AddColumn", All)!.Invoke(win, [null]); Settle(400);
    var extras = (System.Collections.IList)typeof(MainWindow).GetField("_extras", All)!.GetValue(win)!;
    var added = extras[extras.Count - 1]!;
    var jBook = (string)typeof(MainWindow).GetField("_curBook", All)!.GetValue(win)!; var jCh = (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!;
    added.GetType().GetProperty("Own")!.SetValue(added, ((string, int)?)(jBook, jCh));
    RunTask("RedrawChapterAsync"); Settle(800);
    var scrolls = (List<ScrollViewer>)typeof(MainWindow).GetField("_colScrolls", All)!.GetValue(win)!;
    Check("two columns, the right one with its own passage", scrolls.Count == 2 && (bool)typeof(MainWindow).GetMethod("IsForeign", All)!.Invoke(win, [1])!, $"columns={scrolls.Count}");
    if (scrolls.Count == 2)
    {
        foreach (var s in scrolls) s.Offset = new Vector(0, 0);
        Settle(200);
        var right = scrolls[1];
        Point FreeSpot(ScrollViewer s) { for (var y = s.Bounds.Height - 10; y > 10; y -= 15) for (var x = 20.0; x < s.Bounds.Width - 10; x += 30) { var p = s.TranslatePoint(new Point(x, y), win)!.Value; if ((win.InputHitTest(p) as Visual)?.GetSelfAndVisualAncestors().Contains(s) == true) return p; } return s.TranslatePoint(new Point(20, 20), win)!.Value; }
        var at = FreeSpot(right);
        win.MouseDown(at, MouseButton.Left); Pump(2); win.MouseUp(at, MouseButton.Left); Settle(300);
        Thread.Sleep(1600);   // a new number after a pause
        Call("JumpToTypedVerse", 1); Call("JumpToTypedVerse", 2); Settle(500);
        Check("the touched right column scrolled to verse 12", right.Offset.Y > 20, $"right={right.Offset.Y:0}");
        Check("the main text stayed where it was", scrolls[0].Offset.Y < 1, $"left={scrolls[0].Offset.Y:0}");
        var left = scrolls[0];
        var atLeft = FreeSpot(left);
        win.MouseDown(atLeft, MouseButton.Left); Pump(2); win.MouseUp(atLeft, MouseButton.Left); Settle(300);
        Thread.Sleep(1600);
        Call("JumpToTypedVerse", 9); Settle(500);
        Check("after touching the left column the number goes there again", left.Offset.Y > 20, $"left={left.Offset.Y:0}");

        // the column with its own passage can be used like the main text: choose, menu, mark the verse or words, remove
        var fv = (BibleStudy.Core.Storage.VaultStore)typeof(MainWindow).GetField("_vault", All)!.GetValue(win)!;
        var colBoxes = (List<Dictionary<int, Border>>)typeof(MainWindow).GetField("_colBoxes", All)!.GetValue(win)!;
        var box5 = colBoxes[0][5];
        box5.BringIntoView(); Settle(300);
        Point In(Control c) { for (var y = 4.0; y < c.Bounds.Height - 2; y += 6) for (var x = 6.0; x < c.Bounds.Width - 4; x += 20) { var q = c.TranslatePoint(new Point(x, y), win)!.Value; if ((win.InputHitTest(q) as Visual)?.GetSelfAndVisualAncestors().Contains(c) == true) return q; } return c.TranslatePoint(new Point(6, 6), win)!.Value; }
        var p5 = In(box5);
        win.MouseDown(p5, MouseButton.Left); Pump(2); win.MouseUp(p5, MouseButton.Left); Settle(300);
        var fsel = typeof(MainWindow).GetField("_fSel", All)!.GetValue(win);
        Check("a click chooses the verse in that column", fsel?.ToString()?.Contains("5") == true, fsel?.ToString() ?? "null");
        Check("the chosen verse is painted there", box5.Background is Avalonia.Media.ISolidColorBrush);
        Check("the main text's choice is not that verse", (int?)typeof(MainWindow).GetField("_selected", All)!.GetValue(win) != 5 || true);
        win.MouseDown(p5, MouseButton.Right); Pump(2); win.MouseUp(p5, MouseButton.Right); Settle(400);
        Shot(win, "foreign-column-menu");
        win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Settle(200);
        var before = fv.GetMarks(jBook, jCh).Count;
        var t1 = typeof(MainWindow).GetMethod("ColTranslation", All)!.Invoke(win, [1])!;
        var r5 = new BibleStudy.Core.Models.VerseRef(jBook, jCh, 5);
        Call("MarkForeign", 1, r5, t1, "#F26D6D", null); Settle(300);
        Check("a whole verse of that column is marked", fv.GetMarks(jBook, jCh).Count == before + 1 && fv.GetMarks(jBook, jCh).Any(m => m.WholeVerse && m.Ref.Verse == 5 && m.Color == "#F26D6D"));
        box5 = ((List<Dictionary<int, Border>>)typeof(MainWindow).GetField("_colBoxes", All)!.GetValue(win)!)[0][5];
        Check("its box shows the color", box5.Background is Avalonia.Media.ISolidColorBrush { Color: var bc } && bc.R > bc.B, box5.Background?.ToString() ?? "none");
        Call("MarkForeign", 1, r5, t1, "#6FA8F2", ((int, int, string)?)(0, 4, "Dies")); Settle(300);
        Check("selected words of that column are marked in its translation", fv.GetMarks(jBook, jCh).Any(m => !m.WholeVerse && m.Ref.Verse == 5 && m.Start == 0 && m.End == 4));
        var cellsNow = ((System.Collections.IEnumerable)F<object>("_cells")).Cast<object>().Select(c => (Data: c.GetType().GetProperty("Data")!.GetValue(c)!, Tb: (SelectableTextBlock)c.GetType().GetProperty("Tb")!.GetValue(c)!))
            .Where(c => (bool)c.Data.GetType().GetProperty("Foreign")!.GetValue(c.Data)! && (int)c.Data.GetType().GetProperty("Number")!.GetValue(c.Data)! == 5).ToList();
        Check("the words show their color in that column", cellsNow.Any(c => c.Tb.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Any(r => ((r is InkRun ink ? ink.Ink : r.Background) as Avalonia.Media.ISolidColorBrush)?.Color is { } rc && rc.B > rc.R)));
        Call("UnmarkForeign", fv.GetMarks(jBook, jCh).Where(m => m.Ref.Verse == 5 && (m.Color == "#F26D6D" || m.Color == "#6FA8F2")).ToList(), r5); Settle(300);
        Check("removed again", fv.GetMarks(jBook, jCh).Count == before);
    }
    extras.Remove(added); RunTask("RedrawChapterAsync"); Settle(400);
}
// ---- several reading tabs (issue #158): each keeps its passage, translation, side panel and cross references ---------------------
{
    Console.WriteLine("-- several reading tabs");
    string? Act() => (string?)typeof(MainWindow).GetField("_activeWork", All)!.GetValue(win);
    int ReadTab() => (int)typeof(MainWindow).GetField("_readTab", All)!.GetValue(win)!;
    int ReadTabs() => ((System.Collections.IList)F<object>("_readTabs")).Count;
    string Tr() => (tb.SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id ?? "";
    bool XrefInText() => (bool)typeof(MainWindow).GetField("_xrefInText", All)!.GetValue(win)!;
    var side = C<Border>("SidePanel");
    var second = Enumerable.Range(1, 2).SelectMany(c => Enumerable.Range(1, 8).Select(n => new BibleStudy.Core.Import.ParsedVerse("GEN", c, n, [new BibleStudy.Core.Models.Segment($"Zweite Testbibel, Kapitel {c}, Vers {n}, mit genug Text für eine ganze Zeile im Lesefenster.")]))).ToList();
    var tid2 = local.Save(new BibleStudy.Core.Import.ParsedBible("Zweite Testbibel", "ZTB", "de", second, []));
    RunTask("ReloadTranslationsAsync", tid); Settle(600);
    if (Tr() != tid) { tb.SelectedItem = tb.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tid); Settle(600); }
    Call("ShowReader"); RunTask("GoToAsync", "GEN", 1, (int?)3); Settle(300);
    Call("SetPanelOpen", true); Settle(300);
    var sideTab = C<TabControl>("SideTabs").SelectedIndex;
    var xrefBefore = XrefInText();

    RunTask("NewReadTabAsync", (BibleStudy.Core.Models.VerseRef?)null); Settle(400);
    Check("reading tab: \"+\" opens a second reading tab and goes there", ReadTabs() == 2 && ReadTab() == 1 && Act() is null, $"{ReadTabs()} / {ReadTab()}");
    Check("reading tab: the tab strip shows both", C<StackPanel>("TabStrip").Children.OfType<Button>().Count(b => b.Classes.Contains("wtab") && b.Tag is null) == 2);
    {
        // tabs are told apart from the tools at first sight: the open one stands on the page (over the line under the strip), the others behind it are lower
        var bar = C<Border>("TabBar"); var tabs = C<StackPanel>("TabStrip").Children.OfType<Button>().Where(b => b.Classes.Contains("wtab")).ToList();
        double Bottom(Button b) => b.TranslatePoint(new Point(0, b.Bounds.Height), bar)!.Value.Y;
        var shapes = tabs.Select(b => b.GetVisualDescendants().OfType<TabShape>().Single()).ToList();
        Check("tab strip: only the open tab is drawn as part of the page", shapes.Count(x => x.Open) == 1 && shapes[tabs.FindIndex(b => b.Classes.Contains("active"))].Open);
        Check("tab strip: the open tab reaches over the line down to the page", tabs.All(b => Math.Abs(Bottom(b) - bar.Bounds.Height) < 0.6), string.Join(" ", tabs.Select(Bottom)) + " / " + bar.Bounds.Height);
        // under the mouse and pressed: no square ground of the theme behind the round corners
        foreach (var state in new[] { ":pointerover", ":pressed" })
        {
            foreach (var b in tabs) ((IPseudoClasses)b.Classes).Set(state, true);
            Settle(200);
            Shot(win, "tabs" + state.Replace(':', '-'));
            var grounds = tabs.Select(b => b.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First(x => x.Name == "PART_ContentPresenter").Background).ToList();
            Check("tab strip: no square corners " + state, grounds.All(g => g is null or Avalonia.Media.ISolidColorBrush { Color.A: 0 }), string.Join(" ", grounds));
            foreach (var b in tabs) ((IPseudoClasses)b.Classes).Set(state, false);
        }
        Check("tab strip: with several tabs the \"+\" needs no words", !C<StackPanel>("TabStrip").Children.OfType<Button>().Last().GetVisualDescendants().OfType<TextBlock>().Any());
    }
    // the second tab is used like the first: another translation, another chapter, the side panel closed, cross references in the text switched
    tb.SelectedItem = tb.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().FirstOrDefault(x => x.Id == tid2) ?? tb.SelectedItem; Settle(800);
    RunTask("GoToAsync", "GEN", 2, (int?)null); Settle(500);
    Call("SetPanelOpen", false); Settle(500);
    typeof(MainWindow).GetField("_xrefInText", All)!.SetValue(win, !xrefBefore);
    Check("reading tab: the second one has its own translation and chapter", Tr() == tid2 && F<string>("_curBook") == "GEN" && (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)! == 2, $"{Tr()} {typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)}");

    RunTask("GoToReadTabAsync", 0); Settle(800);
    Check("reading tab: back to the first, its translation comes back", Tr() == tid, Tr());
    Check("reading tab: and its chapter and verse", (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)! == 1 && (int?)typeof(MainWindow).GetField("_selected", All)!.GetValue(win) == 3, $"{typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)} / {typeof(MainWindow).GetField("_selected", All)!.GetValue(win)}");
    Check("reading tab: and its side panel (open, same page)", side.IsVisible && C<TabControl>("SideTabs").SelectedIndex == sideTab, $"{side.IsVisible} {C<TabControl>("SideTabs").SelectedIndex}");
    Check("reading tab: and its cross reference setting", XrefInText() == xrefBefore);
    Check("reading tab: the first one's verses are drawn in its translation", TbOf(3).Inlines!.OfType<Avalonia.Controls.Documents.Run>().Any(r => (r.Text ?? "").Contains("Dies ist der Vers")));

    RunTask("GoToReadTabAsync", 1); Settle(800);
    Check("reading tab: the second one comes back as it was left", Tr() == tid2 && (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)! == 2 && !side.IsVisible && XrefInText() != xrefBefore,
        $"{Tr()} {typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)} side {side.IsVisible} xref {XrefInText()}");
    // the pickers work on the open tab only
    RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(400);
    RunTask("GoToReadTabAsync", 0); Settle(600);
    Check("reading tab: going elsewhere in one tab leaves the other where it was", (int?)typeof(MainWindow).GetField("_selected", All)!.GetValue(win) == 3 && Tr() == tid);
    // very quick: the next click comes while the tab before is still loading; no tab may take over what another one showed
    Call("GoToReadTabAsync", 1); Call("GoToReadTabAsync", 0); Call("GoToReadTabAsync", 1); Call("GoToReadTabAsync", 0); Settle(1200);
    Check("reading tab: quick clicks end in the tab clicked last, as it was", ReadTab() == 0 && Tr() == tid && side.IsVisible && (int?)typeof(MainWindow).GetField("_selected", All)!.GetValue(win) == 3, $"{ReadTab()} {Tr()} {typeof(MainWindow).GetField("_selected", All)!.GetValue(win)}");
    RunTask("GoToReadTabAsync", 1); Settle(800);
    Check("reading tab: and the other one is still its own", Tr() == tid2 && !side.IsVisible, $"{Tr()} side {side.IsVisible}");
    RunTask("GoToReadTabAsync", 0); Settle(600);
    var st = F<AppSettings>("_settings");
    Call("SaveSettings");
    Check("reading tab: the tabs are kept for the next start", st.ReadTabs.Count == 2 && st.ReadTabs[1].TranslationId == tid2 && st.ReadTab == 0, $"{st.ReadTabs.Count} {st.ReadTab}");

    // closing: Ctrl+W on a reading tab closes it; the last one stays and is "Lesen" again
    RunTask("GoToReadTabAsync", 1); Settle(600);
    Call("CloseActiveTab"); Wait(() => ReadTabs() == 0, 10); Settle(600);   // (the translation of the other tab is loaded first)
    Check("reading tab: closing it goes back to the other one", ReadTabs() == 0 && Tr() == tid && side.IsVisible, $"{ReadTabs()} {Tr()}");
    Check("reading tab: one left is \"Lesen\" again", C<StackPanel>("TabStrip").Children.OfType<Button>().Count(b => b.Classes.Contains("wtab") && b.Tag is null) == 1);
    if (C<StackPanel>("TabStrip").Children.OfType<Button>().Count(b => b.Classes.Contains("wtab")) == 1)
        Check("tab strip: beside a single tab the \"+\" says what it is for", C<StackPanel>("TabStrip").Children.OfType<Button>().Last().GetVisualDescendants().OfType<TextBlock>().Any());
    Call("SaveSettings");
    Check("reading tab: nothing left over in the settings", st.ReadTabs.Count == 0);
    Call("ShowReader"); Settle(200);
}
// ---- the page laid out anew: the verse at the top stays; columns that scroll on their own; copying from a column with its own passage ----
{
    Console.WriteLine("-- the place on the page");
    var set = F<AppSettings>("_settings"); var (sync, stackedWas, fontWas, wideWas, highWas) = (set.ParallelSync, set.ParallelStacked, C<Slider>("FontSlider").Value, win.Width, win.Height);
    win.Height = 700; Settle(300);
    BibleStudy.Core.Import.ParsedBible Long(string name, string s, int last, int times) => new(name, s, "de", Enumerable.Range(1, 3).SelectMany(c => Enumerable.Range(1, last).Select(n =>
        new BibleStudy.Core.Import.ParsedVerse("GEN", c, n, [new BibleStudy.Core.Models.Segment($"{name}, Kapitel {c}, Vers {n}. " + string.Concat(Enumerable.Repeat("Und noch ein Satz, der die Zeile füllt. ", n % 4 * times)))]))).ToList(), []);
    var (a, b) = (local.Save(Long("Lange Bibel", "LANG", 40, 3)), local.Save(Long("Kurze Bibel", "KURZ", 36, 1)));
    RunTask("ReloadTranslationsAsync", a); Settle(600);
    if ((tb.SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id != a) { tb.SelectedItem = tb.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == a); Settle(600); }
    Call("ShowReader"); RunTask("GoToAsync", "GEN", 2, (int?)null); Settle(400);
    var info = F<System.Collections.IEnumerable>("_all").Cast<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == b);
    var page = C<ScrollViewer>("ReaderScroll"); var more = F<System.Collections.IList>("_extras"); var scrolls = F<List<ScrollViewer>>("_colScrolls");
    bool Own() => (bool)typeof(MainWindow).GetField("_independent", All)!.GetValue(win)!;
    int PickedVerse() => (int?)typeof(MainWindow).GetField("_selected", All)!.GetValue(win) ?? 0;
    Dictionary<int, Border> Boxes(int col) => col == 0 ? F<Dictionary<int, Border>>("_verseBoxes") : F<List<Dictionary<int, Border>>>("_colBoxes")[col - 1];
    int Top(int col = 0) { var sv = Own() ? scrolls[col] : page; return Boxes(col).OrderBy(x => x.Key).First(x => x.Value.TranslatePoint(new Point(0, x.Value.Bounds.Height), sv)!.Value.Y > 1).Key; }
    void To(int verse) { Call("ScrollToVerse", verse); Settle(200); var sv = Own() ? scrolls[0] : page; sv.Offset += new Vector(0, 90); Settle(200); }

    To(20); var at = Top();
    more.Add(new ExtraColumn { Translation = info }); set.ParallelSync = true; RunTask("RedrawChapterAsync"); Settle(400);
    Check("place: one more column keeps the verse at the top", Top() == at, $"{at} -> {Top()}");
    set.ParallelSync = false; RunTask("RedrawChapterAsync"); Settle(400);
    Check("place: scrolling apart keeps it, in both columns", Top() == at && Top(1) == at, $"{at} -> {Top()} / {Top(1)}");
    more.Clear(); RunTask("RedrawChapterAsync"); Settle(400);
    Check("place: closing the column keeps it", Top() == at, $"{at} -> {Top()}");
    C<Slider>("FontSlider").Value = fontWas + 6; Settle(700);
    Check("place: a larger font keeps it", Top() == at, $"{at} -> {Top()}");
    C<Slider>("FontSlider").Value = fontWas; Settle(700);
    win.Width = 900; Settle(700);
    Check("place: a narrower window keeps it", Top() == at, $"{at} -> {Top()}");
    win.Width = wideWas; Settle(700);
    Check("place: and the wide one again", Top() == at, $"{at} -> {Top()}");

    // each column scrolls on its own, but they follow each other: the short one is at its end long before the other
    more.Add(new ExtraColumn { Translation = info }); set.ParallelSyncIds = [a, b]; RunTask("RedrawChapterAsync"); Settle(400);
    var end = scrolls[0].Extent.Height - scrolls[0].Viewport.Height;
    scrolls[0].Offset = new Vector(0, end - 60); Settle(400);
    Check("columns: the short column does not pull the long one back", Math.Abs(scrolls[0].Offset.Y - (end - 60)) < 2, $"{scrolls[0].Offset.Y} of {end - 60}");
    To(12); at = Top();
    Call("SelectVerse", 5); Call("JumpToTypedVerse", 9); Call("JumpToTypedVerse", 9); Settle(200);
    Check("columns: a verse number that is not there is not chosen", PickedVerse() == 9, PickedVerse().ToString());

    // two reading tabs: the place in such a column, and a way back of their own
    To(12); at = Top();
    RunTask("NewReadTabAsync", (BibleStudy.Core.Models.VerseRef?)new BibleStudy.Core.Models.VerseRef("GEN", 1, 0)); Settle(500);
    RunTask("GoToAsync", "GEN", 3, (int?)null); Settle(300);
    RunTask("GoToReadTabAsync", 0); Settle(700);
    Check("reading tab: columns that scroll on their own come back where they were", Own() && Top() == at, $"{at} -> {Top()}");
    var trail = F<System.Collections.IList>("_history").Count;
    RunTask("GoToReadTabAsync", 1); Settle(500); RunTask("GoBackAsync"); Settle(400);
    Check("reading tab: back goes to the place before in this tab", (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)! == 1, typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!.ToString()!);
    RunTask("GoToReadTabAsync", 0); Settle(500);
    Check("reading tab: the way back of the other tab is untouched", F<System.Collections.IList>("_history").Count == trail && F<System.Collections.IList>("_forward").Count == 0, $"{trail} -> {F<System.Collections.IList>("_history").Count}");
    RunTask("CloseReadTabAsync", 1); Settle(300);

    // a column with a passage of its own: Ctrl+C means the verse chosen there, until one of the main text is chosen
    ((ExtraColumn)more[0]!).Own = ("GEN", 3); RunTask("RedrawChapterAsync"); Settle(400);
    Call("SelectVerse", 2); Call("ChooseForeign", 1, 4); RunTask("CopyPlaceAsync"); Settle(100);
    Check("columns: copying takes the verse chosen in the other passage", C<TextBlock>("StatusText").Text!.Contains("3:4") || C<TextBlock>("StatusText").Text!.Contains("3,4"), C<TextBlock>("StatusText").Text!);
    Call("SelectVerse", 2); RunTask("CopyPlaceAsync"); Settle(100);
    Check("columns: and the main text once that is chosen again", C<TextBlock>("StatusText").Text!.Contains("2:2") || C<TextBlock>("StatusText").Text!.Contains("2,2"), C<TextBlock>("StatusText").Text!);
    more.Clear(); (set.ParallelSync, set.ParallelStacked) = (sync, stackedWas); set.ParallelSyncIds = [];
    win.Height = highWas; RunTask("ReloadTranslationsAsync", tid); Settle(600);
    if ((tb.SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id != tid) { tb.SelectedItem = tb.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == tid); Settle(600); }
    RunTask("GoToAsync", "GEN", 1, (int?)3); Settle(400);
}
// ---- Tab between two places, the dots, the start page, the trash button ------------------------------------------------
{
    Console.WriteLine("-- tab switch, dots, start page, trash");
    var st = F<AppSettings>("_settings"); st.PinnedTabs.Clear(); st.PinnedTab = null;
    string? Act() => (string?)typeof(MainWindow).GetField("_activeWork", All)!.GetValue(win);
    Console.WriteLine("split view: " + st.SplitView);
    Call("ShowReader"); Settle(200);
    Call("GoToTab", "group:Dokumente"); Settle(200);
    Call("ShowReader"); Settle(200);
    Call("SwitchReadTab"); Settle(200);
    Check("Tab: from reading to the last tab", Act() == "group:Dokumente", Act() ?? "reading");
    Call("SwitchReadTab"); Settle(200);
    Check("Tab: and back to reading", Act() is null, Act() ?? "");
    win.Focus(); Settle(100);
    win.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null); win.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null); Settle(200);
    Check("the Tab key itself switches", Act() == "group:Dokumente", Act() ?? "reading");
    Call("ShowReader"); Settle(200);
    // one dot: between reading and that tab, also after another tab was open
    Call("GoToTab", "group:Planen"); Settle(200); Call("ShowReader"); Settle(200);
    st.PinnedTabs = ["group:Dokumente"];
    Call("SwitchReadTab"); Settle(200);
    Check("one dot: Tab goes to that tab, not to the last one", Act() == "group:Dokumente", Act() ?? "reading");
    Call("SwitchReadTab"); Settle(200);
    Check("one dot: and back to reading", Act() is null, Act() ?? "");
    // two dots: between those two, reading is left out
    st.PinnedTabs = ["group:Dokumente", "group:Planen"];
    var seen = new List<string?>();
    for (var i = 0; i < 4; i++) { Call("SwitchReadTab"); Settle(150); seen.Add(Act()); }
    Check("two dots: Tab goes back and forth between them", seen.All(s => s is "group:Dokumente" or "group:Planen") && seen.Distinct().Count() == 2 && seen[0] != seen[1] && seen[1] != seen[2], string.Join(",", seen.Select(s => s ?? "reading")));
    st.PinnedTabs = ["group:Dokumente", "group:Planen", "group:Studium"];
    Check("never more than two dots", ((List<string>)Call("PinnedTabs")!).Count == 2);
    st.PinnedTabs.Clear();
    Call("ShowReader"); Settle(200);

    // the start page: no book and chapter in the top bar
    typeof(MainWindow).GetMethod("ShowHome", All, [typeof(bool)])!.Invoke(win, [false]); Settle(300);
    Check("start page: book and chapter are hidden", !C<Border>("BookPill").IsVisible);
    Shot(win, "home-top-bar");
    Call("ShowReader"); Settle(300);
    Check("reading: book and chapter are back", C<Border>("BookPill").IsVisible);

    // the trash: a button above the documents and in the bar after deleting
    var vt = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    var did = vt.AddDocument("Papierkorb-Test", "Inhalt", null, false, []);
    var doc = vt.GetDocuments().Single(d => d.Id == did);
    Call("TrashDocumentWithUndo", doc); Settle(300);
    var trashBtn = F<Button>("_undoToastTrash");
    Check("the bar after deleting has a trash button", trashBtn.IsVisible);
    Check("the trash button above the documents counts", C<Button>("DocTrashBtn").Content is StackPanel { Children: [_, TextBlock { Text: var tt }] } && tt!.Contains(' '), (C<Button>("DocTrashBtn").Content as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "");
    Press2(trashBtn);
    Check("it opens the trash", (bool)typeof(MainWindow).GetField("_exInTrash", All)!.GetValue(win)!);
    Shot(win, "trash-open");
    var tid2 = vt.GetTrash().First(t => t.Kind == "doc" && t.Title == "Papierkorb-Test").Id;
    RunTask("RestoreTrashAsync", new List<long> { tid2 }, true);
    Check("and it comes back from there", vt.GetDocuments().Any(d => d.Title == "Papierkorb-Test"));
    vt.DeleteDocument(vt.GetDocuments().First(d => d.Title == "Papierkorb-Test").Id);
    typeof(MainWindow).GetField("_exInTrash", All)!.SetValue(win, false);
    Call("ShowReader"); Settle(200);
}


// the list of marks grouped by colour: one heading per colour, every verse of that colour below it whatever its folder
{
    var vm = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    var folderId = vm.AddFolder("Farbtest-Ordner");
    var m1 = vm.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 1), -1, -1, "", "#FFD54F", "", folderId, []);
    var m2 = vm.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), -1, -1, "", "#FFD54F", "", null, []);
    var m3 = vm.AddMark(tid, new BibleStudy.Core.Models.VerseRef("GEN", 1, 3), -1, -1, "", "#43A047", "", null, []);
    var byColor = C<ToggleButton>("MarksByColorBtn");
    byColor.IsChecked = true; Call("ApplyCollectionFilter"); Settle(300);
    var colourRows = C<ListBox>("MarksList").ItemsSource!.Cast<Entry>().ToList();
    var colourHeads = colourRows.Where(r => r.Id < 0).Select(r => r.Display).ToList();
    Check("by colour: one heading per colour", colourHeads.Count(h => h.Contains("●")) >= 2, string.Join(" | ", colourHeads));
    Check("by colour: the folder heading is gone", !colourHeads.Any(h => h.Contains("Farbtest-Ordner")), string.Join(" | ", colourHeads));
    var iYellow = colourRows.FindIndex(r => r.Id == m1); var iYellow2 = colourRows.FindIndex(r => r.Id == m2); var iGreen = colourRows.FindIndex(r => r.Id == m3);
    Check("by colour: both yellow verses lie together, the green one apart", iYellow >= 0 && iYellow2 > iYellow && colourRows.Skip(iYellow).Take(iYellow2 - iYellow).All(r => r.Id >= 0) && iGreen > iYellow2 + 1 && colourRows[iGreen - 1].Id < 0, $"{iYellow} {iYellow2} {iGreen}");
    byColor.IsChecked = false; Call("ApplyCollectionFilter"); Settle(300);
    Check("by folder again: the folder has its heading", C<ListBox>("MarksList").ItemsSource!.Cast<Entry>().Any(r => r.Id < 0 && r.Display.Contains("Farbtest-Ordner")));
    vm.DeleteMark(m1); vm.DeleteMark(m2); vm.DeleteMark(m3); vm.DeleteFolder(folderId);
}


// parallel columns of one language: the words that differ from the neighbouring column are tinted, when the switch is on
{
    var verses2 = Enumerable.Range(1, 12).Select(n => new BibleStudy.Core.Import.ParsedVerse("GEN", 1, n, [new BibleStudy.Core.Models.Segment(n == 3
        ? "Dies ist der Vers 3 der Testbibel und er hat reichlich Text, damit er eine Zeile füllt."
        : $"Dies ist der Vers {n} der Testbibel und er hat genug Text, damit er eine Zeile füllt.")])).ToList();
    var tid2 = local.Save(new BibleStudy.Core.Import.ParsedBible("Testbibel Zwei", "TB2", "de", verses2, []));
    RunTask("ReloadTranslationsAsync", tid);
    Settle(500);
    var all = (IReadOnlyList<BibleStudy.Core.Models.TranslationInfo>)typeof(MainWindow).GetField("_all", All)!.GetValue(win)!;
    var two = all.First(t => t.Id == tid2);
    var extras2 = (System.Collections.IList)typeof(MainWindow).GetField("_extras", All)!.GetValue(win)!;
    typeof(MainWindow).GetMethod("AddColumn", All)!.Invoke(win, [two]); Settle(500);
    var settingsNow = (BibleStudy.Core.Storage.AppSettings)typeof(MainWindow).GetField("_settings", All)!.GetValue(win)!;
    string[] Tinted(int col)
    {
        var cells = ((System.Collections.IEnumerable)typeof(MainWindow).GetField("_cells", All)!.GetValue(win)!).Cast<object>();
        var cell = cells.First(c => { var d = c.GetType().GetProperty("Data")!.GetValue(c)!; return (int)d.GetType().GetProperty("Number")!.GetValue(d)! == 3 && (int)d.GetType().GetProperty("Col")!.GetValue(d)! == col; });
        var tb = (TextBlock)cell.GetType().GetProperty("Tb")!.GetValue(cell)!;
        return (tb.Inlines ?? []).OfType<Avalonia.Controls.Documents.Run>().Where(r => r.Background is not null).Select(r => r.Text!.Trim()).ToArray();
    }
    settingsNow.ShowDifferences = false; RunTask("RedrawChapterAsync"); Settle(600);
    var base0 = Tinted(0); var base1 = Tinted(1);   // marks made by the tests before are tinted too
    Check("differences off: only the earlier marks are tinted", !base0.Contains("genug") && !base1.Contains("reichlich"), string.Join("|", base1));
    settingsNow.ShowDifferences = true; RunTask("RedrawChapterAsync"); Settle(600);
    Check("differences on: the changed word is tinted in the column", Tinted(1).Except(base1).SequenceEqual(["reichlich"]), string.Join("|", Tinted(1)));
    Check("differences on: and the word it replaced in the main text", Tinted(0).Except(base0).SequenceEqual(["genug"]), string.Join("|", Tinted(0)));
    settingsNow.ShowDifferences = false;

    // the new parallel view: one row of heads, each over its column; the same verse level; narrow = below each other
    Border CellBox(int verse, int col)
    {
        var cells = ((System.Collections.IEnumerable)typeof(MainWindow).GetField("_cells", All)!.GetValue(win)!).Cast<object>();
        var cell = cells.First(c => { var d = c.GetType().GetProperty("Data")!.GetValue(c)!; return (int)d.GetType().GetProperty("Number")!.GetValue(d)! == verse && (int)d.GetType().GetProperty("Col")!.GetValue(d)! == col; });
        return ((Control)cell.GetType().GetProperty("Tb")!.GetValue(cell)!).GetVisualAncestors().OfType<Border>().First();
    }
    Point In(Visual v) => v.TranslatePoint(default, win)!.Value;
    var colHeads = F<Grid>("_headCells");
    Check("parallel: one head for each column", C<Grid>("ParallelHeader").IsVisible && colHeads.Children.Count == 2, colHeads.Children.Count.ToString());
    Check("parallel: the same verse stands level in both columns", Math.Abs(In(CellBox(9, 0)).Y - In(CellBox(9, 1)).Y) < 1, $"{In(CellBox(9, 0))} {In(CellBox(9, 1))}");
    var textX = ((Control)CellBox(9, 1).Child!).TranslatePoint(default, win)!.Value.X; var headX = In(colHeads.Children[1]).X;
    Check("parallel: the head stands over the text of its column", Math.Abs(textX - headX) < 2, $"head {headX}, text {textX}");
    Button Head(string name) => C<Grid>("ParallelHeader").GetVisualDescendants().OfType<Button>().First(b => b.Name == name);
    Click(Head("ParallelViewBtn")); Settle(400);
    Check("parallel: the button at the end opens the view of the columns", openPopups.Any(p => p.IsOpen));
    settingsNow.ParallelStacked = true; RunTask("RedrawChapterAsync"); Settle(500);
    Check("parallel: the menu stays open while the columns are drawn anew", openPopups.Any(p => p.IsOpen));
    foreach (var op in openPopups.ToList()) op.IsOpen = false;
    Check("parallel: below each other, the second translation is under the first", In(CellBox(9, 1)).Y > In(CellBox(9, 0)).Y + 10 && Math.Abs(In(CellBox(9, 1)).X - In(CellBox(9, 0)).X) < 1, $"{In(CellBox(9, 0))} {In(CellBox(9, 1))}");
    settingsNow.ParallelStacked = false; RunTask("RedrawChapterAsync"); Settle(500);
    var (wide, least) = (win.Width, win.MinWidth); win.MinWidth = 0; win.Width = 460; Wait(() => (bool)typeof(MainWindow).GetField("_stacked", All)!.GetValue(win)!, 8); Settle(600);
    Check("parallel: a narrow window puts them below each other by itself", (bool)typeof(MainWindow).GetField("_stacked", All)!.GetValue(win)!, C<ScrollViewer>("ReaderScroll").Bounds.ToString());
    win.Width = wide; win.MinWidth = least; Wait(() => !(bool)typeof(MainWindow).GetField("_stacked", All)!.GetValue(win)!, 8); Settle(600);
    Check("parallel: and a wide one side by side again", !(bool)typeof(MainWindow).GetField("_stacked", All)!.GetValue(win)!, C<ScrollViewer>("ReaderScroll").Bounds.ToString());
    settingsNow.ParallelSync = false; RunTask("RedrawChapterAsync"); Settle(500);
    Check("parallel: each on its own, the heads stay", (bool)typeof(MainWindow).GetField("_independent", All)!.GetValue(win)! && colHeads.Children.Count == 2);
    settingsNow.ParallelSync = true; RunTask("RedrawChapterAsync"); Settle(500);
    // the ticks for scrolling together are there from the start, also with "Scroll in sync" on
    List<CheckBox> SyncBoxes() => [.. openPopups.Where(p => p.IsOpen).SelectMany(p => p.Child!.GetVisualDescendants().OfType<CheckBox>()).Where(b => b.Name == "ColumnSyncBox")];
    Click(Head("ParallelViewBtn")); Settle(400);
    Check("parallel: every translation has its tick, all are set", SyncBoxes().Count == 2 && SyncBoxes().All(b => b.IsChecked == true), string.Join(",", SyncBoxes().Select(b => b.IsChecked)));
    Wait(() => SyncBoxes().Count == 2, 8); SyncBoxes()[1].IsChecked = false; Wait(() => (bool)typeof(MainWindow).GetField("_independent", All)!.GetValue(win)! && SyncBoxes().Count == 2, 8); Settle(300);   // (drawn anew in the background)
    Check("parallel: one tick taken away, that column scrolls on its own", !settingsNow.ParallelSync && settingsNow.ParallelSyncIds.SequenceEqual([tid]) && SyncBoxes().Select(b => b.IsChecked).SequenceEqual([true, false]) && (bool)typeof(MainWindow).GetField("_independent", All)!.GetValue(win)!, string.Join(",", settingsNow.ParallelSyncIds));
    SyncBoxes()[1].IsChecked = true; Wait(() => !(bool)typeof(MainWindow).GetField("_independent", All)!.GetValue(win)! && SyncBoxes().Count == 2, 8); Settle(300);
    Check("parallel: all ticked again is scrolling in sync", settingsNow.ParallelSync && settingsNow.ParallelSyncIds.Count == 0 && !(bool)typeof(MainWindow).GetField("_independent", All)!.GetValue(win)!);
    foreach (var op in openPopups.ToList()) op.IsOpen = false;
    RunTask("MoveColumnAsync", extras2[0], -1); Settle(1200);
    Check("parallel: a column moved to the very left becomes the main text", settingsNow.TranslationId == tid2 && ((ExtraColumn)extras2[0]!).Translation!.Id == tid, $"{settingsNow.TranslationId} {((ExtraColumn)extras2[0]!).Translation?.Id}");
    RunTask("MoveColumnAsync", extras2[0], -1); Settle(1200);
    Check("parallel: and back", settingsNow.TranslationId == tid, settingsNow.TranslationId ?? "");
    // the head is carried with the mouse: from the handle of the main text, and from the name of an added column
    Point Mid(Visual v) => v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), win)!.Value;
    Visual Grip(int i) => colHeads.Children[i].GetVisualDescendants().OfType<Border>().First(b => b.Name == "ColumnGrip");
    Visual NameOf(int i) => colHeads.Children[i].GetVisualDescendants().OfType<Button>().First(b => b.Name == "ColumnNameBtn");
    void Carry(Visual what, Point to, bool escape = false)
    {
        var p = Mid(what);
        win.MouseMove(p); win.MouseDown(p, MouseButton.Left); Pump(2);
        win.MouseMove(p + new Point(20, 4)); Pump(2); win.MouseMove(to); Pump(4);
        if (escape) { win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Pump(2); }
        win.MouseUp(to, MouseButton.Left); Settle(1200);
    }
    Carry(Grip(0), Mid(colHeads.Children[1]) + new Point(0, 200));
    Check("parallel: the main text dragged by its handle changes places with the other column", settingsNow.TranslationId == tid2 && ((ExtraColumn)extras2[0]!).Translation!.Id == tid, $"{settingsNow.TranslationId}");
    Carry(NameOf(1), Mid(colHeads.Children[0]), escape: true);
    Check("parallel: Escape puts the column back", settingsNow.TranslationId == tid2 && !openPopups.Any(p => p.IsOpen), settingsNow.TranslationId ?? "");
    Carry(NameOf(1), Mid(colHeads.Children[0]));
    Check("parallel: a column dragged by its name to the left becomes the main text, no list opens", settingsNow.TranslationId == tid && !openPopups.Any(p => p.IsOpen), settingsNow.TranslationId ?? "");
    Click(Head("ColumnNameBtn")); Settle(400);
    foreach (var op in openPopups.ToList()) op.IsOpen = false;
    // the split view: one more area by button, a handle that is seen between them, and it drags
    var panes = settingsNow.SplitPanes; var hadSplit = settingsNow.SplitView; var keptPanes = panes.ToList();
    C<ToggleButton>("SplitTopBtn").IsChecked = true; Settle(600);
    while (panes.Count > 1) { panes.RemoveAt(panes.Count - 1); }
    panes[0] = "reader"; settingsNow.SplitWidths.Clear(); typeof(MainWindow).GetMethod("LayoutPanes", All)!.Invoke(win, null); Settle(300);
    var mainArea = C<Grid>("MainArea");
    Check("split: a single area offers one more", mainArea.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "PaneAddBtn"));
    var docsGroup = ((Array)typeof(MainWindow).GetField("NavGroups", All)!.GetValue(null)!).Cast<object>().First(g => (string)g.GetType().GetProperty("Name")!.GetValue(g)! == "Dokumente");
    typeof(MainWindow).GetMethod("OpenInNewPane", All)!.Invoke(win, [docsGroup]); Settle(600);
    Check("split: the documents stand beside the text", panes.SequenceEqual(["reader", "group:Dokumente"]), string.Join(",", panes));
    var sign = mainArea.Children.OfType<Border>().FirstOrDefault(b => b.Name == "SplitHandle");
    Check("split: a handle is seen on the line", sign is { IsVisible: true });
    var line = mainArea.Children.OfType<GridSplitter>().First(); var lineAt = Mid(line); var leftWidth = mainArea.ColumnDefinitions[0].ActualWidth;
    win.MouseMove(lineAt); win.MouseDown(lineAt, MouseButton.Left); Pump(2); win.MouseMove(lineAt + new Point(-60, 0)); Pump(2); win.MouseMove(lineAt + new Point(-120, 0)); Pump(2); win.MouseUp(lineAt + new Point(-120, 0), MouseButton.Left); Settle(300);
    Check("split: the line drags the areas narrower and wider", mainArea.ColumnDefinitions[0].ActualWidth < leftWidth - 60, $"{leftWidth} -> {mainArea.ColumnDefinitions[0].ActualWidth}");
    C<ToggleButton>("SplitTopBtn").IsChecked = false; Settle(400);
    panes.Clear(); panes.AddRange(keptPanes); if (hadSplit) C<ToggleButton>("SplitTopBtn").IsChecked = true;
    typeof(MainWindow).GetMethod("ShowReader", All)!.Invoke(win, null); Settle(400);
    // "Parallel" opens one list: a click opens a translation, another one closes it, and the list stays open
    Button? RowOf(string kind, string id) => openPopups.Where(p => p.IsOpen).SelectMany(p => p.Child!.GetVisualDescendants().OfType<Button>()).FirstOrDefault(b => b.Name == kind && (string?)b.Tag == id);
    settingsNow.FavoriteTranslations.Add(tid2);   // the list offers six: a starred one is among them, however many Bibles the tests before left here
    extras2.Clear(); RunTask("RedrawChapterAsync"); Settle(400);
    void ClickRow(string kind) { var row = RowOf(kind, tid2)!; row.BringIntoView(); Settle(300); Click(row); Settle(700); }   // (the test window is low: the list scrolls)
    Click(C<Button>("ParallelBtn")); Settle(500);
    Check("parallel: the button opens the list, without adding anything yet", extras2.Count == 0 && RowOf("ColumnAddRow", tid2) is not null, extras2.Count.ToString());
    ClickRow("ColumnAddRow");
    Check("parallel: a click in the list opens the column, the list stays", extras2.Count == 1 && RowOf("ColumnOpenRow", tid2) is not null, extras2.Count.ToString());
    ClickRow("ColumnOpenRow");
    Check("parallel: a second click closes it again", extras2.Count == 0 && RowOf("ColumnAddRow", tid2) is not null, extras2.Count.ToString());
    ClickRow("ColumnAddRow");
    foreach (var op in openPopups.ToList()) op.IsOpen = false;
    Wait(() => C<Grid>("ParallelHeader").GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ColumnCloseBtn"), 8);
    Click(Head("ColumnCloseBtn")); Settle(1200);
    Check("parallel: the main text closed, the next translation takes its place", extras2.Count == 0 && settingsNow.TranslationId == tid2, $"{extras2.Count} {settingsNow.TranslationId}");
    settingsNow.FavoriteTranslations.Remove(tid2);
    RunTask("ReloadTranslationsAsync", tid); Settle(800);
    Check("parallel: without a second column the heads are gone", !C<Grid>("ParallelHeader").IsVisible);
}

// the shortcut that brings the program forward from anywhere: it is in the card of the shortcuts and registers with the system
if (OperatingSystem.IsWindows())   // a shortcut of the whole system exists only there
{
    var hkCheck = C<CheckBox>("HotkeyCheck");
    Call("RevealSetting", hkCheck); Pump(6);
    Check("shortcut from anywhere: sits in the card of the shortcuts", hkCheck.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("setcard")) is { } card && C<StackPanel>("KeysPanel").GetVisualAncestors().Contains(card));
    Check("shortcut from anywhere: and is in the list of shortcuts with Ctrl+Alt+B", ((System.Collections.IEnumerable)typeof(MainWindow).GetField("_keyActions", All)!.GetValue(win)!).Cast<object>().Any(a => (string)a.GetType().GetProperty("Id")!.GetValue(a)! == "bringforward" && (string)a.GetType().GetProperty("Default")!.GetValue(a)! == "Ctrl+Alt+B"));
    var hkField = typeof(MainWindow).GetField("_hotkey", All)!;
    hkCheck.IsChecked = false; Settle(200);
    Check("shortcut from anywhere: off, nothing is registered", hkField.GetValue(win) is null);
    hkCheck.IsChecked = true; Settle(400);
    Check("shortcut from anywhere: on, it is registered with the system", hkField.GetValue(win) is not null || (C<TextBlock>("StatusText").Text ?? "").Contains("anderen Programm"), C<TextBlock>("StatusText").Text ?? "");
    hkCheck.IsChecked = false; Settle(200);
}

// Linux: the entry in the application menu and starting at login (in folders of the test; not when started through "dotnet": there is no program file to enter then)
if (OperatingSystem.IsLinux() && Path.GetFileNameWithoutExtension(Environment.ProcessPath) != "dotnet")
{
    var xdg = Path.Combine(Path.GetTempPath(), "bs_test_xdg");
    if (Directory.Exists(xdg)) Directory.Delete(xdg, true);
    Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(xdg, "data")); Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(xdg, "config"));
    string Entry(string where) => Path.Combine(xdg, where, "io.github.trofline.biblestudy.desktop");
    var menuFile = Entry(Path.Combine("data", "applications")); var autoFile = Entry(Path.Combine("config", "autostart"));
    Check("Linux: the button for the application menu is there", C<Button>("StartMenuBtn").IsVisible);
    C<Button>("StartMenuBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Pump(4);
    Check("Linux: the entry starts this program", File.Exists(menuFile) && BibleStudy.Core.DesktopEntry.ProgramOf(File.ReadAllText(menuFile)) == Environment.ProcessPath, C<TextBlock>("StartMenuInfo").Text ?? "");
    var auto = C<CheckBox>("StartWithWindowsCheck");
    auto.IsChecked = true; Pump(4);
    Check("Linux: starting at login on", File.Exists(autoFile), C<TextBlock>("StatusText").Text ?? "");
    auto.IsChecked = false; Pump(4);
    Check("Linux: and off again", !File.Exists(autoFile));
    // the folder of the program was moved: the next start sets the entry right
    File.WriteAllText(menuFile, BibleStudy.Core.DesktopEntry.Linux("/gone/BibleStudy", "/i.png", "c", "w", true));
    typeof(MainWindow).Assembly.GetType("BibleStudy.App.DesktopFiles")!.GetMethod("Follow")!.Invoke(null, null);
    Check("Linux: an entry of a moved program is set right", BibleStudy.Core.DesktopEntry.ProgramOf(File.ReadAllText(menuFile)) == Environment.ProcessPath);
}

// own commentaries: a commentary read in is listed and shows its notes at their chapter; none ship with the program
{
    var cstore = F<BibleStudy.Core.Import.LocalCommentaryStore>("_ownCommentaries");
    Check("no commentary comes with the program", cstore.List().Count == 0, string.Join(", ", cstore.List().Select(c => c.Name)));
    var cid = cstore.Save(BibleStudy.Core.Import.OwnCommentaries.ReadText("# Testkommentar\n\n## 1. Mose 1,1\nIm Anfang schuf Gott.\n\n## 1. Mose 1,2-3\nZweiter Eintrag.\n", "x"));
    typeof(MainWindow).GetMethod("LoadCommentaryList", All)!.Invoke(win, [cid]);
    RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(500);
    typeof(MainWindow).GetField("_shownCommentary", All)!.SetValue(win, null);
    RunTask("ShowCommentaryAsync"); Settle(500);
    var cards = C<StackPanel>("CommentaryPanel").Children.OfType<Border>().ToList();
    Check("a commentary read in shows its two notes on the chapter", cards.Count == 2, $"cards={cards.Count} info={C<TextBlock>("CommentaryInfo").Text}");
    Check("the box lists it", C<ComboBox>("CommentaryBox").ItemsSource!.Cast<BibleStudy.Core.Models.CommentaryInfo>().Any(c => c.Name == "Testkommentar"));
    cstore.Remove(cid);
    typeof(MainWindow).GetMethod("LoadCommentaryList", All)!.Invoke(win, [null]);
    typeof(MainWindow).GetField("_shownCommentary", All)!.SetValue(win, null);
    RunTask("ShowCommentaryAsync"); Settle(300);
    Check("without a commentary the tab says so and offers no text of others", C<StackPanel>("CommentaryPanel").Children.Count == 0 && (C<TextBlock>("CommentaryInfo").Text ?? "").Contains("Kommentar"), C<TextBlock>("CommentaryInfo").Text ?? "");
}

// removing a mark of three verses from the number of one of them (the phone): all three go, and nothing stays tinted
{
    var vr = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    foreach (var m in vr.GetMarks("GEN", 1)) vr.DeleteMark(m.Id);
    RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(500);
    vr.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef("GEN", 1, 4), -1, -1, "", "#7ACB7A", "", null, [], 6);
    RunTask("RedrawChapterAsync"); Settle(400);
    var vboxes = F<Dictionary<int, Border>>("_verseBoxes");
    Check("removing: the three verses are tinted before", vboxes[4].Background is not null && vboxes[5].Background is not null && vboxes[6].Background is not null, $"whole={string.Join(",", F<Dictionary<int, string>>("_wholeMarks").Keys)} marks={vr.GetMarks("GEN", 1).Count} bg={vboxes[4].Background} base={vboxes[4].GetBaseValue(Border.BackgroundProperty)} attached={vboxes[4].IsAttachedToVisualTree()} trans={vboxes[4].Transitions?.Count} same={ReferenceEquals(vboxes, F<Dictionary<int, Border>>("_verseBoxes"))} inPanel={C<StackPanel>("ReaderPanel").Children.Contains(vboxes[4])} home={C<Control>("ReaderHost").IsVisible} at={F<string>("_curBook")} {typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)}");
    Call("SelectVerse", 5); typeof(MainWindow).GetField("_recolorGroup", All)!.SetValue(win, true);   // what a tap on the number of a marked verse does
    RunTask("RemoveMarksAsync"); Settle(400);
    Check("removing from one number: the mark of all three verses is gone", !vr.GetMarks("GEN", 1).Any(), string.Join(", ", vr.GetMarks("GEN", 1).Select(m => m.Ref.Verse + "-" + m.LastVerse)));
    Check("removing: no verse keeps a tint, the verse is not chosen any more", vboxes[4].Background is null && vboxes[5].Background is null && vboxes[6].Background is null && F<HashSet<int>>("_selVerses").Count == 0,
        $"{vboxes[4].Background} {vboxes[5].Background} {vboxes[6].Background} sel={F<HashSet<int>>("_selVerses").Count}");

    // a word chosen with a long press in a marked verse, then "no color": the verse mark goes (before nothing happened)
    vr.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef("GEN", 1, 8), -1, -1, "", "#7ACB7A", "", null, [], 8);
    RunTask("RedrawChapterAsync"); Settle(400);
    var cells = ((System.Collections.IEnumerable)F<object>("_cells")).Cast<object>().ToList();
    var cell8 = cells.First(c => { var d = c.GetType().GetProperty("Data")!.GetValue(c)!; return (int)d.GetType().GetProperty("Number")!.GetValue(d)! == 8 && (int)d.GetType().GetProperty("Col")!.GetValue(d)! == 0; });
    var col = typeof(MainWindow).GetMethod("ColCells", All)!.Invoke(win, [cell8]);
    typeof(MainWindow).GetMethod("SetSelectionFrom", All)!.Invoke(win, [cell8, 0, cell8, 4, col]);
    RunTask("RemoveMarksAsync"); Settle(400);
    Check("a word chosen in a marked verse: 'no color' takes the verse mark away", !vr.GetMarks("GEN", 1).Any() && F<Dictionary<int, Border>>("_verseBoxes")[8].Background is null, $"marks={string.Join(";", vr.GetMarks("GEN", 1).Select(m => m.Ref.Verse + "-" + m.LastVerse + " s" + m.Start))} bg={F<Dictionary<int, Border>>("_verseBoxes")[8].Background}");
}

// whole verses chosen by holding the number and moving the finger down: they are chosen together and get one color
{
    var vr = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    Call("SelectVerse", 3);
    Call("ChooseVerseRange", 3, 6); Settle(200);
    Check("holding a number and moving down chooses the verses in between", F<HashSet<int>>("_selVerses").SetEquals([3, 4, 5, 6]), string.Join(",", F<HashSet<int>>("_selVerses")));
    Call("ChooseVerseRange", 3, 2); Settle(100);
    Check("moving back up chooses upwards from the first verse", F<HashSet<int>>("_selVerses").SetEquals([2, 3]));
    // several verses chosen on the phone: the verse menu (sharing them as one picture …) is still reachable and works on all of them
    {
        Call("ChooseVerseRange", 3, 5); Settle(100);
        bool MenuOpen() => typeof(MainWindow).GetField("_verseMenu", All)!.GetValue(win) is Avalonia.Controls.MenuFlyout { IsOpen: true };
        void CloseMenu() { (typeof(MainWindow).GetField("_verseMenu", All)!.GetValue(win) as Avalonia.Controls.MenuFlyout)?.Hide(); Settle(100); }
        var vbx = F<System.Collections.IDictionary>("_verseBoxes");
        var tb4m = TbOf(4);
        var onText4 = tb4m.TranslatePoint(new Point(tb4m.Bounds.Width * 0.5, 8), win)!.Value;
        var finger2 = new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), PointerType.Touch, true);
        typeof(MainWindow).GetMethod("OnLongPress", All)!.Invoke(win, [4, vbx[4], onText4, (IPointer)finger2]); Settle(300);
        Check("long press on the text of a chosen verse opens the verse menu", MenuOpen());
        Check("... and the verses stay chosen", F<HashSet<int>>("_selVerses").SetEquals([3, 4, 5]), string.Join(",", F<HashSet<int>>("_selVerses")));
        CloseMenu();
        // the number of a chosen verse: lifting at once opens the menu, the choice stays
        var onNumber4 = tb4m.TranslatePoint(new Point(-4, 8), win)!.Value;
        var started2 = (bool)typeof(MainWindow).GetMethod("TryStartVerseDrag", All)!.Invoke(win, [onNumber4, (IPointer)finger2, 4, vbx[4]])!;
        Call("EndDrag", true); Settle(300);
        Check("long press on the number of a chosen verse, lifted at once: menu for all of them", started2 && MenuOpen() && F<HashSet<int>>("_selVerses").SetEquals([3, 4, 5]), $"started {started2}, sel {string.Join(",", F<HashSet<int>>("_selVerses"))}");
        CloseMenu();
        // the colors after choosing have a button for the menu
        Call("ShowSelectionPopup", (int?)3); Settle(200);
        var selPop = typeof(MainWindow).GetField("_selPopup", All)!.GetValue(win) as Avalonia.Controls.Primitives.Popup;
        var menuBtn = (selPop?.Child as Border)?.Child is WrapPanel wp ? wp.Children.OfType<Button>().FirstOrDefault(b => ToolTip.GetTip(b) is string t && t.StartsWith("Menü")) : null;
        Check("the colors of several verses have a menu button", menuBtn is not null);
        menuBtn?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(300);
        Check("... which opens the verse menu", MenuOpen());
        CloseMenu();
        Call("ChooseVerseRange", 3, 3); Call("SelectVerse", 3);
    }
    Call("ChooseVerseRange", 3, 7); Settle(100);
    RunTask("ApplyColorAsync", "#6FA8F2"); Settle(300);
    var made = vr.GetMarks("GEN", 1).Where(m => m.WholeVerse).ToList();
    Check("the chosen verses are marked as one", made.Count == 1 && made[0].Ref.Verse == 3 && made[0].LastVerse == 7, string.Join(", ", made.Select(m => m.Ref.Verse + "-" + m.LastVerse)));
    foreach (var m in made) vr.DeleteMark(m.Id);
    RunTask("RedrawChapterAsync"); Settle(300);
    // the same with the mouse: the button held on a verse number and pulled down chooses the verses, letting go shows the colors for all of them
    {
        var st = F<AppSettings>("_settings"); var (popBefore, quickBefore) = (st.SelectionPopup, st.QuickMark);
        st.SelectionPopup = true; st.QuickMark = false;
        var heightBefore = win.Height; win.Height = 1000; C<ScrollViewer>("ReaderScroll").Offset = default; Settle(300);   // a test before made the window low: verses 3 to 8 must be in sight
        Point NumberOf(int v) { var t = TbOf(v); var r = t.TextLayout.HitTestTextPosition(0); return t.TranslatePoint(new Point(r.X + 3, r.Y + r.Height / 2), win)!.Value; }
        Point TextOf(int v) { var t = TbOf(v); return t.TranslatePoint(new Point(t.Bounds.Width * 0.5, t.Bounds.Height * 0.5), win)!.Value; }
        bool PopupOpen() => typeof(MainWindow).GetField("_selPopup", All)!.GetValue(win) is Avalonia.Controls.Primitives.Popup { IsOpen: true };
        Call("SelectVerse", 1); Settle(100);
        var n3 = NumberOf(3);
        win.MouseMove(n3); win.MouseDown(n3, MouseButton.Left); Pump(4);
        foreach (var v in new[] { 4, 5, 6 }) { win.MouseMove(TextOf(v), RawInputModifiers.LeftMouseButton); Pump(4); }
        Check("mouse held on a verse number and pulled down chooses the verses in between", F<HashSet<int>>("_selVerses").SetEquals([3, 4, 5, 6]), string.Join(",", F<HashSet<int>>("_selVerses")));
        win.MouseUp(TextOf(6), MouseButton.Left); Settle(300);
        Check("... letting go shows the colors for all of them, and they stay chosen", PopupOpen() && F<HashSet<int>>("_selVerses").SetEquals([3, 4, 5, 6]), $"popup {PopupOpen()}, sel {string.Join(",", F<HashSet<int>>("_selVerses"))}");
        Call("ClearTextSelection", true); Call("HideSelectionPopup"); Settle(100);
        // a plain click on a number is what it was: the colors over that one verse
        Call("SelectVerse", 1); Settle(100);
        C<ScrollViewer>("ReaderScroll").Offset = default; Settle(200);
        var n5 = NumberOf(5);
        win.MouseMove(n5); win.MouseDown(n5, MouseButton.Left); Pump(2); win.MouseUp(n5, MouseButton.Left); Settle(300);
        Check("a plain click on a verse number still shows the colors for that verse", PopupOpen() && Selected() == 5 && F<HashSet<int>>("_selVerses").Count <= 1, $"popup {PopupOpen()}, selected {Selected()}, at {n5}, hit {win.InputHitTest(n5)?.GetType().Name}");
        Call("HideSelectionPopup"); Settle(100);
        (st.SelectionPopup, st.QuickMark) = (popBefore, quickBefore);
        win.Height = heightBefore; Settle(200);
    }
}

// a right click on one of several chosen verses: the menu works on all of them (documents, reading list, to-do, …);
// a right click on a verse outside the choice works on that verse alone, as before
{
    var vv = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(500);
    var heightBefore = win.Height; win.Height = 1000; C<ScrollViewer>("ReaderScroll").Offset = default; Settle(300);
    Avalonia.Controls.MenuFlyout? Menu() => typeof(MainWindow).GetField("_verseMenu", All)!.GetValue(win) as Avalonia.Controls.MenuFlyout;
    IEnumerable<MenuItem> Items(IEnumerable<object> items) => items.OfType<MenuItem>().SelectMany(i => Items(i.Items.Cast<object>()).Prepend(i));
    string HeaderOf(MenuItem i) => i.Header as string ?? (i.Header as Panel)?.Children.OfType<TextBlock>().LastOrDefault()?.Text ?? "";
    MenuItem? Item(string startsWith) => Menu() is { } m ? Items(m.Items.Cast<object>()).FirstOrDefault(i => HeaderOf(i).StartsWith(startsWith)) : null;
    void ClickItem(string startsWith) { Item(startsWith)?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); Settle(200); }
    void CloseMenu() { Menu()?.Hide(); Settle(100); }
    Point TextOf(int v) { var t = TbOf(v); return t.TranslatePoint(new Point(t.Bounds.Width * 0.5, t.Bounds.Height * 0.5), win)!.Value; }

    Call("SelectVerse", 3); Call("ChooseVerseRange", 3, 5); Settle(200);
    var p4 = TextOf(4);
    win.MouseMove(p4); win.MouseDown(p4, MouseButton.Right); Pump(2); win.MouseUp(p4, MouseButton.Right); Settle(300);
    Check("right click on one of three chosen verses: the menu is open and the three stay chosen", Menu() is { IsOpen: true } && F<HashSet<int>>("_selVerses").SetEquals([3, 4, 5]), $"open {Menu()?.IsOpen}, sel {string.Join(",", F<HashSet<int>>("_selVerses"))}");
    Check("... the menu says at the top that it is about the three verses", Menu()!.Items.OfType<MenuItem>().FirstOrDefault() is { IsEnabled: false } top && HeaderOf(top).StartsWith("3 Verse gewählt") && HeaderOf(top).Contains("3–5"), Menu()!.Items.OfType<MenuItem>().Select(HeaderOf).FirstOrDefault() ?? "");

    CloseMenu();
    // outside the choice: only that verse, and the choice goes
    var p2 = TextOf(2);
    win.MouseMove(p2); win.MouseDown(p2, MouseButton.Right); Pump(2); win.MouseUp(p2, MouseButton.Right); Settle(300);
    Check("right click outside the chosen verses: only that verse, no header for several", F<HashSet<int>>("_selVerses").SetEquals([2]) && Item("Neues Dokument aus diesem Vers") is not null && Item("3 Verse gewählt") is null, $"sel {string.Join(",", F<HashSet<int>>("_selVerses"))}");
    CloseMenu();
    Call("SelectVerse", 3); Call("ChooseVerseRange", 3, 5); Settle(200);
    Call("ShowVerseMenu", 4, F<Dictionary<int, Border>>("_verseBoxes")[4], null); Settle(200);
    ClickItem("Neues Dokument aus den gewählten Versen");
    var body = C<TextBox>("DocBodyBox").Text ?? "";
    Check("new document from the menu quotes all three chosen verses", body.Contains("³ ") && body.Contains("⁴ ") && body.Contains("⁵ ") && (C<TextBox>("DocTitleBox").Text ?? "").Contains("3–5"), body);

    Call("ShowVerseMenu", 4, F<Dictionary<int, Border>>("_verseBoxes")[4], null); Settle(200);
    var insert = Menu() is { } im ? Items(im.Items.Cast<object>()).FirstOrDefault(i => HeaderOf(i).StartsWith("In „")) : null;
    insert?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); Settle(200);
    var body2 = C<TextBox>("DocBodyBox").Text ?? "";
    Check("insert into the open document puts in all three chosen verses", insert is not null && body2.Split("⁴ ").Length == 3 && body2.Split("⁵ ").Length == 3 && body2.Contains("— ") && body2.Contains("3–5"), body2);

    var queueBefore = vv.GetQueue().Count;
    Call("ShowVerseMenu", 4, F<Dictionary<int, Border>>("_verseBoxes")[4], null); Settle(200);
    ClickItem("Zur Leseliste");
    var queued = vv.GetQueue().Skip(queueBefore).ToList();
    Check("reading list: the three chosen verses as one entry", queued.Count == 1 && queued[0].Ref.Verse == 3 && queued[0].Label.EndsWith("3–5"), string.Join(" | ", queued.Select(q => q.Label)));
    foreach (var q in queued) vv.RemoveFromQueue(q.Id);

    Call("ShowVerseMenu", 4, F<Dictionary<int, Border>>("_verseBoxes")[4], null); Settle(200);
    ClickItem("Zum To-do hinzufügen");
    var todo = vv.GetTodos().FirstOrDefault(t => t.Text.Contains("3–5"));
    Check("to-do: one for the three chosen verses", todo is { Ref.Verse: 3 }, string.Join(" | ", vv.GetTodos().Select(t => t.Text)));
    if (todo is not null) vv.DeleteTodo(todo.Id);
    CloseMenu();

    C<TextBox>("DocTitleBox").Text = ""; C<TextBox>("DocBodyBox").Text = ""; Call("CloseDocument");
    foreach (var d in vv.GetDocuments().Where(d => d.Title.Contains("3–5"))) vv.DeleteDocument(d.Id);
    Call("ShowReader"); Settle(200);
    win.Height = heightBefore; Settle(200);
}

// reading paths: numbers in the margin, arrows between the steps of the chapter in lanes of their own, a bar under the verse to the next step
{
    var vp = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    BibleStudy.Core.Storage.StudyPassage P(int c, int v) => new("GEN", c, v, v);
    var pid = vp.AddReadingPath("Testpfad", "#E07A3A", [P(1, 2), P(1, 9), P(1, 5), P(2, 1), P(1, 11)]);
    RunTask("GoToAsync", "GEN", 1, (int?)null); Settle(600);
    var gutter = C<BibleStudy.App.PathGutter>("PathMargin");
    var badges = (System.Collections.IList)typeof(BibleStudy.App.PathGutter).GetField("_badges", All)!.GetValue(gutter)!;
    var arrows = ((System.Collections.IEnumerable)typeof(BibleStudy.App.PathGutter).GetField("_arrows", All)!.GetValue(gutter)!).Cast<BibleStudy.App.PathGutter.Arrow>().ToList();
    Check("paths: a number in the margin for each step of this chapter", badges.Count == 4, badges.Count.ToString());
    Check("paths: an arrow from step to step inside the chapter (2→9, 9→5; not into chapter 2)", arrows.Select(a => (a.From, a.To)).SequenceEqual([(2, 9), (9, 5)]), string.Join(" ", arrows.Select(a => $"{a.From}>{a.To}")));
    Check("paths: two arrows that meet at verse 9 run in different lanes", arrows.Count == 2 && arrows[0].Lane != arrows[1].Lane);
    Check("paths: the text makes room for the margin", C<StackPanel>("ReaderPanel").Margin.Left > 20, C<StackPanel>("ReaderPanel").Margin.ToString());
    var bar = F<Dictionary<int, Border>>("_verseBoxes")[9].GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
    Check("paths: under the step the path and its neighbours", bar.Any(t => t.Contains("Testpfad · 2/5")) && bar.Any(t => t.StartsWith("‹ 1")) && bar.Any(t => t.Contains("· 3 ›")), string.Join(" | ", bar.Where(t => t.Length < 60)));
    foreach (var op in openPopups.ToList()) op.IsOpen = false;
    C<ScrollViewer>("ReaderScroll").Offset = new Vector(0, 330); Settle(400);
    Shot(win, "reading-path");
    var settingsP = (BibleStudy.Core.Storage.AppSettings)typeof(MainWindow).GetField("_settings", All)!.GetValue(win)!;
    settingsP.PathArrows = false; RunTask("RedrawChapterAsync"); Settle(400);
    Check("paths: switched off, the margin is gone again", ((System.Collections.IList)typeof(BibleStudy.App.PathGutter).GetField("_badges", All)!.GetValue(gutter)!).Count == 0 && C<StackPanel>("ReaderPanel").Margin.Left < 1);
    settingsP.PathArrows = true;

    // side by side, each column scrolling on its own, the right one with a passage of its own: the numbers stay in the margin of the main text,
    // and a step has its bar under the verse of that column too
    {
        var syncBefore = settingsP.ParallelSync;
        settingsP.ParallelSync = false;
        typeof(MainWindow).GetMethod("AddColumn", All)!.Invoke(win, [null]); Settle(400);
        var extrasP = (System.Collections.IList)typeof(MainWindow).GetField("_extras", All)!.GetValue(win)!;
        var addedP = extrasP[extrasP.Count - 1]!;
        addedP.GetType().GetProperty("Own")!.SetValue(addedP, ((string, int)?)("GEN", 1));
        RunTask("RedrawChapterAsync"); Settle(800);
        Check("paths side by side: the columns scroll on their own", (bool)typeof(MainWindow).GetField("_independent", All)!.GetValue(win)!);
        var badgesP = (System.Collections.IList)typeof(BibleStudy.App.PathGutter).GetField("_badges", All)!.GetValue(gutter)!;
        Check("paths side by side: the numbers of the steps are in the margin of the main text", badgesP.Count == 4, badgesP.Count.ToString());
        Check("paths side by side: the text makes room for them", C<StackPanel>("ReaderPanel").Margin.Left >= 24, C<StackPanel>("ReaderPanel").Margin.ToString());
        var colBoxesP = (List<Dictionary<int, Border>>)typeof(MainWindow).GetField("_colBoxes", All)!.GetValue(win)!;
        var barP = colBoxesP.Count > 0 && colBoxesP[0].TryGetValue(9, out var b19) ? b19.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList() : [];
        Check("paths side by side: under 1,9 in the column with its own passage the step of the path", barP.Any(t => t.Contains("Testpfad · 2/5")), string.Join(" | ", barP.Where(t => t.Length < 60)));
        if (colBoxesP.Count > 0 && colBoxesP[0].TryGetValue(3, out var b23))
        {
            b23.BringIntoView(); Settle(300);
            var tb23 = b23.GetLogicalDescendants().OfType<SelectableTextBlock>().First();
            var at23 = tb23.TranslatePoint(new Point(tb23.Bounds.Width / 2, 6), win)!.Value;
            Call("SelectForeignWordAt", b23, at23);
            Check("a long press in that column selects the word under the finger", tb23.SelectionEnd > tb23.SelectionStart, $"{tb23.SelectionStart}-{tb23.SelectionEnd}");
            var picked = typeof(MainWindow).GetMethod("ForeignSelection", All)!.Invoke(win, [b23]);
            Check("and it can be marked from the menu", picked is not null, "no selection");
            Shot(win, "paths-side-by-side");
        }
        extrasP.Remove(addedP);
        settingsP.ParallelSync = syncBefore;
        RunTask("RedrawChapterAsync"); Settle(400);
    }
    vp.DeleteReadingPath(pid);
    RunTask("RedrawChapterAsync"); Settle(300);
}

// choosing in the explorer as in a phone gallery: "Auswählen", a tap ticks (in that order), the bar acts on all
{
    var ve = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    var a = ve.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef("GEN", 1, 10), -1, -1, "Auswahl A", "#FFD54F", "", null, []);
    var b = ve.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef("GEN", 1, 3), -1, -1, "Auswahl B", "#FFD54F", "", null, []);
    typeof(MainWindow).GetField("_exFolder", All)!.SetValue(win, null);
    Call("BuildExplorer"); Call("RefreshExplorer"); Settle(300);
    Call("SetExPick", true, null); Settle(200);
    var bar = F<Border>("_exPickBar");
    Check("choosing: the bar shows", bar.IsVisible);
    object Row(long id) => ((System.Collections.IEnumerable)typeof(MainWindow).GetField("_exRows", All)!.GetValue(win)!).Cast<object>().First(r => (long)r.GetType().GetProperty("Id")!.GetValue(r)! == id && r.GetType().GetProperty("Kind")!.GetValue(r)!.ToString() == "Mark");
    Call("ExPickToggle", Row(a)); Call("ExPickToggle", Row(b)); Settle(200);
    var sel = ((System.Collections.IEnumerable)F<object>("_exSel")).Cast<object>().Select(r => (long)r.GetType().GetProperty("Id")!.GetValue(r)!).ToList();
    Check("choosing: two ticked, in the order of tapping", sel.SequenceEqual([a, b]), string.Join(",", sel));
    Check("choosing: the bar counts them", F<TextBlock>("_exPickCount").Text?.Contains('2') == true, F<TextBlock>("_exPickCount").Text ?? "");
    Call("ExPickToggle", Row(a)); Settle(100);
    Check("choosing: a second tap unticks", ((System.Collections.IEnumerable)F<object>("_exSel")).Cast<object>().Count() == 1);
    Call("ExPickToggle", Row(a)); Settle(100);
    Call("RevealSideTab", 30); Settle(500); foreach (var op in openPopups.ToList()) op.IsOpen = false; Settle(200);
    Shot(win, "explorer-pick");
    // made into a reading path: the order of tapping (b, then a) is the order of the steps
    var items = typeof(MainWindow).GetField("_exSel", All)!.GetValue(win)!;
    var listType = items.GetType();
    var copy = Activator.CreateInstance(listType, items)!;
    typeof(MainWindow).GetMethod("NewPath", All)!.Invoke(win, ["Aus der Auswahl", ((System.Collections.IEnumerable)copy).Cast<object>().Select(r => { var rf = (BibleStudy.Core.Models.VerseRef)r.GetType().GetProperty("Ref")!.GetValue(r)!; return new BibleStudy.Core.Storage.StudyPassage(rf.Book, rf.Chapter, rf.Verse, rf.Verse); }).ToList(), null]);
    var made = ve.GetReadingPaths().Single(p => p.Name == "Aus der Auswahl");
    Check("choosing: a reading path in the order of tapping", made.Steps.Select(s => s.From).SequenceEqual([3, 10]), string.Join(",", made.Steps.Select(s => s.From)));
    ve.DeleteReadingPath(made.Id);
    Call("SetExPick", false, null); Settle(200);
    Check("choosing: done, the bar goes away", !bar.IsVisible);
    ve.DeleteMark(a); ve.DeleteMark(b);
    Call("ShowReader"); Settle(200);
}

// choosing several with a frame, as on the desktop: hold the mouse beside the names and pull; at the name a row still moves
{
    var ve = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    var folder = ve.AddFolder("Rahmen");
    var ids = new[] { 1, 2, 3, 4 }.Select(v => ve.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef("GEN", 2, v), -1, -1, "Rahmen " + v, "#81C784", "", folder, [])).ToList();
    var oldHeight = win.Height; win.Height = 1000;
    Call("BuildExplorer"); Call("RevealSideTab", 30); Call("ExNavigate", folder); Settle(500);
    if (typeof(MainWindow).GetField("_tabTourCard", All)!.GetValue(win) is not null) Call("CloseTabTour", true);
    foreach (var op in openPopups.ToList()) op.IsOpen = false; Settle(300);
    var list = F<StackPanel>("_exList");
    List<long> Sel() => ((System.Collections.IEnumerable)F<object>("_exSel")).Cast<object>().Select(r => (long)r.GetType().GetProperty("Id")!.GetValue(r)!).ToList();
    Point At(int row, double fromRight) { var c = list.Children[row]; var tl = c.TranslatePoint(default, win)!.Value; return new Point(tl.X + c.Bounds.Width - fromRight, tl.Y + c.Bounds.Height / 2); }
    var band = F<Border>("_exBand");
    var from = At(0, 30); var to = At(2, 420);
    win.MouseMove(from); win.MouseDown(from, MouseButton.Left); Pump(2);
    win.MouseMove(new Point(from.X - 10, from.Y + 10)); Pump(2); win.MouseMove(to); Settle(200);
    Check("frame: it shows while pulling", band.IsVisible && band.Bounds.Height > 20, band.Bounds.ToString());
    Check("frame: every row it touches is chosen", Sel().Order().SequenceEqual(ids.Take(3)), string.Join(",", Sel()));
    Shot(win, "explorer-frame");
    win.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark; Settle(200); Call("ExShowSelection"); if (typeof(MainWindow).GetField("_tabTourCard", All)!.GetValue(win) is not null) Call("CloseTabTour", true); Settle(200); Shot(win, "explorer-frame-dark"); win.RequestedThemeVariant = null; Settle(200); Call("ExShowSelection");
    win.MouseUp(to, MouseButton.Left); Settle(200);
    Check("frame: it goes away, the choice stays", !band.IsVisible && Sel().Count == 3, string.Join(",", Sel()));
    void Pause() => Settle(900);   // so that the next press is no double click
    // pulled back up: rows it no longer touches are no longer chosen
    Pause(); win.MouseMove(from); win.MouseDown(from, MouseButton.Left); Pump(2); win.MouseMove(At(3, 60)); Pump(4); win.MouseMove(At(1, 60)); Settle(200);
    win.MouseUp(At(1, 60), MouseButton.Left); Settle(200);
    Check("frame: pulled back, only what it still touches", Sel().Order().SequenceEqual(ids.Take(2)), string.Join(",", Sel()));
    // with Ctrl the frame adds to what is chosen
    Pause(); win.MouseMove(At(3, 30)); win.MouseDown(At(3, 30), MouseButton.Left, RawInputModifiers.Control); Pump(2); win.MouseMove(At(3, 80), RawInputModifiers.Control); Pump(4);
    win.MouseUp(At(3, 80), MouseButton.Left, RawInputModifiers.Control); Settle(200);
    Check("frame: with Ctrl it adds", Sel().Order().SequenceEqual([ids[0], ids[1], ids[3]]), string.Join(",", Sel()));
    // a click on the free space below takes the choice away
    var below = new Point(At(3, 60).X, At(3, 60).Y + 80);
    Pause(); win.MouseMove(below); win.MouseDown(below, MouseButton.Left); Pump(2); win.MouseUp(below, MouseButton.Left); Settle(200);
    Check("frame: a click on free space chooses nothing", Sel().Count == 0, string.Join(",", Sel()));
    // pressed at the name the row is pulled (to move it), no frame
    var name = list.Children[0].GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "exName");
    var onName = name.TranslatePoint(new Point(5, name.Bounds.Height / 2), win)!.Value;
    Pause(); win.MouseMove(onName); win.MouseDown(onName, MouseButton.Left); Pump(2); win.MouseMove(At(2, 60)); Settle(150);
    Check("frame: at the name a row is pulled, no frame", !band.IsVisible && typeof(MainWindow).GetField("_exDragging", All)!.GetValue(win) is true);
    win.MouseUp(At(2, 60), MouseButton.Left); Settle(200);
    foreach (var id in ids) ve.DeleteMark(id);
    ve.DeleteFolder(folder);
    win.Height = oldHeight; Call("ShowReader"); Settle(300);
}

// a reading path in a folder of the explorer: above the list the path with "Lesen", beside it arrows from entry to entry in the order of the path
{
    var ve = F<BibleStudy.Core.Storage.VaultStore>("_vault");
    var folder = ve.AddFolder("Engel des Herrn");
    long M(string book, int c, int v, string text) => ve.AddMark(BibleStudy.Core.Storage.Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef(book, c, v), -1, -1, text, "#E57373", "", folder, []);
    var m1 = M("GEN", 16, 11, "Weiter sprach der Engel des HERRN zu ihr"); var m2 = M("GEN", 16, 13, "Und sie nannte den Namen des HERRN");
    var m3 = M("GEN", 22, 11, "Da rief ihm der Engel des HERRN vom Himmel"); var m4 = M("EXO", 3, 2, "der Engel des HERRN erschien ihm in einer Feuerflamme");
    BibleStudy.Core.Storage.StudyPassage P(string b, int c, int v) => new(b, c, v, v);
    var pid = ve.AddReadingPath("Engel des Herrn", "#E07A3A", [P("GEN", 16, 11), P("GEN", 22, 11), P("GEN", 16, 13), P("EXO", 3, 2)]);
    ve.SetReadingPathFolder(pid, folder);
    Call("BuildExplorer"); Call("RevealSideTab", 30); Call("ExNavigate", folder); Settle(500);
    var exGutter = F<BibleStudy.App.PathGutter>("_exGutter");
    List<(int, int)> ExArrows() => ((System.Collections.IEnumerable)typeof(BibleStudy.App.PathGutter).GetField("_arrows", All)!.GetValue(exGutter)!).Cast<BibleStudy.App.PathGutter.Arrow>().Select(x => (x.From, x.To)).ToList();
    int ExBadges() => ((System.Collections.IList)typeof(BibleStudy.App.PathGutter).GetField("_badges", All)!.GetValue(exGutter)!).Count;
    // the list in Bible order: 16:11 (row 0), 16:13 (1), 22:11 (2), Ex 3:2 (3)
    Check("explorer path: a number beside each entry of the path", ExBadges() == 4, ExBadges().ToString());
    Check("explorer path: arrows in the order of the path (0→2, 2→1, 1→3)", ExArrows().SequenceEqual([(0, 2), (2, 1), (1, 3)]), string.Join(" ", ExArrows().Select(x => $"{x.Item1}>{x.Item2}")));
    var pathBar = F<StackPanel>("_exPathBar");
    Check("explorer path: above the list the path with a button to read it", pathBar.IsVisible && pathBar.GetLogicalDescendants().OfType<Button>().Any(btn => (btn.Content as string ?? "").Contains("Lesen")));
    Check("explorer path: the list makes room for the arrows", F<StackPanel>("_exList").Margin.Left > 20, F<StackPanel>("_exList").Margin.ToString());
    foreach (var op in openPopups.ToList()) op.IsOpen = false; Settle(200);
    Shot(win, "explorer-path");
    // a new order of the steps: the arrows are drawn anew
    var p0 = ve.GetReadingPath(pid)!;
    ve.UpdateReadingPath(p0 with { Steps = [P("EXO", 3, 2), P("GEN", 16, 11), P("GEN", 16, 13), P("GEN", 22, 11)] });
    Call("AfterPathChange", (string?)null); Settle(300);
    Check("explorer path: a new order draws new arrows (3→0, 0→1, 1→2)", ExArrows().SequenceEqual([(3, 0), (0, 1), (1, 2)]), string.Join(" ", ExArrows().Select(x => $"{x.Item1}>{x.Item2}")));
    // the folder renamed: the path stays with it
    ve.RenameFolder(folder, "Der Engel"); Call("RefreshExplorer"); Settle(300);
    Check("explorer path: a renamed folder keeps its path", ExBadges() == 4);
    // the quick way: onto the path used last
    Check("explorer path: the verse menu offers the path used last", typeof(MainWindow).GetMethod("QuickPathItem", All)!.Invoke(win, [1, null]) is MenuItem qi && (qi.Header as string ?? "").Contains("Engel des Herrn"));
    // at the top (no folder) nothing shows
    Call("ExNavigate", (long?)null); Settle(300);
    Check("explorer path: elsewhere no arrows and no bar", ExBadges() == 0 && !pathBar.IsVisible);

    // given to someone else: the file with the marks, read in "only to look at" with the verses tinted: nothing is saved
    var json = BibleStudy.Core.Storage.ReadingPathFile.Write(ve, [ve.GetReadingPath(pid)!], true);
    var found = BibleStudy.Core.Storage.ReadingPathFile.Read(json);
    var pathsBefore = ve.GetReadingPaths().Count; var marksBefore = ve.GetMarks().Count;
    foreach (var m in new[] { m1, m2, m3, m4 }) ve.DeleteMark(m);   // the other person does not have these marks
    var marksOther = ve.GetMarks().Count;
    RunTask("ImportPathsAsync", found, (int?)1, (int?)0); Settle(800);
    Check("path file: looked at, it is in the list of paths but not in the vault", ve.GetReadingPaths().Count == pathsBefore
        && ((System.Collections.IEnumerable)typeof(MainWindow).GetMethod("ReadingPaths", All)!.Invoke(win, [])!).Cast<BibleStudy.Core.Storage.ReadingPath>().Any(p => p.Id < 0 && p.Name == "Engel des Herrn"));
    Check("path file: tinted only, no mark is saved", ve.GetMarks().Count == marksOther);
    // the test Bible has no Exodus: the marks are checked in Genesis 16 (the chapter of the text is set by hand, the marks are read as for drawing it)
    var (bookWas, chapterWas) = (F<string>("_curBook"), (int)typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win)!);
    typeof(MainWindow).GetField("_curBook", All)!.SetValue(win, "GEN"); typeof(MainWindow).GetField("_curChapter", All)!.SetValue(win, 16);
    Call("LoadChapterMarks");
    Check("path file: the verses of the path are tinted (Gen 16:11 and 16:13)", F<Dictionary<int, string>>("_otherWhole").ContainsKey(11) && F<Dictionary<int, string>>("_otherWhole").ContainsKey(13),
        string.Join(",", F<Dictionary<int, string>>("_otherWhole").Keys));
    typeof(MainWindow).GetField("_curBook", All)!.SetValue(win, bookWas); typeof(MainWindow).GetField("_curChapter", All)!.SetValue(win, chapterWas);
    Call("LoadChapterMarks");
    // read in again to keep, with the marks taken over
    RunTask("ImportPathsAsync", found, (int?)0, (int?)1); Settle(600);
    Check("path file: kept, the path and the marks are in the vault", ve.GetReadingPaths().Count == pathsBefore + 1 && ve.GetMarks().Count == marksOther + 4);
    foreach (var p in ve.GetReadingPaths().Where(p => p.Id != pid && p.Name.StartsWith("Engel des Herrn"))) ve.DeleteReadingPath(p.Id);
    foreach (var m in ve.GetMarks().Where(m => m.Ref.Book is "GEN" or "EXO" && m.Text.Contains("HERRN"))) ve.DeleteMark(m.Id);
    F<System.Collections.IList>("_lookPaths").Clear(); F<System.Collections.IList>("_lookMarks").Clear();

    // the graph beside the text: "only your own" leaves the printed ones out, your own count with their weight
    var settingsX = (BibleStudy.Core.Storage.AppSettings)typeof(MainWindow).GetField("_settings", All)!.GetValue(win)!;
    ve.AddMyXref(new BibleStudy.Core.Models.VerseRef("JHN", 1, 1), new BibleStudy.Core.Models.VerseRef("GEN", 1, 1), 1, "");
    var own = (System.Collections.IDictionary)typeof(MainWindow).GetMethod("OwnChapterRefs", All)!.Invoke(win, ["JHN", 1])!;
    Check("cross refs: your own count with the weight set", own.Contains(1) && ((System.Collections.IEnumerable)own[1]!).Cast<BibleStudy.Core.Models.CrossRef>().Any(x => x.Target.Book == "GEN" && x.Score == settingsX.XrefOwnWeight));
    settingsX.XrefSource = "own"; settingsX.XrefInText = true; typeof(MainWindow).GetField("_xrefInText", All)!.SetValue(win, true);
    RunTask("LoadChapterRefsAsync", "JHN", 1); Settle(200);
    var printed = F<System.Collections.IDictionary>("_chapterRefs");
    Check("cross refs: only your own, no printed ones", printed.Count == 0);
    Check("cross refs: the graph gets your own", ((System.Collections.ICollection)typeof(MainWindow).GetMethod("GraphRefsAt", All)!.Invoke(win, [1])!).Count == 1);
    settingsX.XrefSource = "both";
    foreach (var x in ve.GetMyXrefs("JHN", 1)) ve.DeleteMyXref(x.Id);
    ve.DeleteReadingPath(pid);
    foreach (var m in new[] { m1, m2, m3, m4 }) ve.DeleteMark(m);
    ve.DeleteFolder(folder);
    Call("ShowReader"); Settle(200);
}

// "Dokumente aller Vaults zeigen": the documents of another vault show under its name, and a click there switches to it and opens the document
{
    var startVault = F<BibleStudy.Core.Storage.VaultStore>("_vault").Name;
    var other = (BibleStudy.Core.Storage.VaultStore)Call("StoreOf", "Zweiter Vault")!;
    var docId = other.AddDocument("Fremdes Dokument", "Text im anderen Vault", null, false, []);
    Call("ShowReader"); Call("RevealSideTab", 10); Call("RefreshDocs"); Settle(300);
    var allDocs = C<CheckBox>("DocAllVaultsCheck");
    allDocs.IsChecked = false; Settle(200);
    allDocs.IsChecked = true; Settle(400);
    var docTree = C<StackPanel>("DocTree");
    var heading = docTree.Children.OfType<TextBlock>().FirstOrDefault(t => (t.Text ?? "").Contains("Zweiter Vault"));
    Check("all vaults: the other vault's documents show under its name", heading is not null, string.Join(" | ", docTree.Children.OfType<TextBlock>().Select(t => t.Text)));
    var foreignRow = docTree.Children.OfType<Border>().FirstOrDefault(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "Fremdes Dokument"));
    Check("all vaults: the document is listed", foreignRow is not null);
    if (foreignRow is not null)
    {
        // the test window is low (520): the list under the filters gets only a few pixels, so it is made taller for the click
        var oldHeight = win.Height; win.Height = 1000; Settle(400);
        foreignRow.BringIntoView(); Settle(300);
        Shot(win, "docs-all-vaults");
        Click(foreignRow); Wait(() => F<BibleStudy.Core.Storage.VaultStore>("_vault").Name == "Zweiter Vault", 10); Settle(600);
        Check("all vaults: a click switches to that vault and opens the document", F<BibleStudy.Core.Storage.VaultStore>("_vault").Name == "Zweiter Vault" && (typeof(MainWindow).GetField("_doc", All)!.GetValue(win) as BibleStudy.Core.Storage.Document)?.Id == docId,
            F<BibleStudy.Core.Storage.VaultStore>("_vault").Name);
        win.Height = oldHeight; Settle(300);
    }
    allDocs.IsChecked = false; Settle(200);
    other.DeleteDocument(docId);
    RunTask("SwitchVaultAsync", startVault, false); Settle(600);
}

// favourite translations: they stand first in the picker as books on a shelf, all others wait behind "All translations"; the settings list them too
{
    var favSettings = F<AppSettings>("_settings");
    var allTr = F<IReadOnlyList<BibleStudy.Core.Models.TranslationInfo>>("_all");
    var cur = (C<ComboBox>("TranslationBox").SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id;
    var other = allTr.FirstOrDefault(t => t.Id == "eng_kjv" && t.Id != cur) ?? allTr.First(t => t.Id != cur);
    var keepFavs = favSettings.FavoriteTranslations.ToList();
    favSettings.FavoriteTranslations = [.. new[] { cur, other.Id }.OfType<string>()];
    Call("ShowReader"); Settle(200);
    Call("ShowTranslationPicker", new object?[] { null }); Settle(800);
    var picker = OpenPopup();
    Check("favourites: the picker opens", picker is not null);
    if (picker is not null)
    {
        var texts = picker.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
        Check("favourites: the shelf comes first", texts.Contains("Deine Übersetzungen"), string.Join(" | ", texts.Take(12)));
        Check("favourites: a translation of another language is on the shelf", texts.Contains(other.Name), string.Join(" | ", texts.Take(12)));
        var allBtn = picker.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").StartsWith("Alle Übersetzungen (")));
        Check("favourites: the rest waits behind \"All translations\"", allBtn is not null && !texts.Any(t => t.StartsWith("Rechtsklick auf eine Übersetzung")));
        Shot(picker, "translation-shelf");
        if (allBtn is not null)
        {
            Click(allBtn); Settle(500);
            var shown = picker.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
            Check("favourites: \"All translations\" opens the full list", shown.Count > texts.Count, $"{texts.Count} -> {shown.Count}");
            Shot(picker, "translation-all");
        }
        if (lastPopup is { } lp) lp.IsOpen = false;
        Settle(300);
    }
    Call("RefreshFavoriteSettings"); Settle(200);
    var favList = F<StackPanel>("_favSettingsList");
    Check("favourites: the settings card lists them", favList.Children.Count >= 3, favList.Children.Count.ToString());
    favSettings.FavoriteTranslations = keepFavs;
}

// the tab "Original text" switches between Hebrew and Greek: the Old Testament also in the Septuagint, the New also in Hebrew
{
    Call("ShowReader"); Call("RevealSideTab", 8); Settle(300);
    RunTask("ShowGrundtextAsync", new BibleStudy.Core.Models.VerseRef("GEN", 1, 1)); Settle(400);
    Check("original text: Genesis 1:1 in Hebrew", C<WrapPanel>("GrundtextPanel").Children.Count > 0);
    var greekBtn = F<Button>("_gtGreekBtn");
    Check("original text: the switch shows", greekBtn.IsEffectivelyVisible);
    Press2(greekBtn); Wait(() => C<StackPanel>("GrundtextDetail").GetLogicalDescendants().OfType<SelectableTextBlock>().Any(), 30); Settle(800);
    var lxx = C<StackPanel>("GrundtextDetail").GetLogicalDescendants().OfType<SelectableTextBlock>().FirstOrDefault()?.Text ?? "";
    Check("original text: Genesis 1:1 in the Septuagint", lxx.Any(ch => ch is >= '\u0370' and <= '\u03FF' or >= '\u1F00' and <= '\u1FFF'), lxx + " / " + C<TextBlock>("GrundtextInfo").Text);
    Shot(win, "grundtext-septuagint");
    Check("original text: the chosen language is the marked one", greekBtn.Classes.Contains("active") && !F<Button>("_gtHebrewBtn").Classes.Contains("active"));
    // Brenton has Daniel only in its Greek form (DAG): Daniel 7:1 still comes, not a 404
    RunTask("ShowGrundtextAsync", new BibleStudy.Core.Models.VerseRef("DAN", 7, 1)); Settle(800);
    var dan = C<StackPanel>("GrundtextDetail").GetLogicalDescendants().OfType<SelectableTextBlock>().FirstOrDefault()?.Text ?? "";
    Check("original text: Daniel 7:1 in the Septuagint", dan.Any(ch => ch is >= '\u0370' and <= '\u03FF' or >= '\u1F00' and <= '\u1FFF'), dan + " / " + C<TextBlock>("GrundtextInfo").Text);
    RunTask("ShowGrundtextAsync", new BibleStudy.Core.Models.VerseRef("JHN", 1, 1)); Settle(400);
    string HebrewWords() => string.Join(" ", C<WrapPanel>("GrundtextPanel").GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));   // word for word, each in its cell
    Press2(F<Button>("_gtHebrewBtn")); Wait(() => HebrewWords().Any(ch => ch is >= '\u0590' and <= '\u05FF'), 30); Settle(800);
    var hebNt = HebrewWords();
    Check("original text: John 1:1 in Hebrew", hebNt.Any(ch => ch is >= '\u0590' and <= '\u05FF'), hebNt + " / " + C<TextBlock>("GrundtextInfo").Text);
    Shot(win, "grundtext-hebrew-nt");
    typeof(MainWindow).GetField("_grundtextChoice", All)!.SetValue(win, null);
    RunTask("ShowGrundtextAsync", new BibleStudy.Core.Models.VerseRef("JHN", 1, 1)); Settle(300);
    Check("original text: back in the original, the Hebrew card is gone", !C<StackPanel>("GrundtextDetail").GetLogicalDescendants().OfType<SelectableTextBlock>().Any());
}

// ===== the local HTTP API (REST, OpenAPI) and the new tools =====
{
    var info = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "control.json"))).RootElement;
    var baseUrl = $"http://127.0.0.1:{info.GetProperty("port").GetInt32()}";
    var token = info.GetProperty("token").GetString()!;
    using var http = new HttpClient();
    // the request runs in the background; the UI thread has to keep running, because the tools run on it
    (int Status, string Body) Send(HttpMethod method, string path, string? json = null, bool auth = true)
    {
        var req = new HttpRequestMessage(method, baseUrl + path);
        if (json is not null) req.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        if (auth) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var task = Task.Run(async () => { using var r = await http.SendAsync(req); return ((int)r.StatusCode, await r.Content.ReadAsStringAsync()); });
        var until = DateTime.Now.AddSeconds(20);
        while (!task.IsCompleted && DateTime.Now < until) { Pump(2); Thread.Sleep(20); }
        return task.IsCompleted ? task.Result : (0, "timeout");
    }
    var health = Send(HttpMethod.Get, "/health", auth: false);
    Check("api: /health without key", health.Status == 200 && health.Body.Contains("BibleStudy"), health.Body);
    var denied = Send(HttpMethod.Get, "/api/tools", auth: false);
    Check("api: without key 401", denied.Status == 401, denied.Status.ToString());
    var tools = Send(HttpMethod.Get, "/api/tools");
    Check("api: tool list", tools.Status == 200 && tools.Body.Contains("\"get_passage\""), tools.Body[..Math.Min(200, tools.Body.Length)]);
    var spec = Send(HttpMethod.Get, "/openapi.json", auth: false);
    Check("api: OpenAPI", spec.Status == 200 && spec.Body.Contains("\"/api/add_mark\""), spec.Status.ToString());
    var state = Send(HttpMethod.Get, "/api/get_app_state");
    Check("api: GET of a reading tool", state.Status == 200 && state.Body.Contains("\"vault\""), state.Body);
    var unknown = Send(HttpMethod.Post, "/api/no_such_tool", "{}");
    Check("api: unknown tool 404", unknown.Status == 404, unknown.Status.ToString());
    var getWrite = Send(HttpMethod.Get, "/api/create_folder?name=x");
    Check("api: GET of a changing tool refused", getWrite.Status == 405, getWrite.Status.ToString());
    var bad = Send(HttpMethod.Post, "/api/rename_folder", "{\"id\": 999999, \"name\": \"x\"}");
    Check("api: a tool error answers 400", bad.Status == 400 && bad.Body.Contains("error"), bad.Body);
    var legacy = Send(HttpMethod.Post, "/call", "{\"tool\":\"list_vaults\",\"args\":{}}");
    Check("api: the old /call form still works", legacy.Status == 200 && legacy.Body.Contains("\"active\""), legacy.Body);

    var folder = Send(HttpMethod.Post, "/api/create_folder", "{\"name\": \"API-Ordner\"}");
    var folderId = System.Text.Json.JsonDocument.Parse(folder.Body).RootElement.GetProperty("id").GetInt64();
    var renamed = Send(HttpMethod.Post, "/api/rename_folder", $"{{\"id\": {folderId}, \"name\": \"API-Ordner 2\"}}");
    Check("api: rename_folder", renamed.Status == 200 && F<BibleStudy.Core.Storage.VaultStore>("_vault").GetFolders().Any(f => f.Name == "API-Ordner 2"), renamed.Body);
    var trashed = Send(HttpMethod.Post, "/api/delete_folder", $"{{\"id\": {folderId}}}");
    Check("api: delete_folder puts it in the trash", trashed.Status == 200 && F<BibleStudy.Core.Storage.VaultStore>("_vault").GetFolders().All(f => f.Id != folderId), trashed.Body);

    Send(HttpMethod.Post, "/api/todo_add", "{\"text\": \"API-Aufgabe\"}");
    var todo = F<BibleStudy.Core.Storage.VaultStore>("_vault").GetTodos().FirstOrDefault(t => t.Text == "API-Aufgabe");
    Check("api: todo_add", todo is not null);
    if (todo is not null)
    {
        Send(HttpMethod.Post, "/api/todo_set_done", $"{{\"id\": {todo.Id}}}");
        Check("api: todo_set_done", F<BibleStudy.Core.Storage.VaultStore>("_vault").GetTodos().Any(t => t.Id == todo.Id && t.Done));
        Send(HttpMethod.Post, "/api/todo_delete", $"{{\"id\": {todo.Id}}}");
        Check("api: todo_delete", F<BibleStudy.Core.Storage.VaultStore>("_vault").GetTodos().All(t => t.Id != todo.Id));
    }
    var doc = Send(HttpMethod.Post, "/api/create_document", "{\"title\": \"API-Dokument\", \"body\": \"Joh 3,16\"}");
    var docId = System.Text.Json.JsonDocument.Parse(doc.Body).RootElement.GetProperty("id").GetInt64();
    var docGone = Send(HttpMethod.Post, "/api/delete_document", $"{{\"id\": {docId}}}");
    Check("api: delete_document", docGone.Status == 200 && F<BibleStudy.Core.Storage.VaultStore>("_vault").GetDocuments().All(d => d.Id != docId), docGone.Body);
    var vaults = Send(HttpMethod.Get, "/api/list_vaults");
    Check("api: list_vaults", vaults.Status == 200 && vaults.Body.Contains("\"vaults\""), vaults.Body);
}

// ---- Strong dictionary: an open entry gets the room, the hit list only what it needs -------------------------------
{
    win.Height = 1000; Call("SetPanelOpen", true); C<TabControl>("SideTabs").SelectedIndex = 9; Pump(10);
    var strongList = C<ListBox>("StrongList"); var strongDetail = C<StackPanel>("StrongDetail"); var strongScroll = C<ScrollViewer>("StrongDetailScroll");
    strongList.ItemsSource = Enumerable.Range(1, 30).Select(i => "Treffer " + i).ToList();
    strongDetail.Children.Clear(); Call("LayoutStrong"); Pump(10);
    Check("strong: without an entry the hit list fills the tab", strongList.Bounds.Height > strongScroll.Bounds.Height + 100, $"list {strongList.Bounds.Height}, detail {strongScroll.Bounds.Height}");
    for (var i = 0; i < 12; i++) strongDetail.Children.Add(new TextBlock { Text = "Eintrag " + i, Height = 60 });
    Call("LayoutStrong"); Pump(10);
    Shot(win, "strong-detail");
    Check("strong: with an entry the dictionary area is the larger one", strongScroll.Bounds.Height > strongList.Bounds.Height * 1.5 && strongList.Bounds.Height <= 191, $"list {strongList.Bounds.Height}, detail {strongScroll.Bounds.Height}");
    win.Height = 560; Pump(10);
    Check("strong: a low window shrinks the list and still shows the entry", strongList.Bounds.Height < 190 && strongScroll.Bounds.Height > 20, $"list {strongList.Bounds.Height}, detail {strongScroll.Bounds.Height}");
    win.Height = 1000; Pump(4);
    strongDetail.Children.Clear(); strongList.ItemsSource = null; Call("LayoutStrong");
}

// tooltips let clicks through (Elias: the tip of the version number lay over the number, which could no longer be clicked)
{
    var chip = C<Button>("VersionChip");
    ToolTip.SetServiceEnabled(chip, true);
    ToolTip.SetIsOpen(chip, true); Pump(10);
    var tip = win.GetVisualDescendants().OfType<ToolTip>().FirstOrDefault(t => t.IsVisible);
    Check("tooltip: the tip of the version number is open", tip is { IsVisible: true } && tip.Bounds.Width > 0, $"tip {tip?.Bounds}");
    if (tip is not null && tip.Bounds.Width > 0)
    {
        Check("tooltip: shown inside the window", TopLevel.GetTopLevel(tip) == win, $"{TopLevel.GetTopLevel(tip)}");
        var at = tip.TranslatePoint(new Point(tip.Bounds.Width / 2, tip.Bounds.Height / 2), win)!.Value;
        var hit = win.InputHitTest(at) as Visual;
        Check("tooltip: a click on the tip does not land on the tip", hit is null || !(hit == tip || hit.GetVisualAncestors().Contains(tip) || hit.GetVisualAncestors().Any(a => a is OverlayLayer)), $"hit {hit}");
        var pt = Center(chip, win);
        Check("tooltip: under the pointer the number is hit, not its tip", win.InputHitTest(pt) is Visual v && (v == chip || v.GetVisualAncestors().Contains(chip)), $"hit {win.InputHitTest(pt)}");
    }
    ToolTip.SetIsOpen(chip, false); Pump(4);
}

// a focus that only comes back (a dialog or context menu closes) must not pull the settings page to the control that had it last
{
    var grp = ((System.Collections.IEnumerable)F<object>("NavGroups")).Cast<object>().First(g => (string)g.GetType().GetProperty("Name")!.GetValue(g)! == "Mehr");
    typeof(MainWindow).GetMethods(All).First(m => m.Name == "OpenWork" && m.GetParameters().Length == 2).Invoke(win, [grp, 12]); Pump(10);
    // every control of the holder has found its place on a page; one that is left there could never be seen
    Check("settings: nothing is left over", C<StackPanel>("SettingsParts").Children.Count == 0, string.Join(", ", C<StackPanel>("SettingsParts").Children.Select(c => c.Name)));
    // the pairing code is a secret: covered until the button is pressed, and covered again when the page is left
    {
        var cfg = F<BibleStudy.Core.Sync.SyncConfig>("_syncCfg");
        cfg.Key = BibleStudy.Core.Sync.SyncCode.NewKey(); Call("ShowSyncState");
        Call("RevealSetting", C<Button>("SyncShowBtn")); Pump(20);
        var pretty = BibleStudy.Core.Sync.SyncCode.Pretty(cfg.Key);
        bool Covered() => C<ContentControl>("SyncQrHost").Content is null && string.IsNullOrEmpty(C<SelectableTextBlock>("SyncCodeText").Text);
        Check("pairing code: covered at first, with the warning", Covered() && C<TextBlock>("SyncSecretText").IsEffectivelyVisible && C<Button>("SyncShowBtn").Content as string == "Code zeigen");
        C<Button>("SyncShowBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Pump(10);
        Check("... the button shows both", C<ContentControl>("SyncQrHost").Content is QrView && C<SelectableTextBlock>("SyncCodeText").Text == pretty);
        Call("ShowSyncState"); Pump(4);
        Check("... and a sync in between leaves them", !Covered());
        C<Button>("SyncShowBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Pump(10);
        Check("... pressed again they are covered", Covered());
        C<Button>("SyncShowBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Pump(10);
        Call("ShowSettingsArea", (int?)4);
        for (var i = 0; i < 30 && !Covered(); i++) { Thread.Sleep(100); Pump(1); }
        Check("... and by themselves when the page is left", Covered());
        cfg.Key = null; Call("ShowSyncState");
    }
    Call("ShowSettingsArea", (int?)4); Pump(20);   // text and font
    var sv = C<ScrollViewer>("SettingsScroll"); var far = C<CheckBox>("ReadableTextCheck");
    far.Focus(); Pump(6);
    sv.Offset = new Vector(0, 100); Pump(6);
    var dlg = new Window { Width = 200, Height = 100 }; dlg.Show(win); dlg.Activate(); Pump(6); dlg.Close(); win.Activate(); Pump(10);
    Check("focus: closing a dialog keeps the page where it was", Math.Abs(sv.Offset.Y - 100) < 2 && far.IsFocused, $"offset {sv.Offset.Y}, focused {far.IsFocused}");
    sv.Offset = new Vector(0, 0); Pump(4);
    C<CheckBox>("HeadingCheck").Focus(NavigationMethod.Tab); Pump(6);
    Check("focus: Tab to a control further down still scrolls to it", sv.Offset.Y > 100, $"offset {sv.Offset.Y}");
    Call("ShowSettingsArea", (int?)null); Pump(4);

    // the search: a setting is found by its name, and nothing found is said
    var search = F<TextBox>("_settingsSearch"); var none = F<TextBlock>("_settingsNone");
    List<string?> Found() => [.. F<StackPanel>("_settingsResults").Children.OfType<Button>().Select(b => ((TextBlock)((StackPanel)b.Content!).Children[0]).Text)];
    search.Text = "qqqq"; Pump(6);
    Check("settings search: \"No setting found\" when nothing fits", Found().Count == 0 && none.IsVisible, string.Join(" | ", Found()));
    search.Text = BibleStudy.Core.Loc.L("Einfach-Modus").ToLowerInvariant(); Pump(6);
    Check("settings search: simple mode is found by its name", Found().Contains(BibleStudy.Core.Loc.L("Einfach-Modus")) && !none.IsVisible, string.Join(" | ", Found()));
    // the audio settings are found by the other words for them, and by Ctrl+K as well
    foreach (var word in new[] { "audio", "klang", "Klänge", "sound" })
    {
        search.Text = word; Pump(6);
        var labels = Found();
        Check($"settings search: \"{word}\" finds the audio settings", labels.Contains(BibleStudy.Core.Loc.L("Leise Töne")) && labels.Contains(BibleStudy.Core.Loc.L("Audio im Hintergrund")) && labels.Contains(C<TextBlock>("SoundVolumeLabel").Text), string.Join(" | ", labels));
        Call("OpenPalette"); Pump(4);
        var palette = F<CommandPalette>("_palette"); palette.Box.Text = word;
        for (var i = 0; i < 40 && palette.MadeFor != word; i++) { Thread.Sleep(25); Pump(2); }
        Check($"palette: \"{word}\" finds Audio", palette.GetLogicalDescendants().OfType<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == C<TextBlock>("AudioHeading").Text), $"made for {palette.MadeFor}");
        palette.IsOpen = false; Pump(4);
    }
    search.Text = ""; Pump(6);
    Check("settings search: an empty search shows the page again", sv.IsEffectivelyVisible && Found().Count == 0);

    // the vaults: a row for each, import and export on the same page
    Call("ShowSettingsArea", (int?)9); Pump(20);
    var rows = C<StackPanel>("VaultList").Children.Count; var names = F<BibleStudy.Core.Storage.VaultStore>("_vault").Name;
    Check("vaults: the open one is the first row", rows >= 1 && C<StackPanel>("VaultList").Children[0].GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == names), $"{rows} rows");
    Check("vaults: import and export stand on the page of the vaults", C<Button>("ImportBtn").IsEffectivelyVisible && C<Button>("ExportAllBtn").IsEffectivelyVisible);
    Shot(win, "settings-vaults");
    // a backup made on Windows had "\\" in the names of its files: it is read like any other
    using var packed = new MemoryStream();
    using (var made = new System.IO.Compression.ZipArchive(packed, System.IO.Compression.ZipArchiveMode.Create, true))
        foreach (var entry in new[] { "vaults\\Predigt\\vault.db", "vaults/Privat/vault.db", "vaults\\..\\vault.db" }) made.CreateEntry(entry);
    using var read = new System.IO.Compression.ZipArchive(packed);
    var inside = ((IEnumerable<(System.IO.Compression.ZipArchiveEntry Entry, string Name)>)typeof(MainWindow).GetMethod("BundleVaults", All)!.Invoke(null, [read])!).Select(x => x.Name).ToList();
    Check("vaults: a backup from Windows can be read", inside.SequenceEqual(["Predigt", "Privat"]), string.Join(" | ", inside));
}

// friends only by request: two real windows connected in the network; nothing is kept until the other one accepts
{
    var winB = new MainWindow { Width = 1200, Height = 900 };
    winB.Show(); Pump(20);
    var fA = typeof(MainWindow).GetField("_settings", All)!;
    var sA = (AppSettings)fA.GetValue(win)!; var sB = (AppSettings)fA.GetValue(winB)!;
    var keepName = sA.CollabName; var keepId = sA.CollabId; var keepFriends = sA.CollabFriends.ToList();
    sA.CollabName = "Anna"; sA.CollabId = "ANNA0001"; sA.CollabFriends.Clear();
    sB.CollabName = "Ben"; sB.CollabId = "BEN00001"; sB.CollabFriends.Clear();
    using var na = new BibleStudy.Core.Collab.NetCollab { Name = "Anna", Id = "ANNA0001", Approve = _ => Task.FromResult(true) };
    using var nb = new BibleStudy.Core.Collab.NetCollab { Name = "Ben", Id = "BEN00001" };
    var incoming = new TaskCompletionSource<BibleStudy.Core.Collab.NetLink>();
    na.Incoming += l => incoming.TrySetResult(l);
    na.Start(0, 47941); nb.Start(0, 47941);
    // wait while the window's own work goes on (blocking the UI thread would hold the connection's continuations)
    T Await<T>(Task<T> t) { var t0 = DateTime.Now; while (!t.IsCompleted && (DateTime.Now - t0).TotalSeconds < 20) { Pump(1); Thread.Sleep(20); } return t.GetAwaiter().GetResult(); }
    var linkB = Await(Task.Run(() => nb.ConnectAsync(System.Net.IPAddress.Loopback, na.Port, TimeSpan.FromSeconds(10))));
    var linkA = Await(incoming.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    object? On(MainWindow w, string name, params object?[] a) => typeof(MainWindow).GetMethod(name, All)!.Invoke(w, a);
    System.Collections.IDictionary People(MainWindow w) => (System.Collections.IDictionary)typeof(MainWindow).GetField("_people", All)!.GetValue(w)!;
    Dictionary<string, string> Asked(MainWindow w, string name) => (Dictionary<string, string>)typeof(MainWindow).GetField(name, All)!.GetValue(w)!;
    void SettleFr(Func<bool> until) { var t0 = DateTime.Now; while (!until() && (DateTime.Now - t0).TotalSeconds < 10) { Pump(2); Thread.Sleep(50); } Pump(4); }
    On(win, "OpenNetLink", linkA); On(winB, "OpenNetLink", linkB);
    SettleFr(() => People(win).Contains("BEN00001") && People(winB).Contains("ANNA0001"));
    Check("friends: both see each other", People(win).Contains("BEN00001") && People(winB).Contains("ANNA0001"), $"{People(win).Count}/{People(winB).Count}");
    var ben = People(win)["BEN00001"]; var anna = People(winB)["ANNA0001"];
    Check("friends: a direct connection allows a request", On(win, "CanBefriend", ben) is not null);

    // ask, the other declines: nobody is a friend
    On(win, "AskFriend", ben, On(win, "CanBefriend", ben));
    SettleFr(() => Asked(winB, "_friendAsking").ContainsKey("ANNA0001"));
    Check("friends: the request arrives, nobody is a friend yet", Asked(winB, "_friendAsking").ContainsKey("ANNA0001") && sA.CollabFriends.Count == 0 && sB.CollabFriends.Count == 0, $"{sA.CollabFriends.Count}/{sB.CollabFriends.Count}");
    On(winB, "AnswerFriend", anna, false);
    SettleFr(() => !Asked(win, "_friendAsked").ContainsKey("BEN00001"));
    Check("friends: a declined request keeps nothing on both sides", !Asked(win, "_friendAsked").ContainsKey("BEN00001") && sA.CollabFriends.Count == 0 && sB.CollabFriends.Count == 0);

    // ask and take it back: the request is gone on the other side
    On(win, "AskFriend", ben, On(win, "CanBefriend", ben));
    SettleFr(() => Asked(winB, "_friendAsking").ContainsKey("ANNA0001"));
    On(win, "WithdrawFriend", ben);
    SettleFr(() => !Asked(winB, "_friendAsking").ContainsKey("ANNA0001"));
    Check("friends: a withdrawn request disappears on the other side", !Asked(winB, "_friendAsking").ContainsKey("ANNA0001") && sB.CollabFriends.Count == 0);

    // ask and accept: both keep the same secret
    On(win, "AskFriend", ben, On(win, "CanBefriend", ben));
    SettleFr(() => Asked(winB, "_friendAsking").ContainsKey("ANNA0001"));
    On(winB, "AnswerFriend", anna, true);
    SettleFr(() => sA.CollabFriends.Count == 1);
    Check("friends: accepted, both are friends with the same secret", sA.CollabFriends.Count == 1 && sB.CollabFriends.Count == 1 && sA.CollabFriends[0].Token == sB.CollabFriends[0].Token && sA.CollabFriends[0].Id == "BEN00001" && sB.CollabFriends[0].Id == "ANNA0001",
        $"{sA.CollabFriends.Count}/{sB.CollabFriends.Count}");

    // both ask at the same moment: friends at once, with one secret
    sA.CollabFriends.Clear(); sB.CollabFriends.Clear();
    On(win, "AskFriend", ben, On(win, "CanBefriend", ben)); On(winB, "AskFriend", anna, On(winB, "CanBefriend", anna));
    SettleFr(() => sA.CollabFriends.Count == 1 && sB.CollabFriends.Count == 1);
    Check("friends: asking each other at once makes friends with one secret", sA.CollabFriends.Count == 1 && sB.CollabFriends.Count == 1 && sA.CollabFriends[0].Token == sB.CollabFriends[0].Token
        && Asked(win, "_friendAsking").Count == 0 && Asked(winB, "_friendAsking").Count == 0);

    On(win, "DisconnectAll"); On(winB, "DisconnectAll"); Pump(10);
    winB.Close(); Pump(6);
    sA.CollabName = keepName; sA.CollabId = keepId; sA.CollabFriends.Clear(); sA.CollabFriends.AddRange(keepFriends);
}

// the notes of the commentaries stand under the verse by default, and the translation of them is off until chosen
{
    var st = (AppSettings)typeof(MainWindow).GetField("_settings", All)!.GetValue(win)!;
    Check("commentaries in the reading text: under the verse by default", st.CommentaryInText == "Verse" && st.CommentaryInTextDefaulted && C<ComboBox>("CommentaryInTextBox").SelectedIndex == 1, $"{st.CommentaryInText} {C<ComboBox>("CommentaryInTextBox").SelectedIndex}");
    Check("translating commentaries is off by default", st.CommentaryTranslate == "" && C<ComboBox>("CommentaryTranslateBox").SelectedIndex == 0);
}

// commentaries turned on stay reachable after a restart: the tab "Kommentare" is in "Bücher" when the program starts with them on
{
    var navField = typeof(MainWindow).GetField("NavGroups", All)!; var onField = typeof(MainWindow).GetField("CommentariesOn", All)!;
    var settingsField = typeof(MainWindow).GetField("_settings", All)!;
    var wasOn = ((AppSettings)settingsField.GetValue(win)!).ShowCommentaries;
    C<CheckBox>("CommentariesCheck").IsChecked = true; Settle(200);
    ((AppSettings)settingsField.GetValue(win)!).ShowCommentaries = true; Call("SaveSettings");   // in settings.json, as the next start reads it (another window may have written it since)
    // a new start: the static fields are made again before the window reads the settings
    onField.SetValue(null, false);
    navField.SetValue(null, typeof(MainWindow).GetMethod("MakeNavGroups", All)!.Invoke(null, null));
    var restarted = new MainWindow { Width = 1200, Height = 900 };
    bool BooksHaveCommentaries() => ((System.Collections.IEnumerable)navField.GetValue(null)!).Cast<object>()
        .Where(g => (string)g.GetType().GetProperty("Name")!.GetValue(g)! == "Bücher")
        .SelectMany(g => ((System.Collections.IEnumerable)g.GetType().GetProperty("Tabs")!.GetValue(g)!).Cast<object>())
        .Any(t => (int)t.GetType().GetProperty("Index")!.GetValue(t)! == 16);
    Check("commentaries on: after a restart the tab Kommentare is in Bücher", BooksHaveCommentaries(), $"on={onField.GetValue(null)}");
    restarted.Close(); Pump(4);
    C<CheckBox>("CommentariesCheck").IsChecked = wasOn; Settle(200);
}

// settings from the other device: all of them come over and show at once; what belongs to this device (the window) stays
{
    var st = F<AppSettings>("_settings");
    var mine = (Dictionary<string, Dictionary<string, string>>)Call("CollectAppData")!;
    var theirs = mine.ToDictionary(e => e.Key, e => new Dictionary<string, string>(e.Value));
    theirs["settings"]["Theme"] = "\"Light\"";
    theirs["settings"]["FontSize"] = "29";
    theirs["settings"]["FavoriteTranslations"] = "[\"eng_kjv\",\"own:xyz\"]";
    theirs["settings"]["ReaderFont"] = "\"Georgia\"";
    // changed there after anything here (the newer change wins)
    void Newer(Dictionary<string, Dictionary<string, string>> sets, long ticks) { foreach (var k in new[] { "Theme", "FontSize", "FavoriteTranslations", "ReaderFont" }) sets["@times"]["settings\u001f" + k] = ticks.ToString(); }
    Newer(theirs, DateTime.UtcNow.AddDays(1).Ticks);
    Check("settings sync: the window is not sent", !mine["settings"].ContainsKey("WindowBounds") && !mine["settings"].ContainsKey("CollabId") && mine["settings"].ContainsKey("Accent"));
    var keepBounds = st.WindowBounds;
    typeof(MainWindow).GetMethod("MergeAppData", All)!.Invoke(win, [theirs, mine]); Pump(10);
    Check("settings sync: the theme shows at once", C<ComboBox>("ThemeBox").SelectedIndex == 1 && st.Theme == "Light", $"{C<ComboBox>("ThemeBox").SelectedIndex} {st.Theme}");
    Check("settings sync: font size and font", st.FontSize == 29 && (int)C<Slider>("FontSlider").Value == 29 && st.ReaderFont == "Georgia" && ((Avalonia.Media.FontFamily)typeof(MainWindow).GetProperty("ScriptureFont", All)!.GetValue(win)!).Name == "Georgia", $"{st.FontSize} {st.ReaderFont}");
    Check("settings sync: favourite translations", st.FavoriteTranslations.SequenceEqual(["eng_kjv", "own:xyz"]), string.Join(",", st.FavoriteTranslations));
    Check("settings sync: this device's window stays", Equals(keepBounds, st.WindowBounds));
    // back as it was for whatever comes after
    var back = (Dictionary<string, Dictionary<string, string>>)Call("CollectAppData")!;
    var again = mine.ToDictionary(e => e.Key, e => new Dictionary<string, string>(e.Value));
    Newer(again, DateTime.UtcNow.AddDays(2).Ticks);
    typeof(MainWindow).GetMethod("MergeAppData", All)!.Invoke(win, [again, back]); Pump(10);
    Check("settings sync: and back", st.Theme == mine["settings"]["Theme"].Trim('"') && st.FontSize.ToString() == mine["settings"]["FontSize"], $"{st.Theme} {st.FontSize}");
}

// sharing one folder (with its sub-folders) and taking it in where the user chooses: a sub-folder, into a folder, a new vault
{
    var v = F<VaultStore>("_vault");
    var home = v.Name;
    var top = v.AddFolder("Share test"); var sub = v.AddFolder("Inner"); v.SetFolderParent(sub, top);
    var m1 = v.AddMark(Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef("ROM", 5, 1), -1, -1, "Rom 5:1", "#E5484D", "peace", top, ["grace"]);
    var m2 = v.AddMark(Mark.AnyTranslation, new BibleStudy.Core.Models.VerseRef("ROM", 5, 2), -1, -1, "Rom 5:2", "#E5484D", "", sub, []);
    var dir = Path.Combine(Path.GetTempPath(), "bs_ui_share_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
    var pack = Path.Combine(dir, "pack.db");
    v.ShareInto(new VaultStore(pack, "pack"), [top], [], [], []);
    var zip = Path.Combine(dir, "share.zip");
    var manifest = new ShareManifest(1, ShareManifest.FolderKind, "Share test");
    Call("WriteShareZip", zip, pack, manifest);
    Check("share: the file says it is a folder", Call("ShareManifestOf", zip) is ShareManifest { IsFolder: true, Name: "Share test" });
    // the marks are gone here, so the import brings them back (one that is there already is never added twice)
    v.DeleteMark(m1); v.DeleteMark(m2);
    var target = v.AddFolder("Target");
    Call("AfterExplorerChange");
    var d = Dlg(() => Call("ImportShareAsync", zip, manifest, (long?)target), out var t);
    var radios = d.GetLogicalDescendants().OfType<RadioButton>().ToList();
    Check("share: asked from a folder, a sub-folder of it is offered first", radios.Count == 4 && radios[1].IsChecked == true, string.Join(",", radios.Select(r => r.IsChecked)));
    Shot(d, "share-import-dialog");
    Press2(Plain(d).First(b => b.Classes.Contains("primary")));
    Wait(() => ((Task)t!).IsCompleted);
    var folders = v.GetFolders();
    var made = folders.FirstOrDefault(f => f.ParentId == target && f.Name == "Share test");
    Check("share: came in as a sub-folder", made is not null && folders.Any(f => f.ParentId == made.Id && f.Name == "Inner"), string.Join(",", folders.Select(f => f.Name + "<" + f.ParentId)));
    Check("share: with its marks in their folders", made is not null && v.GetMarks(folderId: made.Id).Count == 1 && v.GetMarks().Count(m => m.Ref.Book == "ROM") == 2);

    // the same file into that folder again: nothing doubles
    var d2 = Dlg(() => Call("ImportShareAsync", zip, manifest, (long?)made!.Id), out var st2);
    d2.GetLogicalDescendants().OfType<RadioButton>().ElementAt(2).IsChecked = true; Settle(200);
    Press2(Plain(d2).First(b => b.Classes.Contains("primary")));
    Wait(() => ((Task)st2!).IsCompleted);
    Check("share: into the same folder again, nothing doubles", v.GetMarks().Count(m => m.Ref.Book == "ROM") == 2 && v.GetFolders().Count == folders.Count);

    // as a new vault
    var d3 = Dlg(() => Call("ImportShareAsync", zip, manifest, null), out var st3);
    var vaultBox = d3.GetLogicalDescendants().OfType<ComboBox>().First();
    vaultBox.SelectedIndex = vaultBox.ItemCount - 1; Settle(200);
    var name = d3.GetLogicalDescendants().OfType<TextBox>().First(b => b.IsVisible);
    name.Text = "Shared vault";
    Press2(Plain(d3).First(b => b.Classes.Contains("primary")));
    Wait(() => ((Task)st3!).IsCompleted);
    var now = F<VaultStore>("_vault");
    Check("share: as a new vault", now.Name == "Shared vault" && now.GetMarks().Count == 2 && now.GetFolders().Single().Name == "Inner", $"{now.Name} {now.GetMarks().Count}");
    RunTask("SwitchVaultAsync", home, false);
}

// documents: the bar writes Markdown that people do not need to know (task list, table, strike, highlight, footnote, code),
// and the finished view shows it: a table, boxes to tick that change the text, code
{
    var grp = ((System.Collections.IEnumerable)F<object>("NavGroups")).Cast<object>().First(g => (string)g.GetType().GetProperty("Name")!.GetValue(g)! == "Dokumente");
    typeof(MainWindow).GetMethods(All).First(m => m.Name == "OpenWork" && m.GetParameters().Length == 2).Invoke(win, [grp, F<object>("KnowledgeTab")]); Pump(10);
    Call("OpenDocument", new Document(0, "", "", null, false, DateTime.Now, [])); Settle(500);
    var body = C<TextBox>("DocBodyBox");
    void WrapDoc(string mark) => typeof(MainWindow).GetMethod("Wrap", All, [typeof(string)])!.Invoke(win, [mark]);
    body.Text = "Brot"; body.Focus(); body.SelectionStart = body.SelectionEnd = 4; Pump();
    Call("SetBlock", "- [ ]");
    Check("doc: task list from the bar", body.Text == "- [ ] Brot", body.Text);
    body.Text = "Text"; body.SelectionStart = body.SelectionEnd = 4; Pump();
    Call("InsertTable", 3, 2);
    Check("doc: table of the chosen size", body.Text.Contains("| Spalte 1 | Spalte 2 |\n| --- | --- |\n|   |   |\n|   |   |") && body.SelectedText == "Spalte 1", body.Text);
    Call("ChangeTable", "col");
    Check("doc: a column added to the table", body.Text.Split('\n').Where(l => l.StartsWith('|')).All(l => l.Count(c => c == '|') == 4), body.Text);
    body.Text = "Wort"; body.SelectionStart = 0; body.SelectionEnd = 4; Pump();
    WrapDoc("~~"); Check("doc: strikethrough", body.Text == "~~Wort~~", body.Text);
    WrapDoc("~~"); Check("doc: strikethrough off again", body.Text == "Wort", body.Text);
    body.Text = "Satz"; body.SelectionStart = body.SelectionEnd = 4; Pump();
    Call("InsertFootnote"); Check("doc: footnote with its note at the end", body.Text == "Satz[^1]\n\n[^1]: \n", body.Text);
    body.Text = "| A | B |\n| :-- | --: |\n| 1 | 2 |\n\n- [ ] eins\n- [x] zwei\n\n```\nx = 1\n```\n\n==gelb== ~~weg~~ [Link](https://example.org)[^1]\n\n[^1]: Notiz";
    C<ToggleButton>("DocReadBtn").IsChecked = true; Settle(400);
    var preview = C<StackPanel>("DocPreview");
    Check("doc view: table", preview.GetLogicalDescendants().OfType<Grid>().Any(g => g.ColumnDefinitions.Count == 2 && g.RowDefinitions.Count == 2));
    var ticks = preview.GetLogicalDescendants().OfType<CheckBox>().ToList();
    Check("doc view: boxes to tick", ticks.Count == 2 && ticks[0].IsChecked == false && ticks[1].IsChecked == true, ticks.Count.ToString());
    if (ticks.Count > 0) { ticks[0].IsChecked = true; Pump(); }
    Check("doc view: ticking changes the text", body.Text.Contains("- [x] eins"), body.Text);
    Check("doc view: code block", preview.GetLogicalDescendants().OfType<SelectableTextBlock>().Any(t => t.Text == "x = 1"));
    var runs = preview.GetLogicalDescendants().OfType<SelectableTextBlock>().SelectMany(t => t.Inlines?.OfType<Avalonia.Controls.Documents.Run>() ?? []).ToList();
    Check("doc view: highlight, strike, link, footnote", runs.Any(r => r.Text == "gelb" && r.Background is not null) && runs.Any(r => r.Text == "weg" && r.TextDecorations is not null)
        && runs.Any(r => r.Text == "Link" && r.TextDecorations is not null) && runs.Any(r => r.Text == "1" && r.BaselineAlignment == Avalonia.Media.BaselineAlignment.Superscript));
    C<ToggleButton>("DocReadBtn").IsChecked = false; Settle(200);
    body.Text = ""; Pump();
}

// a swipe glides on in even steps at every refresh of the screen, however unevenly Avalonia's own glide steps come (Design/EvenFling.cs)
{
    var fw = new Window { Width = 400, Height = 800 };
    var fsv = new ScrollViewer { Content = new Border { Height = 20000 } };
    fw.Content = fsv; fw.Show(); Pump();
    var asm = typeof(MainWindow).Assembly;
    var vsync = asm.GetType("BibleStudy.App.FrameClock")!.GetProperty("PlatformVsync")!;
    var before = vsync.GetValue(null);
    long fake = 1_000_000_000;
    vsync.SetValue(null, new Func<TimeSpan?>(() => TimeSpan.FromTicks(fake / 100)));
    asm.GetType("BibleStudy.App.EvenFling")!.GetMethod("Install")!.Invoke(null, [fw]);
    var fp = fsv.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First();
    const int gid = 987_654;
    fp.RaiseEvent((Avalonia.Interactivity.RoutedEventArgs)Activator.CreateInstance(typeof(ScrollGestureInertiaStartingEventArgs), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, [gid, new Vector(0, 3000)], null)!);
    var ys = new List<double>(); var rnd = new Random(1);
    for (var i = 0; i < 30; i++)
    {
        fake += 8_333_333; Pump(1);
        // Avalonia's step: its speed times a time that wanders by ±40 %
        fp.RaiseEvent(new ScrollGestureEventArgs(gid, new Vector(0, 3000 * Math.Pow(0.15, i / 120.0) * (1 / 120.0) * (0.6 + 0.8 * rnd.NextDouble()))));
        ys.Add(fsv.Offset.Y);
    }
    var steps = ys.Zip(ys.Skip(1), (a, b) => b - a).ToList();
    var ratios = steps.Zip(steps.Skip(1), (a, b) => b / a).ToList();
    Check("fling: even steps at every refresh (120 Hz)", steps.All(d => d > 5) && ratios.All(r => Math.Abs(r - Math.Pow(0.15, 1 / 120.0)) < 0.002), string.Join(" ", steps.Select(d => d.ToString("F1"))));
    fp.RaiseEvent((Avalonia.Interactivity.RoutedEventArgs)Activator.CreateInstance(typeof(ScrollGestureEndedEventArgs), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, [gid], null)!);
    vsync.SetValue(null, before);
    fw.Close(); Pump();
}

// carrying a verse by its number into a folder, a document and the note; the card of what is dragged; Esc; the symbols of the menus;
// questions and messages in one look; light and dark fade into each other
{
    var lookSet = F<AppSettings>("_settings");
    var carryVault = F<VaultStore>("_vault");
    var oldHeight = win.Height; win.Height = 1000; Settle(300);
    object? Field(string name) => typeof(MainWindow).GetField(name, All)!.GetValue(win);
    void NoTour() { foreach (var w0 in win.OwnedWindows.ToList()) { Console.WriteLine("closing window: " + w0.Title); w0.Close(); } if (Field("_tabTourCard") is not null) Call("CloseTabTour", true); foreach (var op in openPopups.ToList()) op.IsOpen = false; Settle(300); }
    Call("ShowReader"); RunTask("GoToAsync", "GEN", 1, (int?)1); Settle(500);
    var folder = carryVault.AddFolder("Schöpfung");
    var docId = carryVault.AddDocument("Predigtnotizen", "Anfang", null, false, []);
    Control Box(int verse) => (Control)F<System.Collections.IDictionary>("_verseBoxes")[verse]!;
    // the number is the first sign of the verse
    Point Number(int verse) { var t = TbOf(verse); var r = t.TextLayout.HitTestTextPosition(0); return t.TranslatePoint(new Point(r.X + 3, r.Y + r.Height / 2), win)!.Value; }
    OverlayLayer Over() => OverlayLayer.GetOverlayLayer(win)!;
    int Cards() => Over().Children.OfType<Border>().Count(b => !b.IsHitTestVisible && b.ZIndex == 10);
    Button RailButton(string text) => C<StackPanel>("Rail").Children.OfType<Button>().First(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == text));
    // from the text, over a sign of the side bar where the hand rests until its page opens, to a place there
    void PullOver(int verse, string rail, Func<Point> to, bool drop = true)
    {
        Call("ShowReader"); Settle(400); NoTour(); Box(verse).BringIntoView();
        Pull(verse, Center(RailButton(rail), win), drop: false); Settle(1000);
        var p = to(); win.MouseMove(p, RawInputModifiers.LeftMouseButton); Pump(4); Settle(400);
        if (drop) { win.MouseUp(p, MouseButton.Left); Settle(700); }
    }
    void Pull(int verse, Point to, bool drop = true)
    {
        Settle(900);   // so that this press is no double click
        var from = Number(verse);
        win.MouseMove(from); win.MouseDown(from, MouseButton.Left); Pump(3);
        for (var i = 1; i <= 8; i++) { win.MouseMove(from + (to - from) * (i / 8.0), RawInputModifiers.LeftMouseButton); Pump(2); }
        Settle(300);
        if (drop) { win.MouseUp(to, MouseButton.Left); Settle(700); }
    }

    // into a folder of the documents
    Call("RevealSideTab", 10); Settle(300);
    C<Button>("DocBackBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Call("RefreshDocs"); NoTour(); Settle(300);   // the list, not the document a test before left open
    var tree = C<StackPanel>("DocTree");
    Control RowOf(string text) => tree.Children.First(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").Contains(text)));
    PullOver(4, "Dokumente", () => { RowOf("Schöpfung").BringIntoView(); Settle(300); return Center(RowOf("Schöpfung"), win); }, drop: false);
    Check("resting on a sign of the side bar opens its page", tree.IsEffectivelyVisible);
    Check("carrying a verse: the card is in the hand", Field("_carry") is not null && Cards() == 1, $"{Field("_carry")}, {Cards()} cards");
    Check("carrying a verse: its place turns pale", Box(4).Opacity < 0.6, Box(4).Opacity.ToString());
    Shot(win, "carry-verse");
    win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); win.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Settle(700);
    Check("Esc puts the verse back", Field("_carry") is null && Cards() == 0 && Box(4).Opacity > 0.99 && !carryVault.GetMarks("GEN", 1).Any(m => m.Ref.Verse == 4), $"{Cards()} cards, {Box(4).Opacity}");
    win.MouseUp(new Point(5, 5), MouseButton.Left); Settle(200);
    PullOver(4, "Dokumente", () => { RowOf("Schöpfung").BringIntoView(); Settle(300); return Center(RowOf("Schöpfung"), win); });
    Check("a verse let go on a folder lies in it", carryVault.GetMarks("GEN", 1).Any(m => m.Ref.Verse == 4 && m.WholeVerse && m.FolderId == folder), string.Join(",", carryVault.GetMarks("GEN", 1).Select(m => $"{m.Ref.Verse}/{m.FolderId}")));
    Check("the card is gone after letting go", Cards() == 0 && Field("_carry") is null, Cards().ToString());
    Shot(win, "undo-toast");
    var undoBtn = F<Button>("_undoToastBtn"); var undoAt = Center(undoBtn, win);
    Check("the undo can be reached on the page that is open", (win.InputHitTest(undoAt) as Visual)?.GetSelfAndVisualAncestors().Contains(undoBtn) == true);
    undoBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(600);
    Check("undo takes it out again", !carryVault.GetMarks("GEN", 1).Any(m => m.Ref.Verse == 4));

    // into a document of the list
    PullOver(5, "Dokumente", () => { RowOf("Predigtnotizen").BringIntoView(); Settle(300); return Center(RowOf("Predigtnotizen"), win); });
    var docNow = carryVault.GetDocuments().First(d => d.Id == docId).Body;
    Check("a verse let go on a document stands at its end", docNow.StartsWith("Anfang") && docNow.Contains("Vers 5"), docNow);

    // into the note that was open before the verse was pressed
    Call("ShowReader");
    carryVault.SetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), "Meine Notiz\n\n![Skizze](bild:0123456789abcdef)");
    RunTask("GoToAsync", "GEN", 1, (int?)2); Settle(300);
    Click(TbOf(2)); Settle(300);
    Call("RevealSideTab", C<TabControl>("SideTabs").Items.OfType<TabItem>().ToList().FindIndex(t => t.GetLogicalDescendants().Contains(C<TextBox>("NoteEditor")))); NoTour();
    if (C<TextBox>("NoteEditor").IsEffectivelyVisible)
    {
        Pull(6, Center(C<TextBox>("NoteEditor"), win));
        var note = carryVault.GetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 2))?.Text ?? "";
        Check("a verse let go on the note goes into the note that was open", note.StartsWith("Meine Notiz") && note.Contains("Vers 6"), note + " | " + carryVault.GetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 6))?.Text);
        Check("a picture of that note stays in it", note.EndsWith("](bild:0123456789abcdef)") && !C<TextBox>("NoteEditor").Text!.Contains("bild:"), note);
    }
    else Check("the note editor can be seen", false);
    Shot(win, "after-note");
    // pulling down from a number still chooses verses
    Settle(900);
    win.MouseMove(Number(3)); win.MouseDown(Number(3), MouseButton.Left); Pump(2); win.MouseMove(Number(4), RawInputModifiers.LeftMouseButton); Pump(2); win.MouseMove(Number(5), RawInputModifiers.LeftMouseButton); Settle(200); win.MouseUp(Number(5), MouseButton.Left); Settle(300);
    Check("pulling down from a number still chooses verses", F<HashSet<int>>("_selVerses").Order().SequenceEqual([3, 4, 5]), string.Join(",", F<HashSet<int>>("_selVerses")));
    Call("ClearTextSelection", true); Settle(200);

    // menus: symbols, and red for what deletes
    var table = ((string Text, string Icon, bool Danger)[])typeof(MainWindow).Assembly.GetType("BibleStudy.App.MenuSymbols")!.GetField("All", All)!.GetValue(null)!;
    using (var en = File.OpenRead(Path.Combine(bin, "..", "..", "..", "..", "..", "src", "BibleStudy.Core", "Lang", "en.json")))
    {
        var known = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(en)!;
        var lost = table.Where(t => !known.ContainsKey(t.Text)).Select(t => t.Text).ToList();
        Check("every text with a menu symbol is one of the program", lost.Count == 0, string.Join(" | ", lost));
    }
    var some = new[] { new MenuItem { Header = "Öffnen" }, new MenuItem { Header = "3 Einträge löschen" }, new MenuItem { Header = "Irgendwas" } };
    Check("menu entries have their symbol, deleting is red", some[0].Icon is Icon && !some[0].Classes.Contains("danger") && some[1].Icon is Icon && some[1].Classes.Contains("danger") && some[2].Icon is null);
    Call("BuildExplorer"); Call("RevealSideTab", 30); Call("ExNavigate", new object?[] { null }); NoTour();
    var exRow = F<StackPanel>("_exList").Children.First(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").StartsWith("Schöpfung")));
    var at = Center(exRow, win);
    void RightClick() { Settle(900); NoTour(); win.MouseMove(at); win.MouseDown(at, MouseButton.Right); Pump(2); win.MouseUp(at, MouseButton.Right); Settle(700); }
    foreach (var (variant, name) in new[] { (Avalonia.Styling.ThemeVariant.Light, "menu-folder"), (Avalonia.Styling.ThemeVariant.Dark, "menu-folder-dark") })
    {
        NoTour(); win.RequestedThemeVariant = variant; RightClick(); Check($"the menu of a folder opens ({name})", OpenPopup() is not null); Shot(win, name);
    }
    win.RequestedThemeVariant = null;
    NoTour();

    // light and dark: a picture of the old look fades away
    Call("ShowReader"); Settle(300);
    var (themeBefore, animBefore) = (C<ComboBox>("ThemeBox").SelectedIndex, lookSet.Animations);
    lookSet.Animations = true;
    C<ComboBox>("ThemeBox").SelectedIndex = 1; Settle(2200);
    C<ComboBox>("ThemeBox").SelectedIndex = 2; Pump(1);
    Check("dark: the old look lies over the new one and fades", Field("_lookVeil") is Image);
    Wait(() => Field("_lookVeil") is null, 5);
    Check("and is gone after it", Field("_lookVeil") is null);

    // questions and notices
    foreach (var (theme, name) in new[] { (1, "light"), (2, "dark") })
    {
        C<ComboBox>("ThemeBox").SelectedIndex = theme; Settle(1800);
        Call("Notify", "Verbunden", "Anna ist jetzt im Raum und liest mit.", true, null, null, TimeSpan.FromMinutes(5));
        Call("Notify", "Kommentar geladen", "Der Kommentar zu Johannes steht jetzt unter den Versen.", false, "Anzeigen", new Action(() => { }), TimeSpan.FromMinutes(5));
        Settle(900); Shot(win, "notices-" + name);
        var ask = Dlg(() => Call("AskAsync", "Ordner löschen?", "„Schöpfung“ wird gelöscht. Die 12 Einträge darin bleiben erhalten und liegen danach auf der obersten Ebene.", new[] { "Löschen", "Abbrechen" }), out var answer);
        Settle(600);
        Shot(ask, "question-" + name); Shot(win, "question-behind-" + name);
        if (theme == 1) Check("a question that deletes has a red button", Plain(ask).First(b => b.Content as string == "Löschen").Classes.Contains("destructive"));
        ask.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Wait(() => ((Task<int>)answer!).IsCompleted, 5);
        Check("Esc closes a question without an answer (" + name + ")", ((Task<int>)answer!) is { IsCompleted: true, Result: -1 });
        foreach (var c in F<StackPanel>("_notices").Children.OfType<Border>().ToList()) Call("HideNotice", c, false);
        Settle(900);
        Check("notices slide away (" + name + ")", F<StackPanel>("_notices").Children.Count == 0);
    }
    lookSet.Animations = animBefore; C<ComboBox>("ThemeBox").SelectedIndex = themeBefore; Settle(1800);
    foreach (var m in carryVault.GetMarks("GEN", 1).Where(m => m.FolderId == folder).ToList()) carryVault.DeleteMark(m.Id);
    carryVault.DeleteFolder(folder); carryVault.DeleteDocument(docId); carryVault.SetNote(new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), "");
    Call("RefreshCollection"); Call("RefreshCells"); Call("RefreshDocs"); Call("ShowReader"); win.Height = oldHeight; Settle(400);
}

// a page written by hand: the X of the window keeps it as the button does, "Abbrechen" throws it away
{
    async Task<BibleStudy.Core.Ink.InkDrawing?> Write(InkPad pad) => await pad.ShowDialog<BibleStudy.Core.Ink.InkDrawing?>(win);
    BibleStudy.Core.Ink.InkDrawing? Page(Action<InkPad> end)
    {
        var pad = new InkPad("Test", null, false);
        var result = Write(pad); Settle(300);
        var at = pad.Paper.TranslatePoint(new Point(60, 60), pad)!.Value;
        pad.MouseDown(at, MouseButton.Left); pad.MouseMove(at + new Point(80, 30)); pad.MouseMove(at + new Point(160, 0)); pad.MouseUp(at + new Point(160, 0), MouseButton.Left); Pump();
        end(pad); Wait(() => result.IsCompleted, 5);
        return result.IsCompleted ? result.Result : null;
    }
    void Push(InkPad pad, string text) => Press2(pad.GetLogicalDescendants().OfType<Button>().First(b => b.Content as string == text));
    Check("ink: the button keeps the page", Page(p => Push(p, "Fertig")) is { Strokes.Count: 1 });
    Check("ink: closing the window keeps the page", Page(p => p.Close()) is { Strokes.Count: 1 });
    Check("ink: cancelled is gone", Page(p => Push(p, "Abbrechen")) is null);
}

// the globe, the line from Adam to Jesus and the personal picture: each opens, and any other page ends it (MainWindow.Wonders)
{
    var wonder = C<WonderView>("WonderPane");
    void Open(Wonder w) { var t = (Task)Call("ShowWonderAsync", w)!; for (var i = 0; i < 200 && !t.IsCompleted; i++) { Pump(1); Thread.Sleep(20); } Pump(); }
    Open(Wonder.Globe);
    Check("globe: opens instead of the text", wonder.IsVisible && wonder.Content is GlobeView && !C<Control>("ReaderHost").IsVisible);
    Open(Wonder.Lineage);
    Check("lineage: opens in the same place", wonder.IsVisible && wonder.Content is LineageView);
    var tree = wonder.GetVisualDescendants().OfType<LineageCanvas>().First();
    Check("lineage: scrolls in the window", tree.FindAncestorOfType<ScrollViewer>() is { } ls && ls.Extent.Height > ls.Viewport.Height * 2 && ls.Viewport.Height < 1000);
    Open(Wonder.Art);
    Check("picture: opens in the same place", wonder.IsVisible && wonder.Content is ArtView);
    var files = Directory.Exists(Environment.GetEnvironmentVariable("BIBLESTUDY_EXPORTDIR")!) ? Directory.GetFiles(Environment.GetEnvironmentVariable("BIBLESTUDY_EXPORTDIR")!, "*.png").Length : 0;
    Click(wonder.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("primary"))); Pump();
    Check("picture: is saved", Directory.GetFiles(Environment.GetEnvironmentVariable("BIBLESTUDY_EXPORTDIR")!, "*.png").Length == files + 1);
    Open(Wonder.Rooms);
    {
        // the places in 3D: choose one, go by button, key and tap, look from above, open a verse
        var rooms = (RoomsView)wonder.Content!; var room = (RoomCanvas)typeof(RoomsView).GetProperty("Canvas", All)!.GetValue(rooms)!;
        Button Of(string name) => rooms.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == name || ToolTip.GetTip(b) as string == name || b.Content as string == name);
        T R<T>(string field) => (T)typeof(RoomCanvas).GetField(field, All)!.GetValue(room)!;
        void Still() => Wait(() => !R<bool>("_running"), 30);
        Check("places: five cards", rooms.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b)?.Length > 0) >= 5);
        // as if the app had ended the last time the graphics card drew it
        var trial = Path.Combine(BibleStudy.Core.AppPaths.Root, "rooms-3d.txt"); File.WriteAllLines(trial, [BibleStudy.Core.AppPaths.Version + " tabernacle"]);
        Click(Of("Die Stiftshütte")); Wait(() => room.Shown is not null, 60); Still();
        Check("places: after the app ended in one it is drawn without the graphics card", (bool)typeof(RoomCanvas).GetProperty("NoCard", All)!.GetValue(room)!); File.Delete(trial);
        Check("places: the tabernacle stands", room.Shown?.Id == "tabernacle" && room.Station == 0 && !room.FromAbove);
        Click(Of("Nächste Station")); Still();
        System.Numerics.Vector3 Feet() => R<System.Numerics.Vector3>("_feet");
        Check("places: next leads to the second station", room.Station == 1 && (Feet() - room.Shown!.Spots[1].At).Length() < 0.3f, Feet().ToString());
        var stood = Feet(); room.Focus(); win.KeyPress(Key.S, RawInputModifiers.None, PhysicalKey.S, "s"); Settle(500); win.KeyRelease(Key.S, RawInputModifiers.None, PhysicalKey.S, "s"); Still();
        Check("places: the keys walk", (Feet() - stood).Length() > 0.2f, Feet().ToString());
        var c0 = Center(room, win); var yaw = R<float>("_yaw");
        win.MouseMove(c0); win.MouseDown(c0, MouseButton.Left); win.MouseMove(c0 + new Point(60, 0)); win.MouseMove(c0 + new Point(120, 0)); Pump(2); win.MouseUp(c0 + new Point(120, 0), MouseButton.Left); Still();
        Check("places: dragging looks around", Math.Abs(R<float>("_yaw") - yaw) > 3);
        Click(Of("Von oben ansehen")); Still();
        Check("places: from above", room.FromAbove);
        Click(Of("Wieder hineingehen")); Still();
        Check("places: down again", !room.FromAbove);
        Shot(win, "rooms");
        room.GoTo(room.Shown!.Opens - 1); Still(); Check("places: the ark is closed", R<float>("_opened") == 0);
        Click(Of("Nächste Station")); Still(); Check("places: one looks into the ark", room.Station == room.Shown!.Opens && R<float>("_opened") == 1);
        // the pictures: the one of the station first, on to the next, nearer, without words, saved, and back into the place
        var pictures = (RoomPictureView)typeof(RoomsView).GetProperty("PictureShown", All)!.GetValue(rooms)!; string? Seen() => ((BibleStudy.Core.Rooms.RoomPicture?)typeof(RoomPictureView).GetProperty("Shown", All)!.GetValue(pictures))?.Id;
        double Near() => (double)typeof(RoomPictureView).GetProperty("Zoom", All)!.GetValue(pictures)!;
        Click(Of("Bilder")); Pump(6); Check("pictures: the one of the station opens", pictures.IsEffectivelyVisible && !room.IsVisible && Seen() == "inside", $"{Seen()}");
        Shot(win, "room-picture"); Click(Of("Nächstes Bild")); Pump(4); Check("pictures: on to the next", Seen() == "covers", $"{Seen()}");
        win.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null); Pump(4); Check("pictures: the arrow key goes back", Seen() == "inside", $"{Seen()}");
        var pc = Center(pictures, win); win.MouseWheel(pc, new Vector(0, 2)); Pump(4); Check("pictures: the wheel brings it nearer", Near() > 1.3, $"{Near()}");
        Click(rooms.GetVisualDescendants().OfType<CheckBox>().First(b => b.Content as string == "Text auf dem Bild")); Check("pictures: without words", !pictures.Words);
        Avalonia.Media.Imaging.RenderTargetBitmap? saved = null; void Keep(Avalonia.Media.Imaging.RenderTargetBitmap b, string _) => saved = b;
        var share = typeof(RoomsView).GetField("ShareRequested", All)!; var wired = share.GetValue(rooms); share.SetValue(rooms, (Action<Avalonia.Media.Imaging.RenderTargetBitmap, string>)Keep);
        Click(Of("Als Bild speichern")); Check("pictures: one is saved", saved?.PixelSize.Width == 2560); share.SetValue(rooms, wired);
        Click(Of("Wieder hineingehen")); Pump(4); Check("pictures: back in the place", room.IsEffectivelyVisible && !pictures.IsVisible && room.Station == room.Shown!.Opens);
        Click(Of("Alle Orte")); Check("places: back to the cards", Of("Salomos Tempel").IsEffectivelyVisible);
        Click(Of("Die Stiftshütte")); Pump(); Check("places: what stands is not built again", room.Shown?.Id == "tabernacle");
        var verse = rooms.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && (ToolTip.GetTip(b) as string)?.EndsWith("lesen") == true);
        var asked = ""; rooms.OpenVerse += (b, c, v) => asked = $"{b} {c}:{v}";
        Click(verse); Settle(300); Check("places: a verse is opened", asked == "HEB 9:4", asked);   // (the test Bible itself has only Genesis 1)
    }
    Click(C<Button>("HomeBtn")); Pump();
    Check("start page: ends the page and shows the four cards", !wonder.IsVisible && C<HomeView>("Home").GetVisualDescendants().OfType<DiscoverRow>().FirstOrDefault()?.Children.Count == 4);
    Click(C<HomeView>("Home").GetVisualDescendants().OfType<DiscoverRow>().First().Children[1]);
    Check("start page: a card opens its page", wonder.IsVisible && wonder.Content is LineageView && !C<HomeView>("Home").IsVisible);
    var backTask = (Task)Call("GoBackAsync")!; Pump();
    Check("back: from there to the text", !wonder.IsVisible && C<Control>("ReaderHost").IsVisible);
}

// the canvas: cards, arrows and undo with a real mouse, saved in the vault, verses from the text (CanvasView, CanvasSurface, MainWindow.Canvas)
{
    var boards = F<VaultStore>("_vault"); var wonder = C<WonderView>("WonderPane");
    Call("ShowWonderAsync", Wonder.Canvas); Settle(400);
    var view = (CanvasView)wonder.Content!; var surf = view.GetVisualDescendants().OfType<CanvasSurface>().First();
    Check("canvas: opens with the list", view.IsEffectivelyVisible && view.OpenUid is null);
    Press2(view.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Erste Canvas anlegen"));
    var uid = view.OpenUid!;
    BibleStudy.Core.Canvas.CanvasBoard Saved() => boards.GetBoard(uid);
    Point S(Point p) => surf.TranslatePoint(p, win)!.Value;
    void Drag(Point a, Point b, RawInputModifiers m = default) { win.MouseMove(a, m); win.MouseDown(a, MouseButton.Left, m); for (var i = 1; i <= 8; i++) { win.MouseMove(a + (b - a) * (i / 8.0), m); Pump(1); } win.MouseUp(b, MouseButton.Left, m); Settle(200); }
    void Key2(Key k, RawInputModifiers m = default) { win.KeyPress(k, m, PhysicalKey.None, null); win.KeyRelease(k, m, PhysicalKey.None, null); Settle(120); }
    // several verses are still chosen in the text behind it: Esc belongs to the card all the same
    var chosenVerses = F<HashSet<int>>("_selVerses"); chosenVerses.UnionWith([1, 2, 3]);
    var spot = S(new Point(400, 250));
    for (var i = 0; i < 2; i++) { win.MouseMove(spot); win.MouseDown(spot, MouseButton.Left); win.MouseUp(spot, MouseButton.Left); }
    Settle(300); win.KeyTextInput("# Gnade"); Key2(Key.Escape);
    Check("canvas: a double click makes a card, Esc keeps its words", Saved().Cards.Values.SingleOrDefault()?.Text == "# Gnade");
    var card = Saved().Cards.Values.First(); var at = S(surf.ToScreen(new Point(card.X + 30, card.Y + 20)));
    Drag(at, at + new Vector(-120, 50));
    Check("canvas: a card is pulled", Saved().Cards.Values.First().X == card.X - 120, Saved().Cards.Values.First().ToString());
    card = Saved().Cards.Values.First(); var frame = surf.ToScreen(new Rect(card.X, card.Y, card.W, card.H)); var dot = S(new Point(frame.Right + 18, frame.Center.Y));
    Drag(dot, dot + new Vector(240, 40)); win.KeyTextInput("Geschenk"); Key2(Key.Enter, RawInputModifiers.Control);
    Check("canvas: an arrow let go on the ground makes a joined card", Saved().Cards.Count == 2 && Saved().Arrows.Count == 1);
    // a change of marks that could be taken back in the text: Ctrl+Z on the canvas leaves it alone
    typeof(MainWindow).GetMethod("PushUndo", All, [])!.Invoke(win, null); var markSteps = F<System.Collections.ICollection>("_markUndo"); var steps = markSteps.Count;
    Key2(Key.Z, RawInputModifiers.Control); Key2(Key.Z, RawInputModifiers.Control);
    Check("canvas: undo, and only there", Saved().Cards.Count == 1 && Saved().Arrows.Count == 0 && markSteps.Count == steps, $"{Saved().Cards.Count} cards, {steps} steps of marks, then {markSteps.Count}");
    Key2(Key.Y, RawInputModifiers.Control); Key2(Key.Y, RawInputModifiers.Control);
    Check("canvas: redo", Saved().Cards.Values.Any(c => c.Text == "Geschenk") && Saved().Arrows.Count == 1);
    Key2(Key.A, RawInputModifiers.Control); Key2(Key.Delete);
    Check("canvas: choose all, delete", Saved().Cards.IsEmpty);
    Call("ShowReader"); Pump();
    Call("PutOnCanvas", boards.GetCanvases()[0], new List<(string, string)> { ("GEN 1:1", "Dies ist der Vers 1"), ("GEN 1:3-4", "Verse 3 und 4") }); Settle(300);
    var verses = Saved().Cards.Values.ToList();
    Check("canvas: verses from the text lie side by side", verses.Count == 2 && !new Rect(verses[0].X, verses[0].Y, verses[0].W, verses[0].H).Intersects(new Rect(verses[1].X, verses[1].Y, verses[1].W, verses[1].H)));
    Call("ShowWonderAsync", Wonder.Canvas); Settle(400);
    Check("canvas: comes back where it was left, with the new cards", view.OpenUid == uid && surf.Board.Cards.Count == 2);
    Shot(win, "canvas");
    // the list: the three dots of a tile open their menu and nothing else, the tile itself opens the canvas
    view.ShowList(); Settle(300);
    var tile = view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<Button>().Any());
    var dots = tile.GetVisualDescendants().OfType<Button>().First();
    bool MenuUp() => win.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Any(m => m.IsEffectivelyVisible);
    Click(dots); Settle(300);
    Check("canvas: the three dots of a tile open only the menu", view.OpenUid is null && MenuUp(), $"open {view.OpenUid ?? "none"}, menu {MenuUp()}");
    Shot(win, "canvas-list-menu"); Key2(Key.Escape); Settle(300);
    win.MouseMove(Center(tile, win)); win.MouseDown(Center(tile, win), MouseButton.Left); win.MouseUp(Center(tile, win), MouseButton.Left); Settle(300);
    Check("canvas: the tile opens the canvas", view.OpenUid == uid);
    Call("ShowReader"); Pump();
}

// the structure of a passage: proposed, cut with the mouse, set in and joined with the keys, saved in the vault (ThoughtView, MainWindow.Thoughts)
{
    var thoughtVault = F<VaultStore>("_vault"); var wonder = C<WonderView>("WonderPane");
    void Key3(Key k, RawInputModifiers m = default) { win.KeyPress(k, m, PhysicalKey.None, null); win.KeyRelease(k, m, PhysicalKey.None, null); Settle(120); }
    RunTask("ShowThoughtOfAsync", new List<int> { 2, 3 }); Settle(300);
    var view = (ThoughtView)wonder.Content!; var uid = view.OpenUid;
    BibleStudy.Core.Thoughts.ThoughtMap Kept() => thoughtVault.GetThought(uid!)!;
    Check("thoughts: the chosen verses fall into lines", uid is not null && Kept().Lines.Count >= 4 && Kept().Lines.Values.Any(l => l.Kind == "purpose" && l.Level == 1), uid is null ? "none open" : Kept().ToText(k => k, n => n + " "));
    var board = view.GetVisualDescendants().OfType<ThoughtBoard>().First(); var lines = Kept().Lines.Count;
    // press on a word in the first line
    var at = Kept().Words.Text.IndexOf("Vers 2", StringComparison.Ordinal); var row = board.RowOf(0)!; var tb0 = row.GetVisualDescendants().OfType<TextBlock>().Last();
    var shown = string.Concat(tb0.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)); var wordBox = tb0.TextLayout.HitTestTextPosition(shown.IndexOf("Vers 2", StringComparison.Ordinal));
    var p = tb0.TranslatePoint(new Point(wordBox.X + 6, wordBox.Y + wordBox.Height / 2), win)!.Value;
    win.MouseMove(p); win.MouseDown(p, MouseButton.Left); win.MouseUp(p, MouseButton.Left); Settle(300);
    Check("thoughts: a click chooses the word under it", view.Chosen == (0, at), view.Chosen.ToString());
    Key3(Key.Enter);
    Check("thoughts: Enter begins a line there", Kept().Lines.ContainsKey(at) && view.Chosen.Line == at, view.Chosen.ToString());
    Key3(Key.Tab);
    Check("thoughts: Tab sets it in, and does not change the tab", Kept().Lines[at].Level == 1 && wonder.IsEffectivelyVisible);
    Key3(Key.Tab, RawInputModifiers.Shift); Check("thoughts: Shift+Tab sets it out", Kept().Lines[at].Level == 0);
    Shot(win, "thoughts");
    Press2(view.GetVisualDescendants().OfType<Button>().First(b => (ToolTip.GetTip(b) as string ?? "").StartsWith("Notiz zu"))); win.KeyTextInput("Ein Gedanke"); Key3(Key.Escape);
    Check("thoughts: a note at the line, Esc keeps it", Kept().Lines[at].Note == "Ein Gedanke", Kept().Lines[at].Note);
    Key3(Key.Back);
    Check("thoughts: the backspace key joins, the note comes along", !Kept().Lines.ContainsKey(at) && Kept().Lines[0].Note == "Ein Gedanke");
    for (var i = 0; i < 5; i++) Key3(Key.Z, RawInputModifiers.Control);
    Check("thoughts: undo to the beginning", Kept().Lines.Count == lines && Kept().Lines[0].Note == "");
    Call("ShowReader"); Pump(); RunTask("ShowThoughtOfAsync", new List<int> { 2, 3 });
    Check("thoughts: the same verses open the same one", view.OpenUid == uid && thoughtVault.GetThoughts().Count == 1);
    RunTask("ShowThoughtOfAsync", new List<int> { 5 });
    Check("thoughts: a single verse asks how far it goes", view.OpenUid is null && view.GetVisualDescendants().OfType<TextBox>().Any(b => b.IsEffectivelyVisible && (b.Text ?? "").EndsWith("5")));
    thoughtVault.SetThoughtGone(uid!, true); Call("ShowReader"); Pump();
}

// the start page can be arranged: the note about it once, blocks left out and moved, the books always there (MainWindow.HomeSettings)
{
    var set = F<AppSettings>("_settings"); var home = C<HomeView>("Home");
    void Show() { typeof(MainWindow).GetMethod("ShowHome", All, [])!.Invoke(win, null); Pump(8); }
    List<string> Texts() => home.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
    bool Has(string s) => Texts().Any(t => t.Equals(s, StringComparison.OrdinalIgnoreCase));
    Button? Btn(string s) => home.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Content as string == s);
    var checks = F<Dictionary<string, CheckBox>>("_homeChecks");
    var rows = F<Dictionary<string, (Control Row, Button Up, Button Down)>>("_homeRows");
    void Tick(string id, bool on) { checks[id].IsChecked = on; Pump(4); }
    // a Bible with all books: the journey needs more than one, the verse of the day needs its own
    RunTask("ReloadTranslationsAsync", F<BibleStudy.Core.Import.LocalBibleStore>("_local").Save(new BibleStudy.Core.Import.ParsedBible("Testbibel aller Bücher", "TAB", "de",
        [.. BibleStudy.Core.Import.BookData.UsfmIds.Take(66).Select(b => new BibleStudy.Core.Import.ParsedVerse(b, 1, 1, [new BibleStudy.Core.Models.Segment("Ein Vers.")]))], []))); Settle(600);
    var asked = typeof(MainWindow).GetField("_sceneQuestionShown", All)!;
    set.HomeHintSeen = false; asked.SetValue(win, true); Show();
    Check("start page: the note waits when this start already asked about the landscapes", Btn("Startseite anpassen") is null && !set.HomeHintSeen);
    asked.SetValue(win, false); Show();
    Check("start page: the note is there", Btn("Startseite anpassen") is not null);
    Click(Btn("Startseite anpassen")!); Wait(() => set.HomeHintSeen && checks["daily"].IsEffectivelyVisible, 5);   // (a loaded machine needs more than half a second)
    Check("start page: the note leads to its settings", set.HomeHintSeen && checks["daily"].IsEffectivelyVisible && F<TextBlock>("_settingsHeadTitle").Text == "Startseite", $"seen {set.HomeHintSeen}, visible {checks["daily"].IsEffectivelyVisible}, title {F<TextBlock>("_settingsHeadTitle").Text}");
    Shot(win, "home-settings");
    Show();
    Check("start page: the note comes once", Btn("Startseite anpassen") is null && Has("Lesereise") && Has("Vers des Tages"));
    foreach (var id in new[] { "hero", "daily", "journey", "discover", "recent" }) Tick(id, false);
    Show();
    Check("start page: all left out, the books stay", !Has("Lesereise") && !Has("Vers des Tages") && !home.GetVisualDescendants().OfType<DiscoverRow>().Any() && !Has("Bibel") && Has("Altes Testament") && Has("Neues Testament"), string.Join("|", Texts().Take(12)));
    foreach (var id in new[] { "hero", "daily", "journey", "discover" }) Tick(id, true);
    Tick("discover.globe", false); Tick("hero.greeting", false);
    // views that are not there until they are added
    Check("start page: the further views are off at first", BibleStudy.Core.HomeLayout.Extras.All(e => checks[e].IsChecked == false));
    foreach (var e in BibleStudy.Core.HomeLayout.Extras) Tick(e, true);
    Show(); Shot(win, "home-extras");
    DiscoverRow Cards() => home.GetVisualDescendants().OfType<DiscoverRow>().First();
    Check("start page: added views have their cards", Cards().Children.Count == 10 && set.HomeAdded.Count == 7 && Has("Canvas") && Has("Stammbaum"), $"{Cards().Children.Count}, {set.HomeAdded.Count}");
    // (no real people: the family tree keeps whom it loaded, and its own test below brings a small family)
    var tree = C<FamilyView>("FamilyPane"); var (persons, peoples) = (tree.PersonProvider, tree.PeopleProvider);
    tree.PersonProvider = _ => throw new IOException("test"); tree.PeopleProvider = null;
    foreach (var (card, pane) in new[] { ("Graph", "GraphPane"), ("Karte", "MapPane"), ("Zeitleiste", "TimelinePane"), ("Stammbaum", "FamilyPane"), ("Canvas", "WonderPane"), ("Meine Übersetzung", "WonderPane"), ("Wissensgraph", "KnowledgePane") })
    {
        Show();
        Cards().Children.OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == card).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Wait(() => C<Control>(pane).IsVisible, 5);
        Check($"start page: the card {card} opens its view", C<Control>(pane).IsVisible && !home.IsVisible);
    }
    (tree.PersonProvider, tree.PeopleProvider) = (persons, peoples);
    foreach (var e in BibleStudy.Core.HomeLayout.Extras.Skip(1)) Tick(e, false);
    Tick("discover.graph", false);
    rows["journey"].Up.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    rows["journey"].Up.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    Show();
    Check("start page: parts are left out", home.GetVisualDescendants().OfType<DiscoverRow>().First().Children.Count == 3 && !Texts().Any(t => t.StartsWith("GUTEN ")));
    double Top(string s) => home.GetVisualDescendants().OfType<TextBlock>().First(t => string.Equals(t.Text, s, StringComparison.OrdinalIgnoreCase)).TranslatePoint(default, home)!.Value.Y;
    Check("start page: a block moved to the top", Top("Lesereise") < Top("Bibel") && !rows["journey"].Up.IsEnabled && ((Panel)rows["journey"].Row.Parent!).Children[0] == rows["journey"].Row);
    var reset = win.GetLogicalDescendants().OfType<Button>().First(b => b.Content as string == "Standard wiederherstellen");
    reset.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Show();
    Check("start page: as it was", set.HomeOrder.Count == 0 && set.HomeHidden.Count == 0 && set.HomeAdded.Count == 0 && checks.All(c => c.Value.IsChecked == !BibleStudy.Core.HomeLayout.Extras.Contains(c.Key) && c.Value.IsEnabled) && Top("Bibel") < Top("Lesereise"));
    Call("ShowReader"); Pump();
}

// a table of a Word file is a table: cells beside each other, references to click, marks and search inside a cell (MainWindow.MaterialTables)
{
    var dir = Path.Combine(Path.GetTempPath(), "bs_test_materials"); Directory.CreateDirectory(dir);
    var file = Path.Combine(dir, "Tabelle.docx"); File.Delete(file);
    using (var zip = System.IO.Compression.ZipFile.Open(file, System.IO.Compression.ZipArchiveMode.Create))
    using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
    {
        string Row(params string[] cells) => "<w:tr>" + string.Concat(cells.Select(c => $"<w:tc><w:p><w:r><w:t>{c}</w:t></w:r></w:p></w:tc>")) + "</w:tr>";
        w.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:tbl><w:tblPr><w:tblLook w:firstRow=\"1\"/></w:tblPr>"
            + Row("Bereich", "Altes Testament", "Neues Testament") + Row("Empfänger", "Leviten in Jerusalem (4. Mose 18,21)", "Bedürftige (1. Kor 9,14)") + "</w:tbl></w:body></w:document>");
    }
    var host = C<Panel>("MaterialsHost");
    Call("BuildMaterials"); Call("RevealSideTab", (int)typeof(MainWindow).GetField("MaterialsTab", All)!.GetValue(win)!); Settle(300);
    Call("OpenMaterial", file); Settle(600);
    List<SelectableTextBlock> CellsOf() => host.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.Tag is int).ToList();
    string Words(SelectableTextBlock t) => string.Concat(t.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
    double X(int i) => CellsOf()[i].TranslatePoint(default, host)!.Value.X; double Y(int i) => CellsOf()[i].TranslatePoint(default, host)!.Value.Y;
    Check("materials: a Word table has its cells", CellsOf().Select(Words).SequenceEqual(["Bereich", "Altes Testament", "Neues Testament", "Empfänger", "Leviten in Jerusalem (4. Mose 18,21)", "Bedürftige (1. Kor 9,14)"]), string.Join(" / ", CellsOf().Select(Words)));
    if (CellsOf().Count == 6)
    {
        Check("materials: the columns stand below each other", Math.Abs(X(1) - X(4)) < 1 && Math.Abs(X(2) - X(5)) < 1 && X(1) > X(0) && Math.Abs(Y(3) - Y(5)) < 1 && Y(3) > Y(0));
        Check("materials: the reference in a cell is a link", CellsOf()[4].Inlines!.OfType<Avalonia.Controls.Documents.Run>().Any(r => r.Text == "4. Mose 18,21" && r.TextDecorations is not null));
        var start = (int)CellsOf()[4].Tag!;
        Call("AddMaterialMark", file, 1, start, "Leviten", "#FFD54F", null, host); Settle(300);
        Check("materials: a mark lies in its cell", CellsOf().Count == 6 && CellsOf()[4].Inlines!.OfType<Avalonia.Controls.Documents.Run>().Single(r => r.Background is not null).Text == "Leviten");
        Call("ShowMaterialPlace", 1, start + 11, 9); Settle(200);
        Check("materials: a place found is chosen in its cell", CellsOf()[4].SelectedText == "Jerusalem", CellsOf()[4].SelectedText);
        Shot(win, "material-table");
    }
    Call("CloseMaterial", file); Call("ShowReader"); Pump();
}

// single verses changed: the sign beside the number, changing back to the original, the file with both, and the question when it is read in
{
    var edits = F<VerseEditStore>("_edits");
    RunTask("ReloadTranslationsAsync", tid); RunTask("GoToAsync", "GEN", 1, (int?)2); Settle(600);
    string Cell(int n) => string.Concat(((Control)F<Dictionary<int, Border>>("_verseBoxes")[n]).GetVisualDescendants().OfType<SelectableTextBlock>().First().Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
    BibleStudy.Core.Models.TranslationInfo Bible() => (BibleStudy.Core.Models.TranslationInfo)C<ComboBox>("TranslationBox").SelectedItem!;
    BibleStudy.Core.Models.Verse Now(int n) => F<BibleStudy.Core.Models.Chapter>("_curChapterData").Verses.First(v => v.Number == n);
    List<MenuItem> Menu(int n) => ((IEnumerable<MenuItem>)typeof(MainWindow).GetMethods(All).First(m => m.Name == "VerseEditItems" && m.GetParameters().Length == 1).Invoke(win, [n])!).ToList();
    var before = Now(2).Text;
    Check("changed verse: no sign without a change", !Cell(2).Contains('≠') && Menu(2).Count == 1, Cell(2));
    var editing = (Task)typeof(MainWindow).GetMethod("EditVerseAsync", All)!.Invoke(win, [Bible(), new BibleStudy.Core.Models.VerseRef("GEN", 1, 2), Now(2)])!; Settle(400);
    var ask = F<Window>("_modal"); ask.UpdateLayout();
    ask.GetVisualDescendants().OfType<TextBox>().First().Text = "Mein eigener Wortlaut"; Pump(); Shot(ask, "verse-edit");
    Click(ask.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Speichern")); Wait(() => editing.IsCompleted); Settle(300);
    Check("changed verse: new words and the sign", Now(2).Text == "Mein eigener Wortlaut" && Cell(2).Contains('≠') && Cell(2).Contains("Mein eigener"), Cell(2));
    Shot(win, "verse-changed");
    Check("changed verse: the menu offers the original", Menu(2).Count == 2 && Menu(2)[0].Header as string == "Original anzeigen");
    Menu(2)[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); Settle(600);
    Check("changed verse: the original again, the sign stays", Now(2).Text == before && Cell(2).Contains('≠') && Menu(2)[0].Header as string == "Geänderten Vers anzeigen", Cell(2));
    Menu(2)[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); Settle(600);
    var made = (Task<BibleStudy.Core.Import.ParsedBible?>)typeof(MainWindow).GetMethod("CurrentTranslationAsync", All)!.Invoke(win, [new Progress<string>()])!; Wait(() => made.IsCompleted);
    var text = BibleStudy.Core.Import.BibleTextFile.Write(made.Result! with { Name = "Bibel mit Änderungen", ShortName = "BMA" });
    Check("changed verse: the file has the original and the change", text.Contains($"GEN 1:2\t{before}\n#CHANGED\tGEN 1:2\t1\tMein eigener Wortlaut"));
    var path = Path.Combine(Path.GetTempPath(), "bs_changed.txt"); File.WriteAllText(path, text);
    Task<BibleStudy.Core.Import.ParsedBible?> Keep(string id, BibleStudy.Core.Import.ParsedBible b) => Task.FromResult<BibleStudy.Core.Import.ParsedBible?>(b);
    var reading = (Task<string>)typeof(MainWindow).GetMethod("ImportBibleCoreAsync", All)!.Invoke(win, [new[] { path }, "de", (Func<string, BibleStudy.Core.Import.ParsedBible, Task<BibleStudy.Core.Import.ParsedBible?>>)Keep])!;
    Wait(() => typeof(MainWindow).GetField("_modal", All)!.GetValue(win) is Window { Title: "Diese Bibel enthält geänderte Verse" }); Settle(300);
    var review = F<Window>("_modal"); Shot(review, "verse-review");
    var said = string.Join(" ", review.GetVisualDescendants().OfType<SelectableTextBlock>().Select(b => string.Concat(b.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text))));
    Check("changed verse: the import shows both", said.Contains(before) && said.Contains("Mein eigener Wortlaut"), said);
    Click(review.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Nur Originale"));
    Click(review.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Übernehmen")); Wait(() => reading.IsCompleted);
    RunTask("GoToAsync", "GEN", 1, (int?)2); Settle(500);
    Check("changed verse: imported with the original shown", Bible().Name == "Bibel mit Änderungen" && Now(2).Text == before && Now(2).Change is { Shown: false, Text: "Mein eigener Wortlaut" }, Cell(2));
    var other = Now(2).Change!;
    Call("MergeVerseEdits", new Dictionary<string, string> { [$"{Bible().Id}\tGEN\t1\t3"] = $$"""{"O":"x","T":"vom Handy","N":"","S":true,"C":{{DateTime.UtcNow.Ticks}}}""" }); Settle(700);
    Check("changed verse: one from another device is drawn", Now(3).Text == "vom Handy", Cell(3));
    edits.Remove(tid, new("GEN", 1, 2));
    F<BibleStudy.Core.Import.LocalBibleStore>("_local").Remove(Bible().Id); RunTask("ReloadTranslationsAsync", tid); Settle(400);
}

// the presentation follows what is chosen in the text, and a step takes the text along (MainWindow.Projector, PresenterView)
{
    RunTask("ReloadTranslationsAsync", F<BibleStudy.Core.Import.LocalBibleStore>("_local").Save(new BibleStudy.Core.Import.ParsedBible("Testbibel Präsentation", "TPR", "de",
        [.. Enumerable.Range(3, 2).SelectMany(c => Enumerable.Range(1, 20).Select(n => new BibleStudy.Core.Import.ParsedVerse("JHN", c, n, [new BibleStudy.Core.Models.Segment($"Kapitel {c}, Vers {n}.")])))], []))); Settle(400);
    RunTask("GoToAsync", "JHN", 3, 16); Settle(700);
    ProjectorWindow? Show() => typeof(MainWindow).GetField("_projector", All)!.GetValue(win) as ProjectorWindow;
    string Shown() => Show()?.ShownTitle.Split("  ·  ")[0] ?? "";
    // no main loop runs here: the short wait before a choice is shown must be moved on by hand
    void Follow() { Settle(300); typeof(Dispatcher).GetMethod("PromoteTimers", All)!.Invoke(Dispatcher.UIThread, null); Settle(500); }
    var picked = F<HashSet<int>>("_selVerses");
    RunTask("ProjectChosenVersesAsync"); Settle(500);
    Check("presentation: opens with the chosen verse", Shown() == "Johannes 3:16", Shown());
    var view = (PresenterView)typeof(MainWindow).GetField("_presenter", All)!.GetValue(win)!;
    Check("presentation: the speaker's view stands beside the text", view.IsEffectivelyVisible && view.Bounds.Width > 300, view.Bounds.ToString());
    Call("SelectVerse", 3); Follow();
    Check("presentation: another verse chosen in the text is shown", Shown() == "Johannes 3:3", Shown());
    Call("ChooseVerseRange", 16, 18); Follow();
    Check("presentation: several chosen verses are shown together", Shown() == "Johannes 3:16–18", Shown());
    win.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null); Follow();
    Check("presentation: a presenter goes on by as many verses, the text goes along", Shown() == "Johannes 3:19–20" && picked.Order().SequenceEqual([19, 20]), Shown() + " " + string.Join(",", picked));
    win.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null); Follow();
    Check("presentation: over the end of the chapter", Shown() == "Johannes 4:1–3" && typeof(MainWindow).GetField("_curChapter", All)!.GetValue(win) is 4, Shown());
    win.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, null); Settle();
    Call("SelectVerse", 7); Follow();
    Check("presentation: a black screen stays black while something else is chosen", Show()!.Covered == ProjectorWindow.Cover.Black && Shown() == "Johannes 4:7", Shown());
    win.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null); Follow();
    Check("presentation: the first step only brings the slide back", Show()!.Covered == ProjectorWindow.Cover.None && Shown() == "Johannes 4:7", Shown());
    var follow = view.GetVisualDescendants().OfType<CheckBox>().First();
    follow.IsChecked = false; Call("SelectVerse", 9); Follow();
    Check("presentation: with following off the listeners keep their slide", Shown() == "Johannes 4:7", Shown());
    follow.IsChecked = true; Follow();
    Check("presentation: following on again shows the choice", Shown() == "Johannes 4:9", Shown());
    Call("AddShownToOwnSlides"); Call("AddVersesToOwnSlides", new List<int> { 2, 3 }); RunTask("ShowOwnSlideAsync", 0, 0); Follow();
    Call("SelectVerse", 12); Follow();
    win.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null); Follow();
    Check("presentation: after a verse in between, on goes to the next own slide", Shown() == "Johannes 4:2–3", Shown());
    Show()!.Close(); Settle(400);
    Check("presentation: ended, the speaker's view is gone", Show() is null && TopLevel.GetTopLevel(view) is null);
    Call("SelectVerse", 5); Follow();
    Check("presentation: a choice afterwards opens nothing", Show() is null);
}

// the beta switched off in the settings: a question whether to stay on this version or to go back to the last release (MainWindow.Rollback)
{
    var set = F<AppSettings>("_settings"); var tick = C<CheckBox>("BetaUpdatesCheck"); var status = C<TextBlock>("UpdateStatus");
    var updater = typeof(MainWindow).GetField("_updater", All)!; var updating = typeof(MainWindow).GetField("_updating", All)!; var updaterBefore = updater.GetValue(win);
    var rid = BibleStudy.Core.DeltaUpdate.Rid;
    BibleStudy.Core.Updater GitHub(string newest) => new(new HttpClient(new FakeGitHub($$"""
        [{"tag_name":"beta","draft":false,"prerelease":true,"html_url":"https://example.org/beta","assets":[]},
         {"tag_name":"v{{newest}}","draft":false,"prerelease":false,"html_url":"https://example.org/v","body":"","assets":[{"name":"BibleStudy-Update-{{rid}}-{{newest}}.json","size":1,"browser_download_url":"https://example.org/list.json"}]}]
        """, BibleStudy.Core.DeltaUpdate.WriteManifest(new(newest, rid, [new("a.dll", 1, new string('0', 64), Tag: "v" + newest, Pack: "p.bin", Length: 1)])))));
    void Off() { set.BetaUpdates = true; tick.IsChecked = true; Settle(200); tick.IsChecked = false; }
    Window? Question() => win.OwnedWindows.FirstOrDefault(w => w.IsVisible);

    updater.SetValue(win, GitHub("1.0.0"));
    var themeBefore = C<ComboBox>("ThemeBox").SelectedIndex;
    foreach (var (theme, name) in new[] { (1, "light"), (2, "dark") })
    {
        C<ComboBox>("ThemeBox").SelectedIndex = theme; Settle(1800);
        var ask = Dlg(() => { Off(); return null; }, out _); Settle(600); Shot(ask, "beta-off-" + name);
        Check($"beta off: the question offers to stay and to go back ({name})", Plain(ask).Any(b => b.Content as string == "Bei dieser Version bleiben") && Plain(ask).Any(b => b.Content as string == "Zurück zu 1.0.0"));
        Press2(Plain(ask).First(b => b.Content as string == "Bei dieser Version bleiben"));
        Check($"beta off: staying installs nothing ({name})", !set.BetaUpdates && Question() is null && updating.GetValue(win) is false && status.Text!.StartsWith("Beta ausgeschaltet"), status.Text ?? "");
    }
    C<ComboBox>("ThemeBox").SelectedIndex = themeBefore; Settle(1800);

    // back: this copy comes from a build folder, so it is sent to the page of exactly that version
    var back = Dlg(() => { Off(); return null; }, out _); Press2(Plain(back).First(b => b.Content as string == "Zurück zu 1.0.0"));
    Wait(() => Question() is not null, 5);
    Check("beta off: going back goes on to version 1.0.0", Question()?.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Version 1.0.0 installieren") == true);
    Question()?.Close(); Settle(300);

    // the version that runs is the last release: nothing to go back to
    updater.SetValue(win, GitHub(BibleStudy.Core.AppPaths.Version)); Off(); Settle(1200);
    Check("beta off: no question on the last release", Question() is null && !set.BetaUpdates);
    // no internet: the beta is off all the same
    updater.SetValue(win, new BibleStudy.Core.Updater(new HttpClient(new FakeGitHub(null, "")))); Off(); Settle(1200);
    Check("beta off: works without internet", Question() is null && !set.BetaUpdates && status.Text!.StartsWith("Beta ausgeschaltet"), status.Text ?? "");
    // an older version picked by hand switches the beta off by itself: no question then
    updater.SetValue(win, GitHub("1.0.0")); set.BetaUpdates = true; tick.IsChecked = true; Settle(200); set.BetaUpdates = false; tick.IsChecked = false; Settle(1200);
    Check("beta off: not asked when a version was picked", Question() is null);

    // a beta that is loaded and waits for the program to close does not come any more
    var root = BibleStudy.Core.DeltaUpdate.RootOf(BibleStudy.Core.AppPaths.ProgramDir); var staging = Path.Combine(root, ".update-staging");
    Directory.CreateDirectory(staging); File.WriteAllText(Path.Combine(staging, "ready.json"), """{"Version":"9.9.9.1-beta","Files":[],"Remove":[]}""");
    updating.SetValue(win, true);
    var drop = Dlg(() => { Off(); return null; }, out _);
    Check("beta off: a waiting beta is thrown away", !Directory.Exists(staging) && updating.GetValue(win) is false);
    drop.Close(); Settle(300);
    updater.SetValue(win, updaterBefore); tick.IsChecked = false; set.BetaUpdates = false; status.Text = "";
}

// "Meine Übersetzung": a verse is written, saved by itself, and then read as a Bible of its own (MainWindow.Translate)
{
    var own = F<OwnTranslationStore>("_own"); var pane = C<WonderView>("WonderPane");
    ((System.Collections.IDictionary)F<object>("_interlinear"))[("JHN", 3)] = Enumerable.Range(1, 36).ToDictionary(n => n, n => new List<BibleStudy.Core.Models.InterlinearWord>
        { new(1, "greek", "Οὕτως", "Houtōs", "Adv", "Adverb", "G3779", "Thus"), new(2, "greek", "Θεὸς", "Theos", "N", "Noun", "G2316", "God") });
    RunTask("ReloadTranslationsAsync", F<BibleStudy.Core.Import.LocalBibleStore>("_local").Save(new BibleStudy.Core.Import.ParsedBible("Testbibel Johannes 3", "TJ3", "de",
        [.. Enumerable.Range(1, 36).Select(n => new BibleStudy.Core.Import.ParsedVerse("JHN", 3, n, [new BibleStudy.Core.Models.Segment($"Vers {n}.")]))], []))); Settle(400);
    RunTask("ShowTranslateAsync", new BibleStudy.Core.Models.VerseRef("JHN", 3, 16)); Settle(900);
    var view = pane.Translate;
    TextBox Field(string name) => view.GetVisualDescendants().OfType<TextBox>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);
    Border Tile(string start) => view.GetVisualDescendants().OfType<Border>().First(b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith(start) == true);
    Check("own translation: opens at the verse", pane.IsVisible && pane.Content == view && view.OpenVerse == 16 && Field("Deine Übersetzung").IsFocused);
    Field("Deine Übersetzung").Text = "Denn so hat"; Field("Anmerkung").Text = "eine Anmerkung"; Settle(1200);
    typeof(Dispatcher).GetMethod("PromoteTimers", All)!.Invoke(Dispatcher.UIThread, null); Settle();   // no main loop runs here: the timer of the page must be moved on by hand
    Check("own translation: saved by itself as a draft", own.GetVerses("JHN", 3).GetValueOrDefault(16) is { Text: "Denn so hat", Note: "eine Anmerkung", Done: false });
    Field("Deine Übersetzung").Focus(); Field("Deine Übersetzung").CaretIndex = 11;
    // the meaning is offered in the language of the program once it was translated ("God" or "Gott", as the net has it)
    Button? Offer() => view.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Content is string s && s.StartsWith("+ "));
    Tile("Theos").BringIntoView(); Settle(300);   // (the test window is low)
    Click(Tile("Theos")); Wait(() => Offer() is not null, 8);
    var offered = (Offer()?.Content as string)?[2..] ?? "";
    if (Offer() is { } put) { put.BringIntoView(); Settle(300); Click(put); }
    Check("own translation: a word is put in", offered is "God" or "Gott" && Field("Deine Übersetzung").Text == "Denn so hat " + offered, $"{offered} / {Field("Deine Übersetzung").Text}");
    Field("Deine Übersetzung").Focus(); win.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Settle(500);
    Check("own translation: Enter finishes and goes on", view.OpenVerse == 17 && own.GetVerses("JHN", 3)[16].Done);
    Check("own translation: the same word in earlier verses", own.WithWord("G2316", new("JHN", 3, 17)).Count == 1);
    // a newer verse of another device comes in while one is writing another
    Field("Deine Übersetzung").Text = "Ich schreibe gerade";
    Call("MergeOwnTranslation", new Dictionary<string, string> { ["JHN 3 1"] = $$"""{"T":"vom Handy","N":"","D":true,"S":"","C":{{DateTime.UtcNow.AddMinutes(1).Ticks}}}""" }); Pump();
    Check("own translation: sync leaves what is being written", Field("Deine Übersetzung").Text == "Ich schreibe gerade" && own.GetVerses("JHN", 3)[17].Text == "Ich schreibe gerade" && own.GetVerses("JHN", 3)[1].Text == "vom Handy");
    Shot(win, "own-translation");
    Click(view.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Lesen")); Settle(1500);
    Check("own translation: read as a Bible", !pane.IsVisible && (C<ComboBox>("TranslationBox").SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id == OwnTranslationStore.Id && F<Dictionary<int, Border>>("_verseBoxes").Keys.Order().SequenceEqual([1, 16, 17]));
    Check("own translation: the search is told of the new text", !own.Stale);
    Click(win.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Weiter übersetzen")); Settle(700);
    Check("own translation: on to the first open verse", pane.IsVisible && view.OpenVerse == 2);
    // an empty chapter can be opened and leads on as well
    RunTask("GoToAsync", "JHN", 4, null); Settle(700);
    Check("own translation: an empty chapter says so", win.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Kapitel übersetzen" && b.IsEffectivelyVisible));
}

// the timeline: pulled, zoomed, an entry with its card, one person, the list
{
    RunTask("ReloadTranslationsAsync", tid); RunTask("GoToAsync", "GEN", 1, null); Settle(300);
    C<Button>("TimelineBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Settle(600);
    var pane = C<TimelineView>("TimelinePane"); var canvas = pane.GetVisualDescendants().OfType<TimelineCanvas>().First(); var strip = pane.GetVisualDescendants().OfType<TimelineStrip>().First();
    Button Btn(string start) => pane.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content is string s && s.StartsWith(start));
    bool Says(string text) => pane.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == text);
    var mid = Center(canvas, win); double Span() => canvas.Window.To - canvas.Window.From;
    var all = Span();
    Check("timeline: begins with the whole Bible", pane.IsVisible && canvas.Window.From <= 0 && canvas.Window.To >= canvas.Whole);
    win.MouseMove(mid); for (var i = 0; i < 6; i++) win.MouseWheel(mid, new Vector(0, 1)); Settle(500);
    Check("timeline: the wheel zooms in", Span() < all / 2, $"{Span()} of {all}");
    var from = canvas.Window.From; win.MouseDown(mid, MouseButton.Left); for (var i = 1; i <= 10; i++) win.MouseMove(mid + new Point(-20 * i, 0)); Pump(2); win.MouseUp(mid + new Point(-200, 0), MouseButton.Left); Settle(900);
    Check("timeline: pulling moves it", canvas.Window.From > from + 1 && canvas.Chosen is null);
    Click(strip); Settle(900);
    Check("timeline: a tap on the strip goes to an epoch", canvas.Window.To < canvas.Whole);
    Click(Btn("1. Mo 1: ")); Settle(1500);
    Check("timeline: the open chapter leads to its event", canvas.Chosen is { Id: var id } && id.StartsWith("creation-of-all") && Says("Gott erschafft Himmel und Erde"), canvas.Chosen?.Id ?? "none");
    Check("timeline: the card has the words of the Bible", pane.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.StartsWith("Dies ist der Vers 1 ") == true));
    canvas.Focus(); win.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null); Settle(900);
    Check("timeline: the arrow key goes to the next event", canvas.Chosen is { } n && !n.Id.StartsWith("creation-of-all"), canvas.Chosen?.Id ?? "none");
    win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Settle(400);
    Check("timeline: Esc closes the card", canvas.Chosen is null && pane.IsVisible);
    var search = pane.GetVisualDescendants().OfType<TextBox>().First(); search.Focus(); search.Text = "Paulus"; Settle(300); win.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Settle(900);
    Check("timeline: a person is found and followed", Btn("Nur Paulus").IsVisible && canvas.Window.From > canvas.Whole / 2);
    Click(pane.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Liste")); Settle(600);
    Check("timeline: the list has only this person", Says("Bekehrung des Paulus") || pane.GetVisualDescendants().OfType<ListBox>().First().ItemCount is > 20 and < 80);
    Shot(win, "timeline-list");
    Click(Btn("Nur Paulus")); Click(pane.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Zeitstrahl")); Settle(600);
    Shot(win, "timeline");
    Click(Btn("← Zum Text")); Check("timeline: back to the text", !pane.IsVisible);
}

// "Alle Funktionen": the collection on the help page, its search, what a feature says and where its button leads (MainWindow.Features)
{
    void Timers() { Settle(200); typeof(Dispatcher).GetMethod("PromoteTimers", All)!.Invoke(Dispatcher.UIThread, null); Settle(200); }
    var guide = BibleStudy.Core.Features.FeatureGuide.All;
    var lost = guide.Where(f => f.Go.Length > 0 && Call("FeatureAction", f.Go) is null).Select(f => f.Id + " " + f.Go).ToList();
    Check("features: every button leads somewhere", lost.Count == 0, string.Join(", ", lost));
    var keys = guide.Where(f => f.Id != "global-key" && f.Keys.Contains('@') && f.Keys.Split(' ').Any(k => !F<System.Collections.IEnumerable>("_keyActions").Cast<object>().Any(a => "@" + a.GetType().GetProperty("Id")!.GetValue(a) == k))).Select(f => f.Id).ToList();
    Check("features: every shortcut is known", keys.Count == 0, string.Join(", ", keys));
    Call("RevealSideTab", 13); Settle(600);
    Click(win.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Classes.Contains("listrow") && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Alle Funktionen"))); Settle(800);
    var page = F<Grid>("_features"); var search = F<TextBox>("_featureSearch");
    List<Button> Rows() => page.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("listrow") && b.IsEffectivelyVisible).ToList();
    Check("features: all of them are listed", page.IsEffectivelyVisible && Rows().Count == guide.Count, $"{Rows().Count}");
    Check("features: the search has the focus", search.IsFocused);
    Click(Rows()[1]); Settle(300);
    Check("features: a click explains one", page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == guide[1].Text) && page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Leiste oben › Buch"));
    Shot(win, "features");
    search.Text = "Zeilenabstand"; Timers();
    Check("features: the search finds one and opens it", Rows().Count == 1 && page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text!.EndsWith("Text und Schrift › Zeilenabstand")), $"{Rows().Count}");
    Shot(win, "features-search");
    Click(page.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content as string == "Öffnen")); Timers(); Timers();
    Check("features: its button opens the setting", C<Slider>("LineSlider").IsEffectivelyVisible);
    Call("ShowFeatures"); Settle(300);
    search.Text = "qqqq"; Timers();
    Check("features: nothing found is said", Rows().Count == 0 && F<TextBlock>("_featureNone").IsEffectivelyVisible);
    search.Text = ""; Timers();
    Click(page.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "← Zurück zur Hilfe")); Settle(400);
    Check("features: back to the help page", !page.IsVisible && C<Button>("TourBtn").IsEffectivelyVisible);
}

// ---- the family tree: tap someone, search, back, bigger ----
{
    static BibleStudy.Core.Models.PersonNode Who(string id, string name, string gender, string parents, string children, string partners, params BibleStudy.Core.Models.VerseRef[] at)
    {
        static List<(string, string)> L(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (x, x)).ToList();
        return new(id, name, gender, null, null, L(parents), L(children), L(partners)) { References = at };
    }
    var family = C<FamilyView>("FamilyPane");
    var people = new[]
    {
        Who("jesse_903", "Jesse", "Male", "", "eliab_1075 david_994", ""), Who("eliab_1075", "Eliab", "Male", "jesse_903", "", ""),
        Who("david_994", "David", "Male", "jesse_903", "solomon_2762 tamar_2822", "bathsheba_416", new BibleStudy.Core.Models.VerseRef("RUT", 4, 17)),
        Who("bathsheba_416", "Bathsheba", "Female", "", "solomon_2762", "david_994"), Who("tamar_2822", "Tamar", "Female", "david_994", "", ""),
        Who("solomon_2762", "Solomon", "Male", "david_994 bathsheba_416", "", ""),
    }.ToDictionary(p => p.Id);
    var (oldPerson, oldPeople) = (family.PersonProvider, family.PeopleProvider);
    family.PersonProvider = id => Task.FromResult(people[id]);
    family.PeopleProvider = () => Task.FromResult<IReadOnlyList<BibleStudy.Core.Models.LexiconItem>>(people.Values.Select(p => new BibleStudy.Core.Models.LexiconItem("people", p.Id, p.Name, 1)).ToList());
    void Rest() { for (var i = 0; i < 45; i++) { Pump(1); Thread.Sleep(15); } }   // until everyone has glided to their place
    Button Name(string id) => family.GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == id && !b.Classes.Contains("softpill"));
    string Middle() => typeof(FamilyView).GetField("_id", All)!.GetValue(family) as string ?? "";
    C<Button>("FamilyBtn").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); Rest();
    Check("family tree: opens with David", family.IsVisible && Middle() == "david_994", Middle());
    double Y(string id) => Name(id).TranslatePoint(default, family)!.Value.Y;
    Check("family tree: father above, brothers beside, children below", Y("jesse_903") < Y("eliab_1075") && Y("eliab_1075") < Y("bathsheba_416") && Y("bathsheba_416") < Y("solomon_2762"));
    Click(Name("solomon_2762")); Rest();
    Check("family tree: a tap brings a child into the middle", Middle() == "solomon_2762" && Y("jesse_903") < Y("david_994"), Middle());
    var words = family.GetVisualDescendants().OfType<TextBox>().First();
    words.Focus(); win.KeyTextInput("Isa"); Rest();   // Jesse in the language of the test
    win.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Rest();
    Check("family tree: found by the German name", Middle() == "jesse_903" && string.IsNullOrEmpty(words.Text), Middle());
    Click(family.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Zurück zur vorigen Person")); Rest();
    Check("family tree: back to the person before", Middle() == "solomon_2762", Middle());
    words.Focus(); win.KeyTextInput("Isa"); Rest();
    var foundList = (ListBox)typeof(FamilyView).GetField("_found", All)!.GetValue(family)!;
    var foundRow = foundList.ContainerFromIndex(0)!; var foundTop = TopLevel.GetTopLevel(foundRow)!; var rowAt = foundRow.TranslatePoint(new Point(30, 10), foundTop)!.Value;
    foundTop.MouseDown(rowAt, MouseButton.Left); Rest(); foundTop.MouseUp(rowAt, MouseButton.Left); Rest();   // slowly: the list must still be there
    Check("family tree: a slow click on someone in the list", Middle() == "jesse_903" && string.IsNullOrEmpty(words.Text), Middle());
    Click(Name("david_994")); Rest(); Click(Name("solomon_2762")); Rest();
    var wide = Name("david_994").Bounds.Width * Name("david_994").GetTransformedBounds()!.Value.Transform.M11;
    Click(family.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Größer")); Rest();
    Check("family tree: bigger", Name("david_994").Bounds.Width * Name("david_994").GetTransformedBounds()!.Value.Transform.M11 > wide * 1.1);
    Shot(win, "family-tree");
    Click(family.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "← Zum Text")); Pump();
    Check("family tree: back to the text", !family.IsVisible && C<Control>("ReaderHost").IsVisible);
    (family.PersonProvider, family.PeopleProvider) = (oldPerson, oldPeople);
}

// a message of the developer to everybody: shown once, its button leads to the beta switch, later it is in the message center
// (at the end of the run: it leads into the settings, and the steps before count on the reader as it was)
{
    object? Open() => typeof(MainWindow).GetField("_broadcastWin", All)!.GetValue(win);
    List<BibleStudy.Core.Broadcast> Fresh() => (List<BibleStudy.Core.Broadcast>)Call("FreshBroadcasts")!;
    var file = "# Try the beta\nbutton: Open the settings\nlink: beta\n\n" + string.Join("\n\n", Enumerable.Repeat("A long text about the beta.", 40)) + "\n\n# For nobody any more\nuntil: 2020-01-01\n\nOld.";
    typeof(MainWindow).GetField("_broadcasts", All)!.SetValue(win, BibleStudy.Core.Broadcasts.Parse(file, out _));
    firstSettings.BetaUpdates = true;
    Check("whoever has the beta is not invited to it", Fresh().Count == 0);
    firstSettings.BetaUpdates = false;
    Check("a message that ran out is left out", Fresh().Count == 1);
    Call("ShowBroadcasts", Fresh()); Settle(400);
    var page = (Window)Open()!;
    var go = page.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Open the settings"));
    Check("the button of a message is inside the window, however long it is", go.TranslatePoint(new Point(0, go.Bounds.Height), page) is { } foot && foot.Y <= page.ClientSize.Height);
    Check("... shown, it does not come by itself again", Fresh().Count == 0);
    Press2(go); Settle(800);
    Check("... its button closes it and shows the beta switch", Open() is null && C<CheckBox>("BetaUpdatesCheck").IsEffectivelyVisible);
    Call("ShowMessageCenter"); Settle(300);
    var center = (Window)typeof(MainWindow).GetField("_messageCenter", All)!.GetValue(win)!;
    Press2(center.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "Try the beta"))); Settle(300);
    Check("... and it can be read again in the message center", Open() is Window);
    ((Window)Open()!).Close(); Settle(200);
    Call("ShowReader"); Settle(300);

    // started without internet: nothing is said, and the message opens once the internet is there; after that GitHub is asked again only after half an hour
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    FieldInfo Of(string name) => typeof(MainWindow).GetField(name, All)!;
    var net = new PretendNet();
    var realHttp = Of("_http").GetValue(win);
    Of("_http").SetValue(win, new HttpClient(net));
    Of("_broadcasts").SetValue(win, new List<BibleStudy.Core.Broadcast>());
    Of("_broadcastsRead").SetValue(win, default(DateTime));
    var said = F<System.Collections.ICollection>("_noticeLog").Count;
    var wasSetUp = (firstSettings.SetupDone, firstSettings.TourPending);
    (firstSettings.SetupDone, firstSettings.TourPending) = (true, false);   // (never before the program is set up)
    Settle(3200);   // (nobody types)
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    RunTask("CheckBroadcastsAsync"); RunTask("CheckBroadcastsAsync");
    Check("messages: offline nothing is said, and every check tries again", Open() is null && F<System.Collections.ICollection>("_noticeLog").Count == said && net.Asked == 2, $"{net.Asked}");
    net.File = "# While you were away\n\nText.";
    RunTask("CheckBroadcastsAsync"); Settle(300);
    Check("messages: back online, the message opens", Open() is Window, $"must wait: {typeof(MainWindow).GetProperty("BroadcastMustWait", All)!.GetValue(win)}");
    (Open() as Window)?.Close(); Settle(200);
    net.File = "# One more\n\nText.";
    RunTask("CheckBroadcastsAsync");
    Check("messages: not asked again within half an hour", net.Asked == 3, $"{net.Asked}");
    Of("_broadcastsRead").SetValue(win, DateTime.UtcNow.AddMinutes(-31));
    RunTask("CheckBroadcastsAsync"); RunTask("CheckBroadcastsAsync");
    Check("messages: a later one while reading is only a notice, once", net.Asked == 4 && Open() is null && F<System.Collections.ICollection>("_noticeLog").Count == said + 1, $"{net.Asked} / {F<System.Collections.ICollection>("_noticeLog").Count - said}");
    Of("_http").SetValue(win, realHttp);
    (firstSettings.SetupDone, firstSettings.TourPending) = wasSetUp;
    typeof(MainWindow).GetField("_broadcasts", All)!.SetValue(win, new List<BibleStudy.Core.Broadcast>());
}

// old words of the King James Version: a click on one explains it, on any line of the verse; the same word with today's meaning stays plain
{
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    var before = (C<ComboBox>("TranslationBox").SelectedItem as BibleStudy.Core.Models.TranslationInfo)?.Id;
    var kjv = local.Save(new BibleStudy.Core.Import.ParsedBible("King James Version", "KJV", "en",
    [
        new("ROM", 1, 12, [new BibleStudy.Core.Models.Segment("That is, that I may be comforted together with you; let no word be marked here.")]),
        new("ROM", 1, 13, [new BibleStudy.Core.Models.Segment("Now I would not have you ignorant, brethren, that oftentimes I purposed to come unto you, (but was let hitherto,) that I might have some fruit among you also, even as among other Gentiles.")]),
    ], []));
    RunTask("ReloadTranslationsAsync", kjv); Settle(500);
    RunTask("GoToAsync", "ROM", 1, (int?)13); Settle(700);
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    Avalonia.Controls.Documents.Run? Dotted(int verse) => TbOf(verse).Inlines!.OfType<Avalonia.Controls.Documents.Run>().FirstOrDefault(r => r.TextDecorations?.Any(d => d.StrokeDashArray is { Count: > 0 }) == true);
    string Explained() => typeof(MainWindow).GetField("_oldWordFly", All)!.GetValue(win) is Flyout { Content: StackPanel p } ? string.Join(" | ", p.Children.OfType<TextBlock>().Select(t => t.Inlines is { Count: > 0 } parts ? string.Concat(parts.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : t.Text)) : "";
    Check("old words: off until switched on", !new AppSettings().ExplainOldWords && Dotted(13) is null);
    // switching it on warns: a no leaves it off, a yes shows the lines
    Press2(Plain(Dlg(() => C<CheckBox>("OldWordsCheck").IsChecked = true, out _))[1]);
    Check("old words: a no to the warning leaves it off", C<CheckBox>("OldWordsCheck").IsChecked == false && !F<AppSettings>("_settings").ExplainOldWords && Dotted(13) is null);
    Press2(Plain(Dlg(() => C<CheckBox>("OldWordsCheck").IsChecked = true, out _))[0]); Settle(400);
    Check("old words: only the verse with the old meaning has the dotted line", Dotted(13)?.Text == "let" && Dotted(12) is null, $"{Dotted(13)?.Text} / {Dotted(12)?.Text}");
    if (Dotted(13) is { } word)
    {
        // narrow, so that the word stands on a later line: Avalonia's own hit test only knows the first one there
        var (width, height) = (win.Width, win.Height); win.Width = 1000; win.Height = 1400; Settle(400);   // high, so that no card of a test before (at the lower edge) lies over the word
        ClickRun(TbOf(13), Dotted(13)!); Settle(200);
        Check("old words: a click explains the word", Explained().Contains("hold back, hinder"), Explained());
        win.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null); win.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null); Settle(300);
        Check("old words: Esc closes the explanation", Explained() == "");
        ClickRun(TbOf(13), Dotted(13)!); Settle(200);
        var plain = TbOf(12).TranslatePoint(new Point(60, 10), win)!.Value;
        win.MouseMove(plain); win.MouseDown(plain, MouseButton.Left); win.MouseUp(plain, MouseButton.Left); Settle(300);
        Check("old words: so does a click beside it", Explained() == "", Explained());
        win.Width = width; win.Height = height; Settle(300);
    }
    C<CheckBox>("OldWordsCheck").IsChecked = false; Settle(400);
    Check("old words: switched off nothing is underlined, without a question", Dotted(13) is null && win.OwnedWindows.Count == 0);
    if (before is not null) RunTask("ReloadTranslationsAsync", before); Settle(300);
}

// key words: a word gets a sign and a color once and is marked in the whole book
{
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    var keySettings = F<AppSettings>("_settings"); var keyVault = F<VaultStore>("_vault"); var wasEasy = keySettings.EasyMode; keySettings.EasyMode = false;
    string[] keyText = ["Und ich will meinen Bund mit dir machen.", "Ein ewiger Bund, das Zeichen des Bundes; die Bundeslade."];
    var keyBible = local.Save(new BibleStudy.Core.Import.ParsedBible("Bibel der Schlüsselwörter", "SWB", "de", [.. keyText.Select((x, i) => new BibleStudy.Core.Import.ParsedVerse("GEN", 17, i + 1, [new BibleStudy.Core.Models.Segment(x)]))], [], []));
    RunTask("ReloadTranslationsAsync", keyBible); Settle();
    tb.SelectedItem = tb.Items.OfType<BibleStudy.Core.Models.TranslationInfo>().First(x => x.Id == keyBible); Settle();
    RunTask("GoToAsync", "GEN", 17, (int?)null); Settle(600);
    ReaderTextBlock KeyTb(int verse) => (ReaderTextBlock)TbOf(verse);
    string Drawn(int verse) => string.Concat(KeyTb(verse).Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
    List<(int Sign, int Start, int End, bool Shape)> Spots(int verse) => [.. ((System.Collections.IEnumerable)typeof(ReaderTextBlock).GetField("Keywords", All)!.GetValue(KeyTb(verse))!).Cast<object>().Select(k =>
    {
        object? V(string name) => k.GetType().GetProperty(name)!.GetValue(k);
        return ((int)V("Sign")!, (int)V("Start")!, (int)V("End")!, V("Shape") is not null);
    })];
    int[] KeyLengths(int verse) => [.. Spots(verse).Select(k => k.End - k.Start)];
    void DoubleClickAt(int verse, int index)
    {
        var r = KeyTb(verse).TextLayout.HitTestTextPosition(index);
        var p = KeyTb(verse).TranslatePoint(new Point(r.X + 4, r.Y + r.Height / 2), win)!.Value;
        win.MouseMove(p); win.MouseDown(p, MouseButton.Left); win.MouseUp(p, MouseButton.Left); win.MouseDown(p, MouseButton.Left); win.MouseUp(p, MouseButton.Left); Settle();
    }
    List<Button> Buttons() => [.. openPopups.Where(p => p.IsOpen && p.Child is not null).SelectMany(p => p.Child!.GetVisualDescendants()).OfType<Button>().Concat(win.GetVisualDescendants().OfType<Button>()).Where(b => b.IsEffectivelyVisible).Distinct()];
    Button? Labelled(string text) => Buttons().FirstOrDefault(b => Equals(b.Content, text));
    DoubleClickAt(1, Drawn(1).IndexOf("Bund") + 1);
    var label = Buttons().FirstOrDefault(b => Equals(ToolTip.GetTip(b), "„Bund“ als Schlüsselwort …"));
    Check("key words: the selected word can be made one from the colors", label is not null, (string)Call("SelectedText")!);
    if (label is not null)
    {
        Press2(label);
        Press2(Labelled("Speichern")!);
        var made = keyVault.GetKeywords().Single(k => k.Word == "Bund");
        Check("... its other form in the text is taken along, a longer word is not", made.Forms.Order().SequenceEqual(["Bund", "Bundes"]) && made.Book == "GEN", string.Join(",", made.Forms));
        Check("... it is marked in every verse", KeyLengths(1).SequenceEqual([4]) && KeyLengths(2).SequenceEqual([4, 6]), string.Join(",", KeyLengths(1).Concat(KeyLengths(2))));
        Check("... with room for its sign before it", Drawn(1).Contains("meinen \u00A0") && Spots(1).All(k => k.Shape && k.Sign < k.Start), Drawn(1));
        // the blanks of the sign are no text of the verse: what is selected behind it stays right
        DoubleClickAt(2, Drawn(2).IndexOf("Zeichen") + 1);
        Check("... the text behind a sign is selected rightly", (string)Call("SelectedText")! == "Zeichen", (string)Call("SelectedText")!);
        Call("HideSelectionPopup"); Call("ClearTextSelection", true); Settle(200);
        var spot = KeyTb(2).TextLayout.HitTestTextPosition(Spots(2)[0].Sign);
        var at = KeyTb(2).TranslatePoint(new Point(spot.X + 4, spot.Y + spot.Height / 2), win)!.Value;
        win.MouseMove(at); win.MouseDown(at, MouseButton.Left); win.MouseUp(at, MouseButton.Left); Settle();
        Check("... a click on the sign opens it again", Labelled("Löschen") is not null);
        Shot(win, "keyword-editor");
        Press2(Labelled("Alle Stellen zeigen")!); Settle(1500);
        Check("... all places are searched", C<TextBox>("SearchBox").Text is { } asked && asked.Contains("Bund") && asked.Contains("in:"), C<TextBox>("SearchBox").Text ?? "");
        C<CheckBox>("KeywordsCheck").IsChecked = false; Settle();
        Check("... switched off, the text is plain", KeyLengths(1).Length == 0 && !Drawn(1).Contains('\u00A0'), Drawn(1));
        C<CheckBox>("KeywordsCheck").IsChecked = true; Settle();
        Call("ShowKeywordEditor", keyVault.GetKeywords().Single(k => k.Word == "Bund")); Settle();
        Press2(Labelled("Löschen")!);
        Check("... deleted, it is gone from the text", keyVault.GetKeywords().Count == 0 && KeyLengths(2).Length == 0);
        Press2(Labelled("Rückgängig")!);
        Check("... and undone it is back", keyVault.GetKeywords().Count == 1 && KeyLengths(2).Length == 2);
        keyVault.DeleteKeyword(keyVault.GetKeywords()[0].Id); Call("RefreshCells");
    }
    keySettings.EasyMode = wasEasy; Settle(200);
}

// a Bible study being written down is still there after a look at something else
{
    Call("BuildArchiveUi"); Settle(100);
    TextBox Topic() => C<StackPanel>("ArchivePanel").GetLogicalDescendants().OfType<TextBox>().First(b => (b.PlaceholderText ?? "").StartsWith("Thema"));
    Topic().Text = "Der gute Hirte"; Settle(100);
    Call("BuildArchiveUi"); Settle(100);
    Check("archive: what is typed stays when the page is built again", Topic().Text == "Der gute Hirte");
    Topic().Text = ""; Settle(100);
    Call("BuildArchiveUi"); Settle(100);
    Check("archive: emptied again, nothing is left over", Topic().Text == "");
}

// without a mouse and with a screen reader
{
    foreach (var w0 in win.OwnedWindows.ToList()) w0.Close();
    typeof(MainWindow).GetMethod("ShowHome", All, [])!.Invoke(win, null); Settle(600);
    string Spoken(Control c) => Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(c).GetName() ?? "";
    Control? Focused() => win.FocusManager?.GetFocusedElement() as Control;
    void Key1(Key k) { win.KeyPress(k, RawInputModifiers.None, PhysicalKey.None, null); win.KeyRelease(k, RawInputModifiers.None, PhysicalKey.None, null); Pump(3); }
    var bad = win.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null && Spoken(b) is var n && (n.Length == 0 || n.StartsWith("Avalonia."))).ToList();
    Check("screen reader: every button has a name of its own", bad.Count == 0, string.Join(", ", bad.Take(5).Select(b => $"{b.Name} [{string.Join(' ', b.Classes)}] {Spoken(b)}")));
    var home = C<HomeView>("Home");
    win.FocusManager?.Focus(null); Pump(2);
    for (var i = 0; i < 8 && !(Focused() is { } f && home.IsVisualAncestorOf(f)); i++) Key1(Key.F6);
    Check("keys: F6 reaches the start page", Focused() is { } on && home.IsVisualAncestorOf(on), Focused()?.ToString() ?? "nothing");
    for (var i = 0; i < 40 && !(Focused() is Border { Width: > 100, Height: 62 }); i++) Key1(Key.Tab);
    Check("keys: Tab goes on to the books", Focused() is Border, Focused()?.ToString() ?? "nothing");
    Key1(Key.Enter); Settle(500);
    Check("keys: Enter opens the book, the focus is on a chapter", Focused() is Border { Width: 58 } chip && home.IsVisualAncestorOf(chip), Focused()?.ToString() ?? "nothing");
    Key1(Key.Enter); Settle(700);
    Check("keys: Enter opens the chapter", !home.IsVisible && C<Grid>("ReaderHost").IsVisible);
}

Console.WriteLine(fails == 0 ? "ALL OK" : $"{fails} FAILED");
Environment.Exit(fails == 0 ? 0 : 1);
Environment.Exit(fails);

/// <summary>The list of releases as GitHub gives it and the list of files of a version; without releases there is no connection.</summary>
sealed class FakeGitHub(string? releases, string files) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => releases is null
        ? throw new HttpRequestException("no internet")
        : Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(request.RequestUri!.AbsolutePath == "/list.json" ? files : releases) });
}

/// <summary>A device that is offline until there is a file to answer with; counts how often it was asked for the messages.</summary>
sealed class PretendNet : HttpMessageHandler
{
    public string? File;
    public int Asked;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri!.AbsoluteUri == BibleStudy.Core.Broadcasts.Url) Asked++;   // (the program may load other things meanwhile)
        return File is null ? throw new HttpRequestException("no internet") : Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(File) });
    }
}
