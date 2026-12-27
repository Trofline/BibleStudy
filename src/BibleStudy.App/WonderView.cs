using Avalonia.Controls;

namespace BibleStudy.App;

public enum Wonder { Globe, Lineage, Art, Rooms, Canvas, Translate, Devotion }

/// <summary>One page of the main area for the globe of the journeys, the line from Adam to Jesus, the personal picture, the places in 3D, the canvases, the own translation and the quiet time; each is built when it is first opened.</summary>
public sealed class WonderView : UserControl
{
    GlobeView? _globe; LineageView? _lineage; ArtView? _art; RoomsView? _rooms; CanvasView? _canvas; TranslateView? _translate; DevotionView? _devotion;

    public GlobeView Globe => _globe ??= Made(new GlobeView());
    public LineageView Lineage => _lineage ??= Made(new LineageView());
    public ArtView Art => _art ??= Made(new ArtView());
    public RoomsView Rooms => _rooms ??= Made(new RoomsView());
    /// <summary>A tour through a place goes on by itself: the quiet mode waits.</summary>
    public bool Touring => _rooms?.Canvas.Playing == true;
    public TranslateView Translate => _translate ??= Made(new TranslateView());
    /// <summary>The page of the own translation when it was opened already.</summary>
    public TranslateView? OpenedTranslate => _translate;
    public DevotionView Devotion => _devotion ??= Made(new DevotionView());
    /// <summary>The page of the quiet time is open and in the middle of one: nothing may come over it.</summary>
    public bool InDevotion => _devotion is { Running: true } && Content == _devotion;
    /// <summary>The canvases; made by the window, which gives them what they need.</summary>
    public Func<CanvasView>? NewCanvas;
    public CanvasView Canvas => _canvas ??= NewCanvas!();
    public bool HasCanvas => _canvas is not null;
    /// <summary>Called once for each view, to connect it.</summary>
    public Action<Control>? Connect;

    T Made<T>(T view) where T : Control { Connect?.Invoke(view); return view; }

    public void Show(Control view)
    {
        if (Content != view) Rest();
        Content = view;
    }

    /// <summary>Nothing moves any more on a page that nobody sees.</summary>
    public void Rest() { _globe?.Pause(); _lineage?.Stop(); _rooms?.Rest(); _canvas?.Leave(); _translate?.Leave(); _devotion?.Rest(); }
}
