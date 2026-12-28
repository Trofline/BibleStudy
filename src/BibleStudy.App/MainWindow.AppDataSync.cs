using System.Reflection;
using System.Text.Json;
using BibleStudy.Core;
using BibleStudy.Core.Storage;
using BibleStudy.Core.Sync;

namespace BibleStudy.App;

/// <summary>
/// The person's own data of the program that is not in a vault, for the device sync (see <see cref="AppData"/>): every setting except the few
/// that belong to one device, the verses to learn by heart, the vocabulary and the own languages of the interface.
/// A value changed on both devices goes to the one changed last (see <see cref="AppDataTimes"/>).
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// The settings that stay on each device. Everything else goes to every device, also settings added later.
    /// Why each stays: the window and its panels (a phone has no windows, a second PC another screen); where one reads right now; folders and
    /// paths of this computer; what is installed or chosen for this device's hardware (updates, plugins, Ollama, the AI program on the PC,
    /// microphone and camera, downloaded voices); the identity of this device in "Study together" (friends know this device by it);
    /// what this device's own guided tours and notices showed already; one-time upgrades of the settings file; and the acceptance of the terms,
    /// which each device asks for itself.
    /// </summary>
    internal static readonly HashSet<string> DeviceOnlySettings = new(StringComparer.Ordinal)
    {
        // window, panels, layout
        nameof(AppSettings.WindowBounds), nameof(AppSettings.Windows), nameof(AppSettings.Layouts), nameof(AppSettings.LastLayout), nameof(AppSettings.ActiveLayout),
        nameof(AppSettings.SideOpen), nameof(AppSettings.SideWidth), nameof(AppSettings.SideTab), nameof(AppSettings.SplitView), nameof(AppSettings.SplitPanes),
        nameof(AppSettings.SplitWidths), nameof(AppSettings.FocusMode), nameof(AppSettings.TabOrder), nameof(AppSettings.PinnedTab), nameof(AppSettings.PinnedTabs),
        nameof(AppSettings.RememberWindow), nameof(AppSettings.RestoreWindows), nameof(AppSettings.StartMode), nameof(AppSettings.Tray), nameof(AppSettings.CloseToTray),
        nameof(AppSettings.TaskbarReveal), nameof(AppSettings.GlobalHotkeyEnabled), nameof(AppSettings.WaitForPhoneOnClose), nameof(AppSettings.WarnSigningEnds),
        // where one reads right now (each vault keeps its own last place, which does travel)
        nameof(AppSettings.TranslationId), nameof(AppSettings.BookId), nameof(AppSettings.Chapter), nameof(AppSettings.Vault), nameof(AppSettings.Resume), nameof(AppSettings.OwnTranslationPlace),
        // folders and files of this device
        nameof(AppSettings.MaterialsFolder), nameof(AppSettings.MaterialsSubfolders), nameof(AppSettings.MaterialsOpen), nameof(AppSettings.MaterialsCollapsed),
        nameof(AppSettings.MaterialsTreeHidden), nameof(AppSettings.MaterialsCompact), nameof(AppSettings.MaterialsSpots),
        nameof(AppSettings.BackupSchedule), nameof(AppSettings.BackupFolder), nameof(AppSettings.LastAutoBackup), nameof(AppSettings.BackupAsked),
        // updates and what is installed here
        nameof(AppSettings.AutoUpdate), nameof(AppSettings.AutoInstallUpdates), nameof(AppSettings.AutoInstallChosen), nameof(AppSettings.AutoInstallTried), nameof(AppSettings.BetaUpdates), nameof(AppSettings.AutoBasics), nameof(AppSettings.PreparedFor), nameof(AppSettings.LastUpdateCheck), nameof(AppSettings.SkippedVersion),
        nameof(AppSettings.PendingUpdateFile), nameof(AppSettings.PendingUpdateVersion), nameof(AppSettings.LastSeenVersion), nameof(AppSettings.AllowedPlugins),
        // the AI programs of the PC and the AI built into a phone (the keys themselves stay in each device's key store)
        nameof(AppSettings.AiDeviceFirst), nameof(AppSettings.AiEngine), nameof(AppSettings.AiModel), nameof(AppSettings.OllamaModel), nameof(AppSettings.OllamaAutoStart),
        nameof(AppSettings.OllamaTranslate), nameof(AppSettings.OllamaTranslateSize), nameof(AppSettings.CommentaryTranslate),
        // how loud this device is, voices downloaded on it, microphone and camera
        nameof(AppSettings.SoundVolume),
        nameof(AppSettings.SpeakVoice), nameof(AppSettings.SpeakVoiceIds),
        nameof(AppSettings.CollabMic), nameof(AppSettings.CollabCamera), nameof(AppSettings.CollabCameraQuality), nameof(AppSettings.CollabCameraFps),
        nameof(AppSettings.CollabMicGain), nameof(AppSettings.CollabVolume), nameof(AppSettings.CollabPeopleVolume),
        // this device in "Study together", and the consents each device asks for itself
        nameof(AppSettings.CollabId), nameof(AppSettings.CollabFriends), nameof(AppSettings.CollabConsent), nameof(AppSettings.TermsAccepted),
        nameof(AppSettings.ErrorReports), nameof(AppSettings.ErrorReportsAsked),
        // what this device showed already, and one-time upgrades of the settings file
        nameof(AppSettings.SetupDone), nameof(AppSettings.TourPending), nameof(AppSettings.DeepTourStep), nameof(AppSettings.DeepTourSeen), nameof(AppSettings.DeepTourOffered),
        nameof(AppSettings.DeepTourDone), nameof(AppSettings.TabToursSeen), nameof(AppSettings.TabToursAsked), nameof(AppSettings.ReadGesturesSeen), nameof(AppSettings.IntroSeen), nameof(AppSettings.HomeHintSeen), nameof(AppSettings.TipShown),
        nameof(AppSettings.SuggestionsSeen), nameof(AppSettings.BroadcastsSeen), nameof(AppSettings.LastSuggestionDay), nameof(AppSettings.SourcesNoticeSeen), nameof(AppSettings.ImportRefreshAsked), nameof(AppSettings.ImportRefreshDeclined),
        nameof(AppSettings.WebNoteSeen),
        nameof(AppSettings.ReminderShownOn), nameof(AppSettings.ReminderAsked), nameof(AppSettings.AccentDefaultMoved), nameof(AppSettings.ParallelAlignedDefault), nameof(AppSettings.GlassLookDefaulted), nameof(AppSettings.MotionDefaulted), nameof(AppSettings.CommentaryInTextDefaulted),
        nameof(AppSettings.AnimationLevel), nameof(AppSettings.CategoriesSeeded),
    };

    static PropertyInfo[]? _sharedSettings;

    /// <summary>The settings that go to every device: all public settings except <see cref="DeviceOnlySettings"/>.</summary>
    internal static PropertyInfo[] SharedSettingProperties => _sharedSettings ??=
        [.. typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0 && !DeviceOnlySettings.Contains(p.Name))
            .OrderBy(p => p.Name, StringComparer.Ordinal)];

    static PropertyInfo? SettingProperty(string name) => SharedSettingProperties.FirstOrDefault(p => p.Name == name);

    AppDataTimes? _appDataTimes;
    AppDataTimes AppDataTimes => _appDataTimes ??= new AppDataTimes(Path.Combine(AppPaths.Root, "sync-times-2.json"));   // "-2": the times of 1.9.91 guessed a first change from the settings file and are not used

    /// <summary>The own languages of the interface (files in the data folder's "lang" folder), at most this big each.</summary>
    const long MaxLanguageFile = 3 * 1024 * 1024;

    static string LanguageDir => Path.Combine(AppPaths.Root, "lang");

    static Dictionary<string, string> CollectLanguages()
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (Directory.Exists(LanguageDir))
                foreach (var f in new DirectoryInfo(LanguageDir).GetFiles("*.json"))
                    if (f.Length <= MaxLanguageFile && IsLanguageFileName(f.Name)) files[f.Name] = File.ReadAllText(f.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); }
        return files;
    }

    /// <summary>"de.json", "pt-BR.json": a plain name, never a path (a name from another device must not reach outside the folder).</summary>
    static bool IsLanguageFileName(string name) =>
        name.Length is > 5 and < 40 && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && name[..^5].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    Dictionary<string, Dictionary<string, string>> CollectAppData()
    {
        var settings = new Dictionary<string, string>();
        foreach (var p in SharedSettingProperties) settings[p.Name] = JsonSerializer.Serialize(p.GetValue(_settings), p.PropertyType);
        var sets = new Dictionary<string, Dictionary<string, string>>
        {
            ["settings"] = settings,
            ["memory"] = Memory.Export(),
            ["learn"] = Learn.Export(),
            ["lang"] = CollectLanguages(),
        };
        var times = AppDataTimes.Touch(sets);
        times[DeviceKindKey] = AppPlatform.IsMobile ? "phone" : "desktop";
        sets[AppDataTimes.SetName] = times;
        sets[VerseEditSet] = _edits.Export();
        sets[OwnTranslationSet] = _own.Export();   // (each verse carries the time of its change itself)
        return sets;
    }

    /// <summary>The verses of "Meine Übersetzung": merged by the time of the change of each verse (see OwnTranslationStore.Merge), not in three ways.</summary>
    const string OwnTranslationSet = "translation";

    /// <summary>The verses worded differently in other Bibles, merged in the same way (see VerseEditStore.Merge).</summary>
    const string VerseEditSet = "verse-edits";

    /// <summary>In the times: what kind of device sent them ("desktop" or "phone"); its settings win when no side knows when a value changed.</summary>
    const string DeviceKindKey = "@device";

    /// <summary>Takes over what another device changed (three ways, as in the vault) and shows it.</summary>
    void MergeAppData(Dictionary<string, Dictionary<string, string>> theirs, Dictionary<string, Dictionary<string, string>>? bas)
    {
        if (theirs.GetValueOrDefault(OwnTranslationSet) is { } verses) MergeOwnTranslation(verses);
        if (theirs.GetValueOrDefault(VerseEditSet) is { } edits) MergeVerseEdits(edits);
        var mine = CollectAppData();
        Dictionary<string, string> Merged(string set)
        {
            var merged = AppData.Merge(mine[set], theirs.GetValueOrDefault(set) ?? [], bas?.GetValueOrDefault(set),
                AppDataTimes.Of(mine, set), AppDataTimes.Of(theirs, set));
            // what came from there keeps the time it was changed there (else it would count as changed here now, and win the next conflict)
            var theirTimes = AppDataTimes.Of(theirs, set);
            foreach (var (key, value) in merged)
                if (mine[set].GetValueOrDefault(key) != value && theirs.GetValueOrDefault(set)?.GetValueOrDefault(key) == value)
                    AppDataTimes.Adopt(set, key, value, theirTimes?.GetValueOrDefault(key) ?? 0);
            return merged;
        }

        // the settings by the time of the change (see AppData.MergeLatest); from a version without times as before
        Dictionary<string, string> settings;
        if (theirs.GetValueOrDefault(AppDataTimes.SetName) is { } theirTimesSet && theirs.GetValueOrDefault("settings") is { } theirSettings)
        {
            var theirKind = theirTimesSet.GetValueOrDefault(DeviceKindKey);
            bool? theirsWin = theirKind is null ? null : (theirKind == "desktop") == AppPlatform.IsMobile ? theirKind == "desktop" : null;
            var theirTimes = AppDataTimes.Of(theirs, "settings")!;
            settings = AppData.MergeLatest(mine["settings"], theirSettings, AppDataTimes.Of(mine, "settings") ?? [], theirTimes, theirsWin,
                new HashSet<string>(StringComparer.Ordinal) { nameof(AppSettings.PlanDoneDays) });
            foreach (var (key, value) in settings)
                if (mine["settings"].GetValueOrDefault(key) != value) AppDataTimes.Adopt("settings", key, value, theirTimes.GetValueOrDefault(key));
        }
        else settings = Merged("settings");
        var changed = new List<string>();
        foreach (var (name, json) in settings)
        {
            if (mine["settings"].GetValueOrDefault(name) == json || SettingProperty(name) is not { } p) continue;
            try { p.SetValue(_settings, JsonSerializer.Deserialize(json, p.PropertyType)); changed.Add(name); }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { ErrorLog.Write(ex); }
        }
        if (changed.Count > 0)
        {
            SaveSettings();
            ShowSyncedSettings(changed);
        }

        var memory = Merged("memory");
        if (!SameSet(memory, mine["memory"])) { Memory.ReplaceAll(memory); if (!MemoryPanel.IsEffectivelyVisible) BuildMemoryUi(); }
        var learn = Merged("learn");
        if (!SameSet(learn, mine["learn"])) { Learn.ReplaceAll(learn); if (!LearnPanel.IsEffectivelyVisible) BuildLearnUi(); }
        // an older version sends no languages: then nothing is deleted here
        if (theirs.ContainsKey("lang"))
        {
            var lang = Merged("lang");
            if (!SameSet(lang, mine["lang"])) WriteLanguages(mine["lang"], lang);
        }
    }

    void WriteLanguages(IReadOnlyDictionary<string, string> had, IReadOnlyDictionary<string, string> now)
    {
        try
        {
            Directory.CreateDirectory(LanguageDir);
            foreach (var (name, text) in now)
                if (IsLanguageFileName(name) && had.GetValueOrDefault(name) != text) SafeFile.WriteAllText(Path.Combine(LanguageDir, name), text);
            foreach (var name in had.Keys.Where(n => !now.ContainsKey(n) && IsLanguageFileName(n)))
                File.Delete(Path.Combine(LanguageDir, name));
            Loc.Rediscover();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex); }
    }

    static bool SameSet(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);
}
