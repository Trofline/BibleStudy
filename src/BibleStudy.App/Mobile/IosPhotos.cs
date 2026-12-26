#if IOS
using Foundation;
using PhotosUI;

namespace BibleStudy.App;

/// <summary>Apple's own photo picker: it shows the photos and screenshots, and the app gets only the chosen ones (so it needs no permission).</summary>
static class IosPhotos
{
    /// <returns>The chosen pictures as files in the cache of the app; none when the user closed the picker.</returns>
    public static async Task<IReadOnlyList<string>> PickAsync(int max)
    {
        if (Shell.TopViewController() is not { } top) return [];
        var chosen = new Chosen();
        using var picker = new PHPickerViewController(new PHPickerConfiguration { SelectionLimit = max, Filter = PHPickerFilter.ImagesFilter });
        picker.Delegate = chosen;
        top.PresentViewController(picker, true, null);
        var files = new List<string>();
        foreach (var result in await chosen.Task) if (await SaveAsync(result.ItemProvider) is { } file) files.Add(file);
        return files;
    }

    static Task<string?> SaveAsync(NSItemProvider item)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // the file is gone as soon as this returns: copied right here
        item.LoadFileRepresentation("public.image", (url, error) =>
        {
            try
            {
                if (url?.Path is not { } from) { if (error is not null) ErrorLog.Write(new IOException(error.LocalizedDescription)); done.TrySetResult(null); return; }
                var dir = Path.Combine(Path.GetTempPath(), "ai-photos", Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(dir);
                var to = Path.Combine(dir, Path.GetFileName(from));
                File.Copy(from, to, overwrite: true);
                done.TrySetResult(to);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); done.TrySetResult(null); }
        });
        return done.Task;
    }

    sealed class Chosen : PHPickerViewControllerDelegate
    {
        readonly TaskCompletionSource<PHPickerResult[]> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<PHPickerResult[]> Task => _done.Task;

        public override void DidFinishPicking(PHPickerViewController picker, PHPickerResult[] results)
        {
            picker.DismissViewController(true, null);
            _done.TrySetResult(results);
        }
    }
}
#endif
