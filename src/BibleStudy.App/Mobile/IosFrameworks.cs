#if IOS
using System.Runtime.InteropServices;
using Foundation;

namespace BibleStudy.App;

/// <summary>
/// The app's own small Swift libraries (Widget/project.yml, put into Frameworks/ by Widget/build.sh). A program may say only once where its
/// libraries lie, so all of them are found here.
/// </summary>
static class IosFrameworks
{
    static readonly Lock Gate = new();
    static bool _told;

    static string PathOf(string name) => Path.Combine(NSBundle.MainBundle.BundlePath, "Frameworks", name + ".framework", name);

    /// <summary>True when the app carries this library; from then on its functions can be called.</summary>
    public static bool Has(string name)
    {
        if (!File.Exists(PathOf(name))) return false;
        lock (Gate)
        {
            if (!_told) NativeLibrary.SetDllImportResolver(typeof(IosFrameworks).Assembly, (lib, _, _) =>
                lib is IosLiveActivity.Lib or IosDeviceAi.Lib && File.Exists(PathOf(lib)) ? NativeLibrary.Load(PathOf(lib)) : IntPtr.Zero);
            _told = true;
        }
        return true;
    }
}
#endif
