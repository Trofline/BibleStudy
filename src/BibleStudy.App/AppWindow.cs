using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using Avalonia.Platform.Storage;

namespace BibleStudy.App;

#if MOBILE
/// <summary>
/// On Android there are no windows: the main window is the one view of the app. This gives it the members of a window the program
/// uses, so that the same code runs; what a phone has not (position, size, a title bar) does nothing there.
/// </summary>
public class AppWindow : UserControl
{
    public string? Title { get; set; }
    public WindowState WindowState { get; set; } = WindowState.Maximized;
    public PixelPoint Position { get; set; }
    public WindowIcon? Icon { get; set; }
    public bool Topmost { get; set; }
    public bool ShowInTaskbar { get; set; }
    public bool CanResize { get; set; }
    public bool ShowActivated { get; set; }
    public SizeToContent SizeToContent { get; set; }
    public WindowStartupLocation WindowStartupLocation { get; set; }
    public WindowDecorations WindowDecorations { get; set; }
    public double RenderScaling => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
    public bool IsActive => true;

    public IStorageProvider StorageProvider => TopLevel.GetTopLevel(this)?.StorageProvider ?? throw new InvalidOperationException("not shown yet");
    public IClipboard? Clipboard => TopLevel.GetTopLevel(this)?.Clipboard;
    public ILauncher Launcher => TopLevel.GetTopLevel(this)?.Launcher ?? throw new InvalidOperationException("not shown yet");
    public IInsetsManager? InsetsManager => TopLevel.GetTopLevel(this)?.InsetsManager;
    public Screens? Screens => null;
    public IFocusManager? FocusManager => TopLevel.GetTopLevel(this)?.FocusManager;
    /// <summary>The pages open over the app: on a desktop the windows the main window owns.</summary>
    public IReadOnlyList<Window> OwnedWindows => Pages?.Windows ?? [];

    public static WindowClosingEventArgs ClosingArgs(WindowCloseReason reason) =>
        (WindowClosingEventArgs)Activator.CreateInstance(typeof(WindowClosingEventArgs), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null, [reason, false], null)!;

    public event EventHandler? Opened;
    public event EventHandler? Closed;
    public event EventHandler<WindowClosingEventArgs>? Closing;
    public event EventHandler? Activated;
    public event EventHandler? Deactivated;
    public event EventHandler<PixelPointEventArgs>? PositionChanged;
    public event EventHandler? Resized;

    public void Show() { }
    public void Activate() { }
    public void Hide() { }
    public void BeginMoveDrag(Avalonia.Input.PointerPressedEventArgs e) { }
    public void BeginResizeDrag(WindowEdge edge, Avalonia.Input.PointerPressedEventArgs e) { }

    /// <summary>The app goes to the background (Android ends it when it needs the memory).</summary>
    public void Close() => Closed?.Invoke(this, EventArgs.Empty);

    /// <summary>The layer over the app where the program's other windows lie as pages (see <see cref="Window"/>).</summary>
    public static PageLayer? Pages { get; private set; }

    /// <summary>Asked first when the back key is pressed (after the pages): true when it did something (closed a panel, went back).</summary>
    public Func<bool>? BackHandler { get; set; }

    bool _opened;

    /// <summary>The size the desktop window asks for (Width 1280, MinWidth 850 …) never applies to the screen of a phone.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WidthProperty || change.Property == HeightProperty) { if (!double.IsNaN((double)change.NewValue!)) SetCurrentValue(change.Property, double.NaN); }
        else if (change.Property == MinWidthProperty || change.Property == MinHeightProperty) { if ((double)change.NewValue! != 0) SetCurrentValue(change.Property, 0d); }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // The back key belongs to the top level of the activity. When Android makes a new activity while the process lives on (the app was
        // left with the back key and opened again), this view moves to the new top level: without hooking it there too, every back key
        // ended the app (even with a sheet open).
        if (TopLevel.GetTopLevel(this) is { } top && top != _backTop)
        {
            if (_backTop is not null) _backTop.BackRequested -= OnBackRequested;
            _backTop = top;
            top.BackRequested += OnBackRequested;
        }
        if (_opened) return;
        _opened = true;
        // the content from the XAML goes below a layer for the pages
        if (Pages is null && Content is Control body)
        {
            Content = null;
            Pages = new PageLayer();
            Content = new Panel { Children = { body, Pages } };
        }
        // a text box takes the focus (and the keyboard comes up) only when the finger lifts on it: a swipe over it is a scroll
        AddHandler(PointerPressedEvent, (object? _, PointerPressedEventArgs e) =>
        {
            if (e.Pointer.Type != PointerType.Touch || e.Source is not Visual source) return;
            if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<TextBox>(source, true) is not { IsReadOnly: false, IsFocused: false } box) return;
            e.Handled = true;
            TouchTap.Defer(this, e, () => box.Focus());
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Opened?.Invoke(this, EventArgs.Empty);
        Activated?.Invoke(this, EventArgs.Empty);
    }

    TopLevel? _backTop;

    void OnBackRequested(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if (CloseTopPopup() || Pages?.CloseTop() == true || BackHandler?.Invoke() == true) args.Handled = true;
    }

    /// <summary>The popups that are open now (menus, flyouts, drop-downs), the last opened at the end.</summary>
    static readonly List<Avalonia.Controls.Primitives.Popup> OpenPopups = [];

    static AppWindow()
    {
        Avalonia.Controls.Primitives.Popup.IsOpenProperty.Changed.AddClassHandler<Avalonia.Controls.Primitives.Popup>((popup, e) =>
        {
            OpenPopups.Remove(popup);
            if (popup.IsOpen) OpenPopups.Add(popup);
        });
    }

    /// <summary>
    /// The back key first closes an open menu (the verse menu of a long press, a drop-down, a flyout): before, it went past it and
    /// ended the app. Tool tips and other popups that do not close by a tap outside are left alone.
    /// </summary>
    static bool CloseTopPopup()
    {
        for (var i = OpenPopups.Count - 1; i >= 0; i--)
        {
            var popup = OpenPopups[i];
            if (!popup.IsOpen) { OpenPopups.RemoveAt(i); continue; }
            if (!popup.IsLightDismissEnabled || popup.Child is ToolTip) continue;
            popup.Close();
            return true;
        }
        return false;
    }

    /// <summary>Called by the activity when Android stops the app: the same as closing the window on a desktop.</summary>
    public void RaiseClosing()
    {
        Closing?.Invoke(this, ClosingArgs(WindowCloseReason.ApplicationShutdown));
        Closed?.Invoke(this, EventArgs.Empty);
    }
}
#else
/// <summary>The main window; on Android (see the other half of this file) a plain view with the same members.</summary>
public class AppWindow : Window
{
}
#endif
