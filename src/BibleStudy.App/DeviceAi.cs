using BibleStudy.Core.Ai;

namespace BibleStudy.App;

/// <summary>How the AI built into this phone stands.</summary>
public enum DeviceAiState
{
    /// <summary>This phone has none (too old, or the maker offers none).</summary>
    None,
    /// <summary>Apple Intelligence is there but switched off in the settings of the iPhone.</summary>
    TurnedOff,
    /// <summary>The phone is loading it by itself: later.</summary>
    Preparing,
    /// <summary>It can be loaded now (Android asks the app to start that).</summary>
    Downloadable,
    Ready,
}

/// <summary>Why the AI of the phone gave no answer.</summary>
public enum DeviceAiProblem { Refused, TooLong, Language, Busy, Quota, NotReady, Failed }

public sealed class DeviceAiException(DeviceAiProblem problem, string? detail = null) : Exception(detail ?? problem.ToString())
{
    public DeviceAiProblem Problem { get; } = problem;
}

/// <summary>The AI built into a phone: it answers on the device, without internet, without a key and without costs.</summary>
public interface IDeviceAi
{
    /// <summary>"Apple Intelligence" or "Gemini Nano".</summary>
    string Name { get; }
    /// <summary>The maker lets only adults use it in apps (Google's terms for Gemini Nano): the user confirms that once.</summary>
    bool AdultsOnly => false;
    Task<DeviceAiState> StateAsync();
    /// <summary>Loads the model (only where the state is Downloadable); tells the bytes loaded so far.</summary>
    Task DownloadAsync(Action<long> loaded, CancellationToken ct);
    /// <summary>How many tokens it reads and writes in one conversation.</summary>
    Task<int> ContextAsync();
    /// <summary>Whether it speaks a language ("de"); true where the phone does not tell.</summary>
    bool Speaks(string language);
    /// <summary>Writes an answer; <paramref name="soFar"/> gets the whole text again and again as it grows. Returns the finished text.</summary>
    /// <exception cref="DeviceAiException"/>
    Task<string> AskAsync(DeviceAiRequest request, Action<string> soFar, CancellationToken ct);
}

public static class DeviceAi
{
    /// <summary>The AI of this phone; null on a computer. (Tests put their own here.)</summary>
    public static IDeviceAi? Current { get; set; } =
#if IOS
        IosDeviceAi.Find();
#elif ANDROID
        new AndroidDeviceAi();
#else
        null;
#endif

    /// <summary>The reason in words for the user, with what they can do.</summary>
    public static string Describe(DeviceAiProblem problem) => problem switch
    {
        DeviceAiProblem.Refused => L("Die KI dieses Handys wollte darauf nicht antworten. Stell die Frage anders oder nutze einen eigenen API-Schlüssel."),
        DeviceAiProblem.TooLong => L("Das war zu lang für die KI dieses Handys. Frag kürzer oder beginne ein neues Gespräch."),
        DeviceAiProblem.Language => L("Die KI dieses Handys spricht diese Sprache nicht. Mit einem eigenen API-Schlüssel geht es (Einstellungen → KI)."),
        DeviceAiProblem.Busy => L("Die KI dieses Handys ist gerade beschäftigt. Versuch es gleich noch einmal."),
        DeviceAiProblem.Quota => L("Das Handy lässt für heute keine weiteren Fragen an seine KI zu, um den Akku zu schonen. Morgen geht es wieder."),
        DeviceAiProblem.NotReady => L("Die KI dieses Handys ist noch nicht bereit. Lass das Handy eine Weile im WLAN und versuch es später noch einmal."),
        _ => L("Die KI dieses Handys hat nicht geantwortet. Versuch es noch einmal."),
    };
}
