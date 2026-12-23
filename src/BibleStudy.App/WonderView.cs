using Avalonia.Controls;

namespace BibleStudy.App;

public enum Wonder { Globe, Lineage, Art, Rooms }

/// <summary>One page of the main area for the globe of the journeys, the line from Adam to Jesus, the personal picture and the places in 3D; each is built when it is first opened.</summary>
public sealed class WonderView : UserControl
{
    GlobeView? _globe; LineageView? _lineage; ArtView? _art; RoomsView? _rooms;

    public GlobeView Globe => _globe ??= Made(new GlobeView());
    public LineageView Lineage => _lineage ??= Made(new LineageView());
    public ArtView Art => _art ??= Made(new ArtView());
    public RoomsView Rooms => _rooms ??= Made(new RoomsView());
    /// <summary>A tour through a place goes on by itself: the quiet mode waits.</summary>
    public bool Touring => _rooms?.Canvas.Playing == true;
    /// <summary>Called once for each view, to connect it.</summary>
    public Action<Control>? Connect;

    T Made<T>(T view) where T : Control { Connect?.Invoke(view); return view; }

    public void Show(Control view)
    {
        if (Content != view) Rest();
        Content = view;
    }

    /// <summary>Nothing moves any more on a page that nobody sees.</summary>
    public void Rest() { _globe?.Pause(); _lineage?.Stop(); _rooms?.Rest(); }
}
