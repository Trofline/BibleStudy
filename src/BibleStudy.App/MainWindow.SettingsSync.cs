using BibleStudy.Core.Storage;

namespace BibleStudy.App;

/// <summary>
/// Settings that came from another device are shown at once: the switch, slider or list of each one is set to the new value, and its own handler
/// does what it does when the person changes it here (redraws the text, changes the colors …). A few only take effect at the next start (the
/// language of the interface); everything else is read where it is used, so it is current the next time.
/// </summary>
public partial class MainWindow
{
    /// <summary>Settings whose control is set again to show the new value; null for a setting that is read where it is used.</summary>
    Dictionary<string, Action> LiveSettings() => new(StringComparer.Ordinal)
    {
        [nameof(AppSettings.Theme)] = () => ThemeBox.SelectedIndex = _settings.Theme switch { "Light" => 1, "Dark" => 2, _ => 0 },
        [nameof(AppSettings.FontSize)] = () => FontSlider.Value = _settings.FontSize,
        [nameof(AppSettings.StartOnHome)] = () => StartHomeCheck.IsChecked = _settings.StartOnHome,
        [nameof(AppSettings.HomeOrder)] = HomeLayoutChanged,
        [nameof(AppSettings.HomeHidden)] = HomeLayoutChanged,
        [nameof(AppSettings.HomeAdded)] = HomeLayoutChanged,
        [nameof(AppSettings.SyncMaterials)] = () => SyncMaterialsCheck.IsChecked = _settings.SyncMaterials,
        [nameof(AppSettings.AutoMarkRead)] = () => AutoReadCheck.IsChecked = _settings.AutoMarkRead,
        [nameof(AppSettings.AutoTagBook)] = () => AutoTagCheck.IsChecked = _settings.AutoTagBook,
        [nameof(AppSettings.ReaderFont)] = () => { BuildFontPanel(); _ = RedrawChapterAsync(); },
        [nameof(AppSettings.LineSpacing)] = () => LineSlider.Value = _settings.LineSpacing,
        [nameof(AppSettings.ReaderWidth)] = () => WidthSlider.Value = _settings.ReaderWidth,
        [nameof(AppSettings.SpeakRate)] = () => SpeakSlider.Value = _settings.SpeakRate,
        [nameof(AppSettings.VerseNumbers)] = () => VerseNumberBox.SelectedIndex = Math.Max(0, Array.IndexOf(VerseNumberModes, _settings.VerseNumbers)),
        [nameof(AppSettings.HeadingMode)] = () => HeadingModeBox.SelectedIndex = Math.Max(0, Array.IndexOf(HeadingModes, _settings.HeadingMode)),
        [nameof(AppSettings.HeadingScale)] = () => HeadingSizeSlider.Value = Math.Clamp(_settings.HeadingScale, 0.8, 2.0),
        [nameof(AppSettings.TranslateMeanings)] = () => TranslateMeaningsCheck.IsChecked = _settings.TranslateMeanings,
        [nameof(AppSettings.ShowCommentaries)] = () => CommentariesCheck.IsChecked = _settings.ShowCommentaries,
        [nameof(AppSettings.CommentaryInText)] = () => CommentaryInTextBox.SelectedIndex = Math.Max(0, Array.IndexOf(CommentaryInTextModes, _settings.CommentaryInText)),
        [nameof(AppSettings.JesusRed)] = () => JesusRedCheck.IsChecked = _settings.JesusRed,
        [nameof(AppSettings.JesusFromKjv)] = () => JesusFromKjvCheck.IsChecked = _settings.JesusFromKjv,
        [nameof(AppSettings.ExplainOldWords)] = () => OldWordsCheck.IsChecked = _settings.ExplainOldWords,
        [nameof(AppSettings.Justify)] = () => JustifyCheck.IsChecked = _settings.Justify,
        [nameof(AppSettings.BookScenes)] = () => SceneCheck.IsChecked = _settings.BookScenes,
        [nameof(AppSettings.SceneDaylight)] = () => SceneDaylightCheck.IsChecked = _settings.SceneDaylight,
        [nameof(AppSettings.SceneLife)] = () => SceneLifeCheck.IsChecked = _settings.SceneLife,
        [nameof(AppSettings.SceneSeasons)] = () => SceneSeasonsCheck.IsChecked = _settings.SceneSeasons,
        [nameof(AppSettings.SceneWeather)] = () => SceneWeatherCheck.IsChecked = _settings.SceneWeather,
        [nameof(AppSettings.SoundTones)] = () => SoundTonesCheck.IsChecked = _settings.SoundTones,
        [nameof(AppSettings.BookAmbience)] = () => AmbienceCheck.IsChecked = _settings.BookAmbience,
        [nameof(AppSettings.QuietMode)] = () => QuietModeCheck.IsChecked = _settings.QuietMode,
        [nameof(AppSettings.LargeInitial)] = () => LargeInitialCheck.IsChecked = _settings.LargeInitial,
        [nameof(AppSettings.PoetryInLines)] = () => PoetryCheck.IsChecked = _settings.PoetryInLines,
        [nameof(AppSettings.ReadingLine)] = () => ReadingLineCheck.IsChecked = _settings.ReadingLine,
        [nameof(AppSettings.ChapterHeading)] = () => HeadingCheck.IsChecked = _settings.ChapterHeading,
        [nameof(AppSettings.ScrollMarksRead)] = () => ScrollReadCheck.IsChecked = _settings.ScrollMarksRead,
        [nameof(AppSettings.Haptics)] = () => HapticsCheck.IsChecked = _settings.Haptics,
        [nameof(AppSettings.LiveReading)] = () => LiveReadingCheck.IsChecked = _settings.LiveReading,
        [nameof(AppSettings.Animations)] = () => AnimationsCheck.IsChecked = _settings.Animations,
        [nameof(AppSettings.ReducedMotion)] = () => ReducedMotionCheck.IsChecked = _settings.ReducedMotion,
        [nameof(AppSettings.GlassLook)] = () => GlassLookCheck.IsChecked = _settings.GlassLook,
        [nameof(AppSettings.CloseAnimation)] = () => CloseAnimBox.SelectedIndex = Math.Max(0, Array.IndexOf(CloseStyles, CloseStyle)),
        [nameof(AppSettings.HighContrast)] = () => HighContrastCheck.IsChecked = _settings.HighContrast,
        [nameof(AppSettings.ReadableText)] = () => ReadableTextCheck.IsChecked = _settings.ReadableText,
        [nameof(AppSettings.HebrewVowels)] = () => HebrewVowelsCheck.IsChecked = _settings.HebrewVowels,
        [nameof(AppSettings.HebrewAccents)] = () => HebrewAccentsCheck.IsChecked = _settings.HebrewAccents,
        [nameof(AppSettings.SelectionColor)] = () => SelectionColorBox.SelectedIndex = _settings.SelectionColor switch { "Gray" => 1, "Blue" => 2, _ => 0 },
        [nameof(AppSettings.SelectWholeWords)] = () => SelectModeBox.SelectedIndex = _settings.SelectWholeWords ? 0 : 1,
        [nameof(AppSettings.BookNames)] = () => BookNamesBox.SelectedIndex = _settings.BookNames switch { "de" => 1, "en" => 2, _ => 0 },
        [nameof(AppSettings.ShareMarksAcrossTranslations)] = () => ShareMarksCheck.IsChecked = _settings.ShareMarksAcrossTranslations,
        [nameof(AppSettings.ShowKeywords)] = () => KeywordsCheck.IsChecked = _settings.ShowKeywords,
        [nameof(AppSettings.SelectionPopup)] = () => SelectionPopupCheck.IsChecked = _settings.SelectionPopup,
        [nameof(AppSettings.XrefClickOpensTab)] = () => XrefTabCheck.IsChecked = _settings.XrefClickOpensTab,
        [nameof(AppSettings.ShowStepLexicon)] = () => ShowStepCheck.IsChecked = _settings.ShowStepLexicon,
        [nameof(AppSettings.ShowClock)] = () => ShowClockCheck.IsChecked = _settings.ShowClock,
        [nameof(AppSettings.ShowPatchNotesAfterUpdate)] = () => PatchNotesAutoCheck.IsChecked = _settings.ShowPatchNotesAfterUpdate,
        [nameof(AppSettings.AutoSaveDocs)] = () => DocAutoSaveBtn.IsChecked = _settings.AutoSaveDocs,
        [nameof(AppSettings.SearchOriginal)] = () => SearchOriginalCheck.IsChecked = _settings.SearchOriginal,
        [nameof(AppSettings.SearchCase)] = () => SearchCaseCheck.IsChecked = _settings.SearchCase,
        [nameof(AppSettings.SearchSimilar)] = () => SearchSimilarCheck.IsChecked = _settings.SearchSimilar,
        [nameof(AppSettings.SearchIgnoreAccents)] = () => SearchAccentsCheck.IsChecked = _settings.SearchIgnoreAccents,
        [nameof(AppSettings.MarksByColor)] = () => MarksByColorBtn.IsChecked = _settings.MarksByColor,
        [nameof(AppSettings.MarksAllVaults)] = () => MarksTopBtn.IsChecked = _settings.MarksAllVaults,
        [nameof(AppSettings.TodosAllVaults)] = () => TodoAllVaultsCheck.IsChecked = _settings.TodosAllVaults,
        [nameof(AppSettings.QuickMark)] = () => QuickMarkBtn.IsChecked = _settings.QuickMark,
        [nameof(AppSettings.ReadingReminder)] = () => ReminderCheck.IsChecked = _settings.ReadingReminder,
        [nameof(AppSettings.ReminderTime)] = () => ReminderTimeBox.SelectedItem = _settings.ReminderTime,
        // no control of their own: applied directly
        [nameof(AppSettings.Accent)] = () => { ApplyAccent(_settings.Accent, persist: false); BuildAccentPanel(); },
        [nameof(AppSettings.CustomAccents)] = BuildAccentPanel,
        [nameof(AppSettings.DarkBackground)] = () => { ApplyDarkBackground(); ApplyAccent(_settings.Accent, persist: false); BuildMoodPanel(); },
        [nameof(AppSettings.LightBackground)] = () => { ApplyLightBackground(); ApplyAccent(_settings.Accent, persist: false); BuildMoodPanel(); },
        [nameof(AppSettings.EasyMode)] = ApplyEasyMode,
        [nameof(AppSettings.Logo)] = () => ApplyLogo(_settings.Logo, save: false),
        [nameof(AppSettings.Categories)] = BuildCategoryChips,
        [nameof(AppSettings.ColorNames)] = BuildColorNamesPanel,
        [nameof(AppSettings.DefaultColor)] = BuildDefaultColorPanel,
        [nameof(AppSettings.SubMarkColor)] = BuildSubMarkPanel,
        [nameof(AppSettings.CustomSubColors)] = BuildSubMarkPanel,
        [nameof(AppSettings.PlanId)] = BuildPlanUi,
        [nameof(AppSettings.PlanStart)] = BuildPlanUi,
        [nameof(AppSettings.PlanDoneDays)] = BuildPlanUi,
        [nameof(AppSettings.CustomPlan)] = BuildPlanUi,
        [nameof(AppSettings.FavoriteTranslations)] = RefreshFavoriteSettings,
        [nameof(AppSettings.AiContext)] = () => AiContextBox.Text = _settings.AiContext,
        [nameof(AppSettings.AiApiModel)] = () => AiApiModelBox.Text = _settings.AiApiModel,
    };

