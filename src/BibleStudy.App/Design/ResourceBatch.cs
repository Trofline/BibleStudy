using System.Reflection;
using Avalonia;
using Avalonia.Controls;

namespace BibleStudy.App;

/// <summary>
/// Changes many resources of the application (colors of the accent, the dark background, the contrast) with one notice to the windows
/// instead of one per key. Each key set on its own made every window walk its whole tree and look up every dynamic resource again: the
/// start set about thirty of them that way, about 0.6 s of the start on the processor (measured with the main window, its settings page and
/// all). While <paramref name="change"/> runs the dictionaries have no owner, so setting a key tells nobody; then the application is told once.
/// If the inside of Avalonia ever changes so that this cannot be done, the keys are simply set as before (one notice each).
/// </summary>
static class ResourceBatch
{
    static readonly FieldInfo? OwnerField = typeof(ResourceProvider).GetField("_owner", BindingFlags.Instance | BindingFlags.NonPublic);
    static int _depth;

    public static void Run(Action change)
    {
        if (Application.Current is not { } app || OwnerField is null || _depth > 0) { change(); return; }
        var detached = new List<ResourceProvider>();
        void Detach(IResourceProvider? p)
        {
            if (p is not ResourceProvider rp || !ReferenceEquals(rp.Owner, app)) return;
            OwnerField.SetValue(rp, null);
            detached.Add(rp);
            if (rp is ResourceDictionary d)
            {
                foreach (var t in d.ThemeDictionaries.Values) Detach(t);
                foreach (var m in d.MergedDictionaries) Detach(m);
            }
        }
        _depth++;
        try
        {
            Detach(app.Resources);
            change();
        }
        finally
        {
            foreach (var rp in detached) OwnerField.SetValue(rp, app);
            _depth--;
            if (detached.Count > 0) ((IResourceHost)app).NotifyHostedResourcesChanged(ResourcesChangedEventArgs.Create());
        }
    }
}
