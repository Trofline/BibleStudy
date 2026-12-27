using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace BibleStudy.App;

/// <summary>
/// Grouped sections for the work areas (Planen, Studium, Lernen, Material, Predigt), as the grouped lists of iOS and the verse overview have them:
/// the heading in capitals stays above, and what follows it (fields, buttons, text) sits on a soft card under it, instead of loose on the page.
/// The panels build themselves anew often (Children cleared and filled again); after every such build the grouping is done again.
/// A run of things that are already cards (prayers, plans, an empty state) is left as it is: no card in a card.
/// </summary>
public partial class MainWindow
{
    readonly HashSet<StackPanel> _autoCardPending = [];

    void InstallAutoCards()
    {
        foreach (var p in new[] { PlanPanel, PrayerPanel, MemoryPanel, StatsPanel, LearnPanel, LivePanel, RolesPanel, ArchivePanel, SermonPanel, AnalysisPanel, SynopsisPanel, PericopePanel, SentencePanel })
        {
            p.Children.CollectionChanged += (_, e) =>
            {
                // a card taken off (the panel was cleared) gives its content free at once: the builder often puts the same controls back
                if (e.OldItems is not null)
                    foreach (var card in e.OldItems.OfType<Border>().Where(b => b.Classes.Contains("autocard")))
                        if (card.Child is StackPanel inner) inner.Children.Clear();
                QueueAutoCards(p);
            };
            QueueAutoCards(p);
        }
    }

    void QueueAutoCards(StackPanel p)
    {
        if (IsPhone || !_autoCardPending.Add(p)) return;
        // Normal runs before the next frame is drawn: the flat version is never seen
        Dispatcher.UIThread.Post(() => { _autoCardPending.Remove(p); AutoCards(p); }, DispatcherPriority.Normal);
    }

    static bool IsHeading(Control c) => c is TextBlock t && t.Classes.Contains("eyebrow");

    static bool IsCardAlready(Control c) =>
        c is Border b && (b.Classes.Contains("autocard") || b.Classes.Contains("card") || b.Classes.Contains("section") || b.Background is not null || b.BorderThickness != default)
        || c.Classes.Contains("emptystate");

    void AutoCards(StackPanel p)
    {
        var kids = p.Children.ToList();
        // every heading lines up with the text inside the cards (as iOS sets the heading of a group over its rows)
        var first = true;
        foreach (var h in kids.Where(IsHeading)) { h.Margin = new(18, first ? 2 : Math.Max(h.Margin.Top, 12), 0, 2); first = false; }
        var groups = new List<(int Start, List<Control> Items)>();
        List<Control>? run = null;
        for (var i = 0; i < kids.Count; i++)
        {
            var c = kids[i];
            if (IsHeading(c)) { run = []; groups.Add((i + 1, run)); continue; }
            if (c is Border { Classes: var cls } && cls.Contains("autocard")) { run = null; continue; }
            run?.Add(c);
        }
        // from the back, so the places in front stay right
        for (var g = groups.Count - 1; g >= 0; g--)
        {
            var (start, items) = groups[g];
            if (items.Count == 0 || items.All(IsCardAlready)) continue;
            foreach (var c in items) p.Children.Remove(c);
            var stack = new StackPanel { Spacing = p.Spacing };
            foreach (var c in items) stack.Children.Add(c);
            var card = new Border { Classes = { "autocard" }, Child = stack };
            void Sync() => card.IsVisible = stack.Children.Any(k => k.IsVisible);
            foreach (var c in items) c.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Sync(); };
            Sync();
            p.Children.Insert(start, card);
        }
    }
}