    /// <summary>Settings that only take effect when the program starts again.</summary>
    static readonly HashSet<string> SettingsForNextStart = new(StringComparer.Ordinal) { nameof(AppSettings.Language) };

    /// <summary>Some text-drawing settings have no control and are drawn with the next chapter: drawn again at once.</summary>
    static readonly HashSet<string> RedrawSettings = new(StringComparer.Ordinal)
    {
        nameof(AppSettings.JesusColor), nameof(AppSettings.CustomJesusColors), nameof(AppSettings.TranslationAliases), nameof(AppSettings.ParallelColors),
        nameof(AppSettings.ShowDifferences), nameof(AppSettings.ParallelSync), nameof(AppSettings.ParallelStacked), nameof(AppSettings.XrefInText), nameof(AppSettings.MarkBoth), nameof(AppSettings.MarkStrong), nameof(AppSettings.MarkWord),
    };

    /// <summary>Shows the settings that came from another device (see the class).</summary>
    void ShowSyncedSettings(IReadOnlyList<string> names)
    {
        var live = LiveSettings();
        var redraw = false;
        foreach (var name in names)
        {
            if (live.TryGetValue(name, out var show))
            {
                try { show(); }
                catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException or ArgumentException) { ErrorLog.Write(ex); }
            }
            else if (RedrawSettings.Contains(name)) redraw = true;
        }
        SaveSettings();   // the handlers may have rounded a value
        if (redraw) _ = RedrawChapterAsync();
        StatusText.Text = names.Any(SettingsForNextStart.Contains)
            ? L("Einstellungen vom anderen Gerät übernommen. Die Sprache wechselt beim nächsten Start.")
            : L("Einstellungen vom anderen Gerät übernommen.");
    }
}
