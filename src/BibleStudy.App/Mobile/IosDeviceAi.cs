#if IOS
using System.Runtime.InteropServices;
using System.Text.Json;
using BibleStudy.Core.Ai;

namespace BibleStudy.App;

/// <summary>
/// Apple Intelligence: the language model that iOS 26 and later has on an iPhone 15 Pro and newer. Apple offers it to Swift only, so a small
/// Swift library asks it (Widget/AiBridge.swift). It is asked again and again how far the answer is; it never calls into the app.
/// </summary>
sealed class IosDeviceAi : IDeviceAi
{
    internal const string Lib = "BibleStudyAi";

    [DllImport(Lib)] static extern int bs_ai_state();
    [DllImport(Lib)] static extern int bs_ai_context();
    [DllImport(Lib)] static extern int bs_ai_speaks([MarshalAs(UnmanagedType.LPUTF8Str)] string code);
    [DllImport(Lib)] static extern int bs_ai_ask([MarshalAs(UnmanagedType.LPUTF8Str)] string json);
    [DllImport(Lib)] static extern IntPtr bs_ai_read(int id, out int stand);
    [DllImport(Lib)] static extern void bs_ai_free(IntPtr text);
    [DllImport(Lib)] static extern void bs_ai_end(int id);

    /// <summary>Null before iOS 26, or when the app was built without the library.</summary>
    public static IosDeviceAi? Find()
    {
        try
        {
            if (!UIKit.UIDevice.CurrentDevice.CheckSystemVersion(26, 0) || !IosFrameworks.Has(Lib)) return null;
            Console.WriteLine($"[ai] library there, state {bs_ai_state()}, {bs_ai_context()} tokens");
            return new IosDeviceAi();
        }
        catch (Exception ex) { ErrorLog.Write(ex); return null; }
    }

    public string Name => "Apple Intelligence";

    public Task<DeviceAiState> StateAsync() => Task.Run(() => bs_ai_state() switch
    {
        1 => DeviceAiState.TurnedOff,
        2 => DeviceAiState.Preparing,
        3 => DeviceAiState.Ready,
        _ => DeviceAiState.None,
    });

    public Task DownloadAsync(Action<long> loaded, CancellationToken ct) => Task.CompletedTask;   // iOS loads it by itself

    public Task<int> ContextAsync() => Task.Run(bs_ai_context);

    public bool Speaks(string language) => bs_ai_speaks(language) == 1;

    public async Task<string> AskAsync(DeviceAiRequest request, Action<string> soFar, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(new
        {
            instructions = request.Instructions, history = request.History.Select(t => new { q = t.Question, a = t.Answer }).ToArray(),
            prompt = request.Prompt, maxTokens = request.MaxAnswerTokens,
        });
        var id = bs_ai_ask(json);
        if (id == 0) throw new DeviceAiException(DeviceAiProblem.NotReady);
        try
        {
            var shown = "";
            while (true)
            {
                await Task.Delay(60, ct).ConfigureAwait(false);
                var pointer = bs_ai_read(id, out var stand);
                var text = Marshal.PtrToStringUTF8(pointer) ?? "";
                bs_ai_free(pointer);
                if (stand <= 1 && text != shown) soFar(shown = text);
                switch (stand)
                {
                    case 0: continue;
                    case 1: return text;
                    case 2: throw new DeviceAiException(DeviceAiProblem.Refused, text);
                    case 3: throw new DeviceAiException(DeviceAiProblem.TooLong, text);
                    case 4: throw new DeviceAiException(DeviceAiProblem.Language, text);
                    case 5: throw new DeviceAiException(DeviceAiProblem.Busy, text);
                    case 6: throw new DeviceAiException(DeviceAiProblem.NotReady, text);
                    default: throw new DeviceAiException(DeviceAiProblem.Failed, text);
                }
            }
        }
        finally { bs_ai_end(id); }
    }
}
#endif
