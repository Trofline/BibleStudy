#if ANDROID
using Android.Runtime;
using BibleStudy.Core.Ai;

namespace BibleStudy.App;

/// <summary>
/// Gemini Nano: the AI that newer Android phones have built in (Pixel 9 and later, Galaxy S26, Z Fold7 and others). The library of Google is used
/// by a small Java class (src/BibleStudy.Android/Java/DeviceAi.java), called here by name. Its functions may wait for the
/// system, so none of them runs on the thread of the window.
/// </summary>
sealed class AndroidDeviceAi : IDeviceAi
{
    static readonly Lazy<IntPtr> Class = new(() =>
    {
        var local = JNIEnv.FindClass("de/trofline/biblestudy/DeviceAi");
        return JNIEnv.NewGlobalRef(local);
    });

    static IntPtr Method(string name, string signature) => JNIEnv.GetStaticMethodID(Class.Value, name, signature);

    static int Number(string name, string signature = "()I", params JValue[] args) => JNIEnv.CallStaticIntMethod(Class.Value, Method(name, signature), args);

    static string Text(int id) => JNIEnv.GetString(JNIEnv.CallStaticObjectMethod(Class.Value, Method("text", "(I)Ljava/lang/String;"), new JValue(id)), JniHandleOwnership.TransferLocalRef) ?? "";

    static long Loaded(int id) => JNIEnv.CallStaticLongMethod(Class.Value, Method("loaded", "(I)J"), new JValue(id));

    static void End(int id, bool stop) => JNIEnv.CallStaticVoidMethod(Class.Value, Method("end", "(IZ)V"), new JValue(id), new JValue(stop));

    public string Name => "Gemini Nano";
    public bool AdultsOnly => true;

    public Task<DeviceAiState> StateAsync() => Task.Run(() =>
    {
        try
        {
            return Number("state") switch
            {
                1 => DeviceAiState.Downloadable,
                2 => DeviceAiState.Preparing,
                3 => DeviceAiState.Ready,
                _ => DeviceAiState.None,
            };
        }
        catch (Exception ex) { ErrorLog.Write(ex); return DeviceAiState.None; }
    });

    public Task<int> ContextAsync() => Task.Run(() => Number("context") is > 0 and var n ? n : DeviceAiPrompt.SmallestContext);

    public bool Speaks(string language) => true;   // Android does not tell; it answers in many languages, some better than others

    public Task DownloadAsync(Action<long> loaded, CancellationToken ct) => Task.Run(async () =>
    {
        var id = Number("download");
        try
        {
            while (Number("stand", "(I)I", new JValue(id)) is var stand && stand != 1)
            {
                if (stand != 0) throw Problem(stand);
                loaded(Loaded(id));
                await Task.Delay(400, ct);
            }
        }
        finally { End(id, stop: false); }
    }, ct);

    public Task<string> AskAsync(DeviceAiRequest request, Action<string> soFar, CancellationToken ct) => Task.Run(async () =>
    {
        // one text for all: the older of these models know neither instructions nor a history of their own
        var prompt = JNIEnv.NewString(DeviceAiPrompt.Flat(request));
        int id;
        try { id = Number("ask", "(Ljava/lang/String;I)I", new JValue(prompt), new JValue(request.MaxAnswerTokens)); }
        finally { JNIEnv.DeleteLocalRef(prompt); }
        try
        {
            var shown = "";
            while (true)
            {
                await Task.Delay(60, ct);
                var stand = Number("stand", "(I)I", new JValue(id));
                if (stand > 1) throw Problem(stand);
                var text = Text(id);
                if (text != shown) soFar(shown = text);
                if (stand == 1) return text;
            }
        }
        finally { End(id, stop: true); }
    }, ct);

    static DeviceAiException Problem(int stand) => new(stand switch
    {
        2 => DeviceAiProblem.Refused,
        3 => DeviceAiProblem.TooLong,
        5 => DeviceAiProblem.Busy,
        6 => DeviceAiProblem.NotReady,
        7 => DeviceAiProblem.Quota,
        _ => DeviceAiProblem.Failed,
    });
}
#endif
