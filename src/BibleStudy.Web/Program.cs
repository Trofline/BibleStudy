using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;

namespace BibleStudy.Web;

/// <summary>
/// BibleStudy in the browser: the whole program as WebAssembly. The page (docs/web/host.js, module "bsweb") has brought back the kept data into the
/// folder of the program before this starts, and keeps it again after every change.
/// </summary>
static partial class Program
{
    static async Task Main()
    {
        Environment.SetEnvironmentVariable("BIBLESTUDY_DATADIR", "/data");
        Environment.SetEnvironmentVariable("BIBLESTUDY_BACKUPDIR", "/tmp/BibleStudy-Backup");   // not kept: handed over as a download
        if (IsPhone()) Environment.SetEnvironmentVariable("BIBLESTUDY_PHONE", "1");
        OnHide(() => _ = BibleStudy.App.App.SaveForBackground());
        await AppBuilder.Configure<BibleStudy.App.App>().WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter", FontFallbacks = [.. Fallbacks.Select(f => new FontFallback { FontFamily = new FontFamily(f) })] })
            .StartBrowserAppAsync("out");
        Started();
    }

    // a page finds no fonts of the system: the scripts of the Bible texts need their own
    static readonly string[] Fallbacks =
    [
        "avares://BibleStudy.App/Assets/Fonts#EB Garamond",
        .. new[] { "Noto Serif Hebrew", "Noto Sans Symbols 2", "Noto Sans Math", "Noto Sans Symbols", "Noto Sans Mono", "Noto Sans JP", "Noto Naskh Arabic", "Noto Serif Devanagari", "Noto Emoji" }
            .Select(f => "avares://BibleStudy.App/WebFonts#" + f),
    ];

    [JSImport("isPhone", "bsweb")] private static partial bool IsPhone();
    [JSImport("onHide", "bsweb")] private static partial void OnHide([JSMarshalAs<JSType.Function>] Action save);
    [JSImport("started", "bsweb")] private static partial void Started();
}
