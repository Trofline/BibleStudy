using Avalonia.Controls;

namespace BibleStudy.App;

public enum Wonder { Globe, Lineage, Art, Translate }

/// <summary>One page of the main area for the globe of the journeys, the line from Adam to Jesus and the personal picture; each is built when it is first opened.</summary>
public sealed class WonderView : UserControl
{
    GlobeView? _globe; LineageView? _lineage; ArtView? _art; TranslateView? _translate;

    public GlobeView Globe => _globe ??= Made(new GlobeView());
    public LineageView Lineage => _lineage ??= Made(new LineageView());
    public ArtView Art => _art ??= Made(new ArtView());
    public TranslateView Translate => _translate ??= Made(new TranslateView());
    /// <summary>The page of the own translation when it was opened already.</summary>
    public TranslateView? OpenedTranslate => _translate;
    /// <summary>Called once for each view, to connect it.</summary>
    public Action<Control>? Connect;

    T Made<T>(T view) where T : Control { Connect?.Invoke(view); return view; }

    public void Show(Control view)
    {
        if (Content != view) Rest();
        Content = view;
    }

    /// <summary>Nothing moves any more on a page that nobody sees.</summary>
    public void Rest() { _globe?.Pause(); _lineage?.Stop(); _translate?.Leave(); }
}
