using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using BibleStudy.Core;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// The program on a Mac looks and works like a Mac program (Elias: the window buttons sat at the top right as on Windows, and the menu
/// bar at the top of the screen, beside the Apple, held nothing of the program):
/// - the window keeps the system's own title bar, reaching under the top bar of the program: the three round buttons (close, minimize,
///   full screen) sit at the top left, where a Mac has them, and the drawn buttons of Windows at the top right are gone;
/// - the menu bar of the Mac holds the program: the app menu (About, Settings ⌘, , updates; the system adds Hide and Quit), File, Edit,
///   View, Go, Tools, Window and Help, with the same shortcuts as in the program.
/// Windows and Linux are not touched.
/// </summary>
public partial class MainWindow
{
    /// <summary>A Mac computer (not an iPhone or iPad, which run the phone layout).</summary>
    static bool IsMacDesktop => OperatingSystem.IsMacOS() && !AppPlatform.IsMobile;

    /// <summary>Room at the left of the top bar for the three round window buttons of a Mac.</summary>
    const double MacLightsRoom = 74;

    /// <summary>The padding of the desktop top bar: on a Mac it leaves room for the window buttons at the left (not in full screen, where the system hides them).</summary>
    Thickness DesktopTopPadding()
    {
#if !MOBILE
        if (IsMacDesktop) return new Thickness(16 + (WindowState == WindowState.FullScreen ? 0 : MacLightsRoom), 0, 8, 0);
#endif
        return new Thickness(16, 0, 0, 0);
    }

    void InitMac()
    {
#if !MOBILE
        if (!IsMacDesktop) return;
        // the title bar of the system, made see-through and as high as the top bar: its buttons sit at the left in the top bar of the program
        WindowDecorations = WindowDecorations.Full;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = TopBar.Height > 0 ? TopBar.Height : 60;
        MinBtn.IsVisible = MaxBtn.IsVisible = CloseBtn.IsVisible = false;
        if (!_phone) TopBar.Padding = DesktopTopPadding();
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty && !_phone) TopBar.Padding = DesktopTopPadding(); };
        TopBar.PropertyChanged += (_, e) => { if (e.Property == HeightProperty && TopBar.Height > 0) ExtendClientAreaTitleBarHeightHint = TopBar.Height; };
        // "Quit" of the app menu (⌘Q) and quitting from the Dock end the program, also with "close to the tray" on
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life) life.ShutdownRequested += (_, _) => _exiting = true;
        BuildMacMenus();
#endif
    }

#if !MOBILE
    NativeMenu? _macMenu, _macAppMenu;

    /// <summary>Builds the menu bar of the Mac (again: after a shortcut was changed, so the menus show the new one).</summary>
    void BuildMacMenus()
    {
        if (!IsMacDesktop || _keyActions.Count == 0) return;
        try { FillMacMenus(); }
        catch (Exception ex) { ErrorLog.Write(ex); }   // a menu bar that cannot be made must never keep the program from starting
    }

    /// <summary>
    /// The menus are given to the system once and then only refilled: handing a second menu to the same window made Avalonia throw
    /// ("The menu being updated does not match"), inside the constructor of the window, and the program did not start.
    /// </summary>
    void FillMacMenus()
    {
        Task Work(string group, int? tab = null) { OpenWork(NavGroups.First(g => g.Name == group), tab); return Task.CompletedTask; }
        void Do(NativeMenu menu, string header, Action run, KeyGesture? gesture = null)
        {
            var item = new NativeMenuItem(header) { Gesture = gesture };
            item.Click += (_, _) => Dispatcher.UIThread.Post(run);
            menu.Items.Add(item);
        }
        // an action of the shortcut table: the menu shows its shortcut, and pressing the shortcut goes to the program exactly as before
        void Act(NativeMenu menu, string id, string? header = null)
        {
            if (_keyActions.FirstOrDefault(a => a.Id == id) is not { } action) return;
            var gesture = MacGesture(GestureOf(action));
            var item = new NativeMenuItem(header ?? action.Label) { Gesture = gesture?.Gesture };
            item.Click += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                // the menu of a Mac takes a shortcut before the window sees it: it is handed on to the window, so a text field, the editor and
                // the rules of the shortcut table ("not while typing") decide as they always did. A click with the mouse runs the action itself.
                if (gesture is { } g && MacMenuByKey()) ReplayKey(g.Key, g.Mods);
                else _ = action.Run();
            });
            menu.Items.Add(item);
        }
        // the usual commands of a text field: handed to the field with the focus as its own keys (⌘C in the reading text copies the verses)
        void TextKey(NativeMenu menu, string header, Key key, KeyModifiers mods)
        {
            var item = new NativeMenuItem(header) { Gesture = new KeyGesture(key, mods) };
            item.Click += (_, _) => Dispatcher.UIThread.Post(() => ReplayKey(key, mods));
            menu.Items.Add(item);
        }
        static void Sub(NativeMenu bar, string header, out NativeMenu menu)
        {
            menu = new NativeMenu();
            bar.Items.Add(new NativeMenuItem(header) { Menu = menu });
        }
        static void Line(NativeMenu menu) => menu.Items.Add(new NativeMenuItemSeparator());
        var cmd = KeyModifiers.Meta;

        // the app menu (the bold "BibleStudy" beside the Apple); the system adds Services, Hide and Quit below
        var firstTime = _macMenu is null;
        // (the app menu comes from App.axaml: one handed over only now is not taken by the Mac)
        var app = _macAppMenu ??= (Application.Current is { } current ? NativeMenu.GetMenu(current) : null) ?? new NativeMenu();
        app.Items.Clear();
        Do(app, L("Über BibleStudy"), () => { _ = Work("Mehr", SettingsTab); DispatcherTimer.RunOnce(() => { RevealSetting(VersionText); VersionText.BringIntoView(); }, TimeSpan.FromMilliseconds(300)); });
        Do(app, L("Nach Updates suchen …"), () => _ = CheckForUpdateAsync(manual: true));
        Line(app);
        Do(app, L("Einstellungen …"), () => _ = Work("Mehr", SettingsTab), new KeyGesture(Avalonia.Input.Key.OemComma, cmd));
        // (a menu of its own replaces the one Avalonia makes, and with it Hide and Quit: they are here again, as on every Mac)
        Line(app);
        Do(app, L("BibleStudy ausblenden"), () => MacApp("hide:"), new KeyGesture(Avalonia.Input.Key.H, cmd));
        Do(app, L("Andere ausblenden"), () => MacApp("hideOtherApplications:"), new KeyGesture(Avalonia.Input.Key.H, cmd | KeyModifiers.Alt));
        Do(app, L("Alle einblenden"), () => MacApp("unhideAllApplications:"));
        Line(app);
        Do(app, L("BibleStudy beenden"), () => { _exiting = true; Close(); }, new KeyGesture(Avalonia.Input.Key.Q, cmd));
        if (firstTime && Application.Current is { } application && NativeMenu.GetMenu(application) != app) NativeMenu.SetMenu(application, app);

        var bar = _macMenu ??= new NativeMenu();
        bar.Items.Clear();
        Sub(bar, L("Ablage"), out var file);
        Do(file, L("Neue Notiz"), () => { OpenWork(NavGroups.First(g => g.Name == "Dokumente"), KnowledgeTab); OpenDocument(new Document(0, "", "", null, false, DateTime.Now, [])); });
        Act(file, "docs");
        Line(file);
        Do(file, L("Jetzt sichern"), () => _ = RunBackupAsync(manual: true));
        Do(file, L("Papierkorb"), OpenTrash);
        Line(file);
        Act(file, "popout");
        Act(file, "closetab");

        Sub(bar, L("Bearbeiten"), out var edit);
        TextKey(edit, L("Widerrufen"), Avalonia.Input.Key.Z, cmd);
        TextKey(edit, L("Wiederholen"), Avalonia.Input.Key.Z, cmd | KeyModifiers.Shift);
        Line(edit);
        TextKey(edit, L("Ausschneiden"), Avalonia.Input.Key.X, cmd);
        TextKey(edit, L("Kopieren"), Avalonia.Input.Key.C, cmd);
        TextKey(edit, L("Einfügen"), Avalonia.Input.Key.V, cmd);
        TextKey(edit, L("Alles auswählen"), Avalonia.Input.Key.A, cmd);
        Line(edit);
        Act(edit, "copy");
        Act(edit, "search");
        Act(edit, "quickjump");

        Sub(bar, L("Ansicht"), out var view);
        Act(view, "home");
        Act(view, "guide");
        Line(view);
        Act(view, "panel");
        var split = new NativeMenuItem(L("Geteilte Ansicht")) { ToggleType = MenuItemToggleType.CheckBox };
        split.Click += (_, _) => Dispatcher.UIThread.Post(() => SplitTopBtn.IsChecked = SplitTopBtn.IsChecked != true);
        view.Items.Add(split);
        var marks = new NativeMenuItem(L("Markierungen aller Vaults")) { ToggleType = MenuItemToggleType.CheckBox };
        marks.Click += (_, _) => Dispatcher.UIThread.Post(() => MarksTopBtn.IsChecked = MarksTopBtn.IsChecked != true);
        view.Items.Add(marks);
        var easy = new NativeMenuItem(L("Einfach-Modus")) { ToggleType = MenuItemToggleType.CheckBox };
        easy.Click += (_, _) => Dispatcher.UIThread.Post(() => { if (_settings.EasyMode) _ = LeaveEasyModeAsync(); else SetEasyMode(true); });   // off only after a question
        view.Items.Add(easy);
        view.Opening += (_, _) => { split.IsChecked = SplitTopBtn.IsChecked == true; marks.IsChecked = MarksTopBtn.IsChecked == true; easy.IsChecked = _settings.EasyMode; };
        Line(view);
        Act(view, "theme");
        Act(view, "fontplus");
        Act(view, "fontminus");
        Act(view, "fontreset");
        Line(view);
        Act(view, "focus");
        Act(view, "loupe");

        Sub(bar, L("Gehe zu"), out var go);
        Act(go, "back");
        Act(go, "forward");
        Line(go);
        Act(go, "prev");
        Act(go, "next");
        Line(go);
        Act(go, "read");
        Act(go, "bookmark");

        Sub(bar, L("Werkzeuge"), out var tools);
        Do(tools, L("Meine To-dos"), ShowTodoPopup);
        Do(tools, L("Layouts …"), ShowLayoutMenu);
        Do(tools, L("Vault wechseln …"), () => Press(VaultTopBtn));
        Line(tools);
        Do(tools, L("Tastenkürzel …"), ShowKeysWindow);
        Do(tools, L("Mitteilungen und Vorschläge"), ShowMessageCenter);

        Sub(bar, L("Fenster"), out var window);
        Do(window, L("Minimieren"), () => WindowState = WindowState.Minimized, new KeyGesture(Avalonia.Input.Key.M, cmd));
        Do(window, L("Zoomen"), ToggleMaximize);
        Line(window);
        Act(window, "tabnext");
        Act(window, "tabprev");

        Sub(bar, L("Hilfe"), out var help);
        Do(help, L("Rundgang starten"), () => DispatcherTimer.RunOnce(StartTour, TimeSpan.FromMilliseconds(350)));
        Do(help, L("Tiefen-Rundgang"), () => DispatcherTimer.RunOnce(() => StartDeepTour(), TimeSpan.FromMilliseconds(350)));
        Do(help, L("Dokumentation"), () => _ = Work("Hilfe", HandbookTab));
        Line(help);
        Do(help, L("Fehler melden …"), () => OpenFeedback(FeedbackKind.Bug));
        Do(help, L("Idee vorschlagen …"), () => Press(IdeaBtn));
        Do(help, L("Feedback geben …"), () => Press(FeedbackBtn));
        Do(help, L("Mein Feedback …"), () => OpenMyFeedback());
        Do(help, L("Ideen und Fehler ansehen …"), () => OpenUrl(IssuesUrl));
        Do(help, L("Letzten Fehler anzeigen"), ShowErrorLog);
        Line(help);
        Do(help, L("Patch Notes"), () => _ = ShowPatchNotesAsync());
        Do(help, L("Projekt auf GitHub öffnen"), () => OpenUrl(ProjectUrl));

        if (firstTime) NativeMenu.SetMenu(this, bar);
    }

    /// <summary>A shortcut of the table ("Ctrl+Shift+C") as a key of the Mac (⌘⇧C); null when the menu cannot show it.</summary>
    internal static (KeyGesture Gesture, Key Key, KeyModifiers Mods)? MacGesture(string gesture)
    {
        if (string.IsNullOrEmpty(gesture)) return null;
        var mods = KeyModifiers.None;
        Key? key = null;
        foreach (var part in gesture.Split('+'))
        {
            switch (part)
            {
                case "Ctrl": mods |= KeyModifiers.Meta; break;
                case "Control": mods |= KeyModifiers.Control; break;
                case "Alt": mods |= KeyModifiers.Alt; break;
                case "Shift": mods |= KeyModifiers.Shift; break;
                case "Plus": key = Avalonia.Input.Key.OemPlus; break;
                case "Minus": key = Avalonia.Input.Key.OemMinus; break;
                default: if (Enum.TryParse<Key>(part, out var k)) key = k; else return null; break;
            }
        }
        // ⌘Tab belongs to the system (it switches programs) and never reaches a menu; ⌃Tab goes to the window itself
        if (key is not { } found || found == Avalonia.Input.Key.Tab) return null;
        return (new KeyGesture(found, mods), found, mods);
    }

    /// <summary>Sends a key to the field with the focus (or the window), as if it had been pressed there.</summary>
    void ReplayKey(Key key, KeyModifiers mods)
    {
        var target = FocusManager?.GetFocusedElement() as Interactive ?? this;
        var down = new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = key, KeyModifiers = mods, Source = target };
        target.RaiseEvent(down);
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = key, KeyModifiers = mods, Source = target });
    }

    /// <summary>True when the menu item was chosen with its shortcut (the event the Mac is handling is a key press), not with the mouse.</summary>
    static bool MacMenuByKey()
    {
        if (!OperatingSystem.IsMacOS()) return false;
        try
        {
            var app = ObjC.Send(ObjC.GetClass("NSApplication"), ObjC.Sel("sharedApplication"));
            var ev = app == IntPtr.Zero ? IntPtr.Zero : ObjC.Send(app, ObjC.Sel("currentEvent"));
            return ev != IntPtr.Zero && (long)ObjC.Send(ev, ObjC.Sel("type")) == 10;   // NSEventTypeKeyDown
        }
        catch (Exception) { return true; }   // unknown: as a key, which leaves the decision to the window as before
    }

    /// <summary>Sends a message of the Mac application (hide:, hideOtherApplications:, unhideAllApplications:).</summary>
    static void MacApp(string selector)
    {
        try
        {
            var app = ObjC.Send(ObjC.GetClass("NSApplication"), ObjC.Sel("sharedApplication"));
            if (app != IntPtr.Zero) ObjC.Send(app, ObjC.Sel(selector), IntPtr.Zero);
        }
        catch (Exception ex) { ErrorLog.Write(ex); }
    }

    static class ObjC
    {
        const string Lib = "/usr/lib/libobjc.A.dylib";
        [DllImport(Lib, EntryPoint = "objc_getClass")] public static extern IntPtr GetClass(string name);
        [DllImport(Lib, EntryPoint = "sel_registerName")] public static extern IntPtr Sel(string name);
        [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector);
        [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr argument);
    }
#endif
}
