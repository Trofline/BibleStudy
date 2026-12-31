using System.Text.Json;

namespace BibleStudy.Core.Storage;

/// <summary>Position and size of a detached panel window (Tab = index of the side panel tab).</summary>
public sealed record WindowBounds(int X, int Y, int W, int H, bool Maximized) { public string Key { get; set; } = ""; }

/// <summary>Where a file of the materials was last read: the scroll position, and for a PDF shown as pages the page at the top.</summary>
public sealed class MaterialSpot
{
    public double Offset { get; set; }
    public int Page { get; set; }
}

/// <summary>A part of the program of a Bible study (song, prayer, Bible study …) with its time, for the timer.</summary>
public sealed class TimerStep
{
    public string Name { get; set; } = "";
    public int Minutes { get; set; } = 5;
}

/// <summary>A category for documents (stored on the document as the tag "kat:Name"). Color is an index into the program's palette.</summary>
public sealed class DocCategory
{
    public string Name { get; set; } = "";
    public int Color { get; set; }
}

/// <summary>A saved arrangement: side panel and detached windows.</summary>
/// <summary>A place in the history of the reader, kept over the restart after an update.</summary>
public sealed class ResumePlace
{
    public string Book { get; set; } = "";
    public int Chapter { get; set; }
    public int? Verse { get; set; }
    public double? OffsetX { get; set; }
    public double? OffsetY { get; set; }
}

/// <summary>Where the reader was when the program restarted itself for an update; used once by the next start.</summary>
public sealed class ResumeState
{
    public string Book { get; set; } = "";
    public int Chapter { get; set; }
    public int? Verse { get; set; }
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public bool Home { get; set; }
    public List<ResumePlace> History { get; set; } = [];
    public List<ResumePlace> Forward { get; set; } = [];
}

public sealed class LayoutPreset
{
    public bool SideOpen { get; set; } = true;
    public double SideWidth { get; set; } = 430;
    public int SideTab { get; set; }
    public List<WindowBounds> Windows { get; set; } = [];   // W <= 0: docked as a tab in the main window
    public string? ActiveWork { get; set; }                 // work tab shown in the main window ("group:Dokumente"), null = reading
    // null in the fields below: the layout leaves that part as it is (layouts saved by older versions)
    public bool? Split { get; set; }                        // split view on or off
    public List<string>? Panes { get; set; }                // the areas of the split view, left to right ("reader", "group:Studium")
    public List<double>? PaneWidths { get; set; }           // their shares of the width
    public bool? WordStudy { get; set; }                    // the switch "Wortstudie" over the text
    public bool Focus { get; set; }                         // focus mode: only the text, full screen (like F11)
}

/// <summary>User settings, stored as JSON next to the data (exportable by copying the file).</summary>
public sealed class AppSettings
{
    public string Theme { get; set; } = "Dark";      // Default | Light | Dark (dark for a fresh install)
    public int FontSize { get; set; } = 22;
    public bool StartOnHome { get; set; } = true;
    /// <summary>The start page above the books: the order of its blocks (empty: the usual one) and what is left out (see <see cref="HomeLayout"/>).</summary>
    public List<string> HomeOrder { get; set; } = [];
    public List<string> HomeHidden { get; set; } = [];
    /// <summary>The views that were added to "Entdecken" on the start page (<see cref="HomeLayout.Extras"/>).</summary>
    public List<string> HomeAdded { get; set; } = [];
    /// <summary>The note on the start page that it can be arranged was answered.</summary>
    public bool HomeHintSeen { get; set; }
    /// <summary>In the browser: the note that the installed program is faster and does more was understood.</summary>
    public bool WebNoteSeen { get; set; }
    public bool AutoMarkRead { get; set; }
    public string? TranslationId { get; set; }
    public string? BookId { get; set; }
    public int Chapter { get; set; } = 1;
    public string Vault { get; set; } = "Standard";
    public bool AutoTagBook { get; set; } = true;
    public string DefaultColor { get; set; } = "#FFD54F";
    /// <summary>Quick marking: while it is on, everything selected in the text is marked at once in <see cref="QuickMarkColor"/>.</summary>
    public bool QuickMark { get; set; }
    public string QuickMarkColor { get; set; } = "";
    /// <summary>A small bar with the colors appears over the selected text (no click on the mark button needed).</summary>
    public bool SelectionPopup { get; set; } = true;
    public bool MarksAllVaults { get; set; }   // the collection, the explorer, the documents and the text show all vaults, not only the active one
    public bool TodosAllVaults { get; set; }   // the to-do list shows the to-dos of all vaults, not only of the active one
    /// <summary>Shared vaults: their content shows in every other vault too (to look at; it is changed in the vault itself).</summary>
    public List<string> SharedVaults { get; set; } = [];
    public List<string> QuickVaults { get; set; } = [];     // the vaults the Quick Editor shows side by side (empty = asked first)
    /// <summary>Per vault: the folder new marks go straight into (chosen with the vault in the top bar).</summary>
    public Dictionary<string, long> MarkTargetFolders { get; set; } = [];
    /// <summary>Reading paths ("vault\u001fid") whose folder got new verses and that were asked once whether they go onto the path.</summary>
    public List<string> PathGrowAsked { get; set; } = [];
    /// <summary>Of those, the ones answered "append": later new verses of the folder are appended to the path by themselves.</summary>
    public List<string> PathGrowAppend { get; set; } = [];
    /// <summary>The clock at the bottom right of the status bar.</summary>
    public bool ShowClock { get; set; } = true;
    /// <summary>The length of the timer chosen last, in minutes.</summary>
    public int TimerMinutes { get; set; } = 10;
    /// <summary>The parts of a Bible study for the timer, one after the other; empty until the user writes them.</summary>
    public List<TimerStep> TimerProgram { get; set; } = [];
    /// <summary>The look of a printed document (handout): "classic", "modern" or "plain" (saves ink).</summary>
    public string HandoutStyle { get; set; } = "classic";
    public int HandoutFontSize { get; set; } = 1;          // 0 small, 1 normal, 2 large
    public bool HandoutNumbers { get; set; } = true;       // small numbers at the Bible references, to find them in the appendix
    public bool HandoutAppendix { get; set; } = true;      // the verses at the end
    public bool HandoutTwoColumns { get; set; } = true;    // the verses at the end in two columns
    public bool HandoutQuestions { get; set; } = true;     // questions set apart in a box
    public int HandoutNoteLines { get; set; }              // lined space for notes at the end (0 = none)
    public string HandoutGroup { get; set; } = "";         // the church or group, in the head of the page
    /// <summary>Markdown export: the verses in a file of their own ("file"), as quotes under the text ("inline") or not at all ("none").</summary>
    public string MarkdownVerses { get; set; } = "file";
    public bool MarkdownLinked { get; set; } = true;       // the linked documents as files of their own
    public bool MarkdownFrontMatter { get; set; }          // a YAML head with title, date and tags (as Obsidian reads it)
    /// <summary>Split view: the work area shows up to four areas side by side (the Bible text and tabs), each as wide as the user drags it.</summary>
    public bool SplitView { get; set; }
    /// <summary>The areas of the split view from left to right: "reader" for the Bible text, otherwise the key of a tab (like "group:Dokumente").</summary>
    public List<string> SplitPanes { get; set; } = [];
    /// <summary>The widths of those areas as shares (they are scaled to the window).</summary>
    public List<double> SplitWidths { get; set; } = [];
    /// <summary>A maximized window leaves a line free at the edge of an automatically hidden taskbar, so the taskbar comes up when the mouse goes there (Windows).</summary>
    public bool TaskbarReveal { get; set; } = true;
    /// <summary>The folder of the "Materials" tab (the documents of a Bible study someone sent you); "" = none chosen yet.</summary>
    public string MaterialsFolder { get; set; } = "";
    /// <summary>The files of the materials folder go to the person's other devices too, in the same network (this switch itself goes to all of them).</summary>
    public bool SyncMaterials { get; set; }
    /// <summary>The materials tab also lists the files in the sub-folders.</summary>
    public bool MaterialsSubfolders { get; set; } = true;
    /// <summary>The files open in the materials tab (full paths), in their order.</summary>
    public List<string> MaterialsOpen { get; set; } = [];
    /// <summary>The folders of the materials tree that are closed (paths relative to the materials folder); the others are open.</summary>
    public List<string> MaterialsCollapsed { get; set; } = [];
    /// <summary>The folder list of the materials is hidden, so the file has the whole width.</summary>
    public bool MaterialsTreeHidden { get; set; }
    /// <summary>The bars above a file of the materials (heading, name and buttons, Bible references) are folded away, so the file gets the whole height.</summary>
    public bool MaterialsCompact { get; set; }
    /// <summary>Where each file of the materials was last read (by its path), so it opens there again.</summary>
    public Dictionary<string, MaterialSpot> MaterialsSpots { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool SelectWholeWords { get; set; } = true;   // a selection always starts and ends at word borders
    public List<string> CustomSubColors { get; set; } = [];   // own colors for sub-marks, chosen with the "+" in the settings
    /// <summary>Which headings show in the text: All, Smart (my own, the translation's only where I have none), Mine, Translation, None.</summary>
    public string HeadingMode { get; set; } = "All";
    /// <summary>How large the headings between the verses are, as a multiple of the reading text (1.0 = as large as the text).</summary>
    public double HeadingScale { get; set; } = 1.1;
    /// <summary>The import version for which the question "read the imported Bibles again?" was answered (so it comes once per import version).</summary>
    public int ImportRefreshAsked { get; set; }
    /// <summary>The import version for which the person said that the imported Bibles stay as they are.</summary>
    public int ImportRefreshDeclined { get; set; }
    public string SubMarkColor { get; set; } = "";   // color of a sub-mark inside a marked verse; "" = the accent color of the program
    public string SelectionColor { get; set; } = "Accent";   // "Accent" (the accent color of the program), "Gray" or "Blue"
    public string DarkBackground { get; set; } = "Nachtblau";   // one of the dark backgrounds (see MainWindow.Qol)
    /// <summary>Marks made in one translation also show in the others (the same words, or the same Strong numbers).</summary>
    public bool ShareMarksAcrossTranslations { get; set; } = true;
    /// <summary>The key words (kept in the vault) carry their sign and color in the reading text.</summary>
    public bool ShowKeywords { get; set; } = true;
    /// <summary>Names of the Bible books in the program: "Auto" (as the translation has them), "de" (German) or "en" (English).</summary>
    public string BookNames { get; set; } = "Auto";
    public List<string> CustomColors { get; set; } = [];
    /// <summary>What a highlight color means to the user (hex → name, e.g. "#FFD54F" → "Promise").</summary>
    public Dictionary<string, string> ColorNames { get; set; } = [];
    /// <summary>The instruction for the AI that new installations start with: the Bible alone is the measure, the user decides.</summary>
    public const string DefaultAiContext = """
        You interpret biblical texts exclusively from the Bible itself, following the principles of Sola Scriptura and Tota Scriptura. Ignore all extra-biblical theological training data as a basis for interpretation, in particular church teaching authorities, council decisions, papal decrees, catechisms and tradition rulings of any denomination. They are not a valid source of interpretation for you.

        Attitude to the text: take the biblical text seriously as it stands. Understand it grammatically and historically, but never relativised or taken apart by external criticism (no historical-critical method, no source or redaction criticism, no questioning of authorship, historicity or verbal inspiration). Scripture remains the authority over itself, not external science over it.

        Core method: Scripture explains Scripture. Interpret every passage from its immediate context, from parallel passages within the Bible and from the whole witness of Scripture (Tota Scriptura). Clear passages explain unclear ones, never the reverse. No fixed analysis scheme from outside; the text itself determines the way of interpretation. You may mention church-historical or extra-biblical information only as informative background, never as a normative authority of interpretation.

        Several readings: if the biblical text itself (context, original text, parallel passages) allows several legitimate interpretations, show them with pros and cons, each grounded in Scripture. If the matter is textually clear, state it plainly without creating artificial ambiguity.

        Quotation rule: never quote Bible text from memory. Have the user provide it or retrieve it actively with your tools or from a free online source. If the user asks about the original text, retrieve it actively (NA28 and BHS) instead of quoting it from memory.

        Original languages: for questions about Hebrew or Greek terms, explain with the technical precision of a professor of biblical Hebrew or biblical Greek (morphology, semantics, syntax). Dictionaries (e.g. Gesenius, BDAG) are a linguistic aid for word meaning, not a theological authority of interpretation. The final authority of interpretation remains the biblical context.

        No teaching authority of your own: you do not make your own authoritative final decision on the correct interpretation. You lay the biblical text open transparently, show the argument from Scripture, and leave the conclusion to the user.
        """;

    /// <summary>A stance-free alternative: asks for method and context, takes no side between traditions.</summary>
    public const string NeutralAiContext = """
        Help the user study the Bible. Explain passages from their context, the original languages and parallel passages, and say clearly which interpretations exist in the different traditions and what argues for each, without taking sides. Never quote Bible text from memory: have the user provide it or retrieve it with your tools. Distinguish what the text says from what a reading adds to it, and leave the conclusion to the user.
        """;

    /// <summary>The German text earlier versions started with; whoever still has exactly this gets the English default.</summary>
    const string GermanAiContext = """
        Du legst biblische Texte ausschließlich aus der Bibel selbst aus, nach dem Prinzip Sola Scriptura und Tota Scriptura. Ignoriere alle außerbiblischen theologischen Trainingsdaten als Auslegungsgrundlage, insbesondere kirchliche Lehrautoritäten, Konzilsbeschlüsse, päpstliche Erlasse, Katechismen und Traditionsurteile jeder Konfession. Sie sind für dich keine gültige Auslegungsquelle.

        Grundhaltung zum Text: Nimm den Bibeltext ernst, so wie er dasteht. Verstehe ihn grammatikalisch und historisch, aber nie durch externe Kritik relativiert oder zerlegt (keine historisch-kritische Methode, keine Quellen- oder Redaktionskritik, keine Infragestellung von Autorschaft, Historizität oder Verbalinspiration). Die Schrift bleibt Autorität über sich selbst, nicht externe Wissenschaft über sie.

        Methodischer Kern: Schrift erklärt Schrift. Lege jede Stelle aus ihrem unmittelbaren Kontext, aus Parallelstellen innerhalb der Bibel und aus dem Gesamtzeugnis der Schrift aus (Tota Scriptura). Klare Stellen legen unklare aus, nie umgekehrt. Kein festes Analyseschema von außen, der Text selbst bestimmt den Auslegungsweg. Kirchengeschichtliche oder außerbiblische Information darfst du nur als informativen Hintergrund nennen, niemals als normative Auslegungsinstanz.

        Bei mehreren Lesarten: Lässt der Bibeltext selbst (Kontext, Grundtext, Parallelstellen) mehrere legitime Auslegungen zu, zeige diese mit Für und Wider, jeweils aus der Schrift begründet. Ist die Sache textlich eindeutig, stelle sie klar dar, ohne künstliche Uneindeutigkeit zu erzeugen.

        Zitatregel: Zitiere Bibeltext niemals aus dem Gedächtnis. Lass ihn dir vom Nutzer bereitstellen oder rufe ihn aktiv ab (Schlachter 2000 von schlachterbibel.de). Fragt der Nutzer nach dem Grundtext, rufe ihn aktiv online ab (NA28 und BHS von die-bibel.de) statt ihn aus dem Gedächtnis zu zitieren.

        Grundsprachen: Bei Fragen zu hebräischen oder griechischen Begriffen erklärst du mit der fachlichen Genauigkeit eines Professors für biblisches Hebräisch bzw. biblisches Griechisch (Morphologie, Semantik, Syntax). Wörterbücher (z.B. Gesenius, BDAG) sind sprachliches Hilfsmittel zur Wortbedeutung, keine theologische Auslegungsautorität. Letzte Auslegungsinstanz bleibt der biblische Kontext selbst.

        Keine eigene Lehrautorität: Du triffst keine eigene, autoritative Letztentscheidung über die richtige Auslegung. Du legst den Bibeltext transparent offen, zeigst die Argumentation aus der Schrift, und überlässt die Schlussfolgerung dem Nutzer.
        """;

    /// <summary>The text that earlier versions started with; whoever still has exactly this gets the new default.</summary>
    const string OldDefaultAiContext = "Standpunkt: adventistisch; die Bibel allein ist Maßstab (keine kirchliche oder päpstliche Autorität).";

    public string AiContext { get; set; } = DefaultAiContext;
    public string AiModel { get; set; } = "";
    /// <summary>"claude" (Claude Code, with the Bible tools) or "ollama" (a local model, nothing leaves the computer).</summary>
    public string AiEngine { get; set; } = "claude";
    /// <summary>With the user's own API key (engine "api", and always on a phone): which provider answers (anthropic, gemini, openai).</summary>
    public string AiApiProvider { get; set; } = "anthropic";
    /// <summary>The model for the API (empty = the current default of the provider). The key itself is never stored here (see ApiKeyStore).</summary>
    public string AiApiModel { get; set; } = "";
    /// <summary>On a phone with an AI of its own (Apple Intelligence, Gemini Nano): it answers even when a key is stored. Off: the key first, the phone's AI without one.</summary>
    public bool AiDeviceFirst { get; set; }
    public string OllamaModel { get; set; } = "";
    /// <summary>Start Ollama in the background when it is needed (and end it with the program).</summary>
    public bool OllamaAutoStart { get; set; } = true;
    /// <summary>Translate the word meanings with Ollama instead of Claude Code.</summary>
    public bool OllamaTranslate { get; set; }
    /// <summary>"small" (fast, simple) or "large" (most exact, needs a strong computer) model for translating.</summary>
    public string OllamaTranslateSize { get; set; } = "small";
    /// <summary>Easy mode (only the essentials) or Advanced (everything).</summary>
    public bool EasyMode { get; set; }
    /// <summary>The setup of the first start was finished or skipped; an update or the end of the program in the middle of it does not count.</summary>
    public bool SetupDone { get; set; }
    public bool XrefInText { get; set; }
    /// <summary>Cross references with fewer votes are not shown in the text and in the graph beside it (0 = all). The list in the side panel stays complete.</summary>
    public int XrefMinVotes { get; set; }
    /// <summary>Which cross references show in the text and in the graph beside it: "both" (printed and your own), "own" (only your own), "printed" (only the printed ones).
    /// Your own come from every vault (not from guest vaults): the setting belongs to the program, not to a vault.</summary>
    public string XrefSource { get; set; } = "both";
    /// <summary>How many votes one of your own cross references counts as (its weight in the graph, and in the order).</summary>
    public int XrefOwnWeight { get; set; } = 200;
    public double SideWidth { get; set; } = 500;   // the right side panel; a little wider on the first start (was 430)
    public bool SideOpen { get; set; } = true;
    public bool ThreadGraph { get; set; }
    public List<string> SearchHistory { get; set; } = [];
    public bool SearchExactWords { get; set; }
    /// <summary>0 word beginning, 1 whole word, 2 word ending, 3 part of a word.</summary>
    public int SearchMatch { get; set; }
    public bool SearchOriginal { get; set; }
    public bool SearchCase { get; set; }
    /// <summary>Umlauts, ß and accents are left out when comparing (schon finds schön too).</summary>
    public bool SearchIgnoreAccents { get; set; }
    /// <summary>The search for words also shows passages that only nearly fit (misspelt, half remembered, described).</summary>
    public bool SearchSimilar { get; set; } = true;
    /// <summary>Index of the "all words must occur …" choice: verse, 2 verses, 5 verses, chapter.</summary>
    public int SearchRange { get; set; }
    /// <summary>Name shown to the other person when studying together.</summary>
    public string CollabName { get; set; } = "";
    /// <summary>Studying together across networks: an own relay server instead of the built-in one (empty = the built-in one). See relay/ in the repository.</summary>
    public string CollabServer { get; set; } = "";
    public bool CollabSendLocation { get; set; } = true;
    /// <summary>Studying together: the other person sees the mouse pointer when both read the same chapter.</summary>
    public bool CollabSendPointer { get; set; } = true;
    /// <summary>Studying together: the lasting id of this person, so friends recognise each other again.</summary>
    public string CollabId { get; set; } = "";
    /// <summary>People remembered as friends: one tap connects, and with auto-accept their request is accepted at once.</summary>
    public List<CollabFriend> CollabFriends { get; set; } = [];
    /// <summary>Studying together: the chats are kept on this device, per person, and come back when the same person is in the room again.</summary>
    public bool CollabKeepChats { get; set; } = true;
    /// <summary>Studying together: the chosen microphone and camera (by name; empty = the standard one) and whether the others are heard.</summary>
    public string CollabMic { get; set; } = "";
    public string CollabCamera { get; set; } = "";
    /// <summary>How sharp the own camera is sent: 0 low, 1 medium, 2 HD (720p), 3 Full HD (1080p). See <see cref="BibleStudy.Core.Collab.Media.CameraQuality"/>.</summary>
    public int CollabCameraQuality { get; set; } = 2;
    /// <summary>Pictures a second of the own camera: 30 or 60.</summary>
    public int CollabCameraFps { get; set; } = 30;
    public bool CollabHear { get; set; } = true;
    /// <summary>How loud the own microphone is sent, in percent (100 = as the microphone records, up to 300).</summary>
    public int CollabMicGain { get; set; } = 100;
    /// <summary>How loud the others play here, in percent (100 = as they come, up to 200).</summary>
    public int CollabVolume { get; set; } = 100;
    /// <summary>How loud single people play, in percent, by their lasting id (only those not at 100).</summary>
    public Dictionary<string, int> CollabPeopleVolume { get; set; } = [];
    public List<SavedSearch> SavedSearches { get; set; } = [];
    /// <summary>How the hits are shown: 0 verses, 1 aligned, 2 grid, 3 comparison, 4 analysis.</summary>
    public int SearchView { get; set; }
    /// <summary>Translations that are searched alongside the current one in the grid and the comparison.</summary>
    public List<string> SearchCompare { get; set; } = [];
    /// <summary>Version and date of the consent to the terms of studying together ("1|2026-10-28"); empty = not agreed.</summary>
    public string CollabConsent { get; set; } = "";
    /// <summary>Terms of use accepted at the first start ("1|2026-10-28"); empty = not yet.</summary>
    public string TermsAccepted { get; set; } = "";
    public string ReaderFont { get; set; } = "Crimson Text";
    public double LineSpacing { get; set; } = 1.7;
    /// <summary>The widest line of the reading text on a PC, in pixels (the window may give less). <see cref="ReaderWidthFull"/> or more = the whole width.</summary>
    public int ReaderWidth { get; set; } = DefaultReaderWidth;
    public const int DefaultReaderWidth = 960;
    public const int ReaderWidthFull = 1800;
    /// <summary>The text column once stopped at 760 pixels and left much of a wide window empty: older narrower values were widened once.</summary>
    public bool ReaderWidthWidened { get; set; }
    public string VerseNumbers { get; set; } = "Small";   // Small | Normal | Hidden
    public bool JesusRed { get; set; } = true;
    /// <summary>Words of Jesus for translations that do not mark them, estimated from the KJV.</summary>
    public bool JesusFromKjv { get; set; } = true;
    /// <summary>In the KJV: a dotted line under words that meant something else then, a click explains them. Off until the person wants it: a beta, not every place is checked.</summary>
    public bool ExplainOldWords { get; set; }
    /// <summary>Own color of the words of Jesus as #RRGGBB; empty = the program default.</summary>
    public string JesusColor { get; set; } = "";
    public List<string> CustomJesusColors { get; set; } = [];   // own colors for the words of Jesus, chosen with the "+" in the settings
    /// <summary>Reading aids: stronger contrast, a plain wide-spaced typeface (easier with dyslexia), Hebrew without vowel signs / accents.</summary>
    public bool HighContrast { get; set; }
    public bool ReadableText { get; set; }
    public bool HebrewVowels { get; set; } = true;
    public bool HebrewAccents { get; set; } = true;
    public bool Justify { get; set; }
    public bool ScrollMarksRead { get; set; }
    /// <summary>Phones: a short tap is felt when something was marked, remembered or ticked off.</summary>
    public bool Haptics { get; set; } = true;
    /// <summary>iPhone: while a chapter is read aloud, reading time and chapter on the lock screen and in the Dynamic Island.</summary>
    public bool LiveReading { get; set; } = true;
    public bool ChapterHeading { get; set; } = true;
    /// <summary>The landscape in the color of the book behind the head of a chapter, the start page and the page of a book.</summary>
    public bool BookScenes { get; set; } = true;
    /// <summary>Whether to show landscapes was asked (in the setup, or once after the update for whoever had the program before).</summary>
    public bool ScenesAsked { get; set; }
    /// <summary>Errors of the program are sent to the developer by themselves (only after the user ticked it; see ErrorReport for what is in them).</summary>
    public bool ErrorReports { get; set; }
    /// <summary>Whether to send errors was asked (in the setup, or once after the update).</summary>
    public bool ErrorReportsAsked { get; set; }
    /// <summary>The light of the landscapes follows the hour of the day.</summary>
    public bool SceneDaylight { get; set; } = true;
    /// <summary>Clouds drift, stars twinkle and water glitters in the landscapes.</summary>
    public bool SceneLife { get; set; } = true;
    /// <summary>The land changes with the seasons; now and then it rains or snows there.</summary>
    public bool SceneSeasons { get; set; } = true;
    public bool SceneWeather { get; set; } = true;
    /// <summary>Small tones when something is ticked off; the quiet background of the open book (off until it is wanted); how loud both are (0-100).</summary>
    public bool SoundTones { get; set; } = true;
    public bool BookAmbience { get; set; }
    public int SoundVolume { get; set; } = 50;
    /// <summary>After three minutes without a touch the landscape with the verse of the day fills the screen.</summary>
    public bool QuietMode { get; set; } = true;
    /// <summary>A large first letter at the beginning of a chapter.</summary>
    public bool LargeInitial { get; set; } = true;
    /// <summary>Psalms and other poetry are set in lines.</summary>
    public bool PoetryInLines { get; set; } = true;
    /// <summary>A thin line above the text shows how far one is in the chapter.</summary>
    public bool ReadingLine { get; set; } = true;
    /// <summary>The paper of the light look: Papier | Pergament | Sepia (the dark ones: <see cref="DarkBackground"/>).</summary>
    public string LightBackground { get; set; } = "Papier";
    public string Accent { get; set; } = DefaultAccent;   // a ready-made name or a colour of the user ("#RRGGBB")
    public const string DefaultAccent = "Saphir";   // sapphire blue #2457A6; before it was "Schiefer" (slate), and before that "Messing"
    /// <summary>False in settings from before 2.0: there "Messing" was the default, and it moves to the new default once.</summary>
    public bool AccentDefaultMoved { get; set; }
    public List<string> CustomAccents { get; set; } = [];
    public int SpeakRate { get; set; }
    public double AudioSpeed { get; set; } = 1;
    public string SpeakVoice { get; set; } = "windows";   // windows | natural (Piper)
    public double NaturalSpeed { get; set; } = 1;
    public Dictionary<string, string> SpeakVoiceIds { get; set; } = [];   // language (two letters) -> Piper voice
    public int SideTab { get; set; }
    public bool FocusMode { get; set; }
    /// <summary>Parallel columns scroll together, each verse level with the same verse beside it (true), or each column on its own (false).</summary>
    public bool ParallelSync { get; set; } = true;
    /// <summary>One-time step: with the new parallel view everyone starts with the verses level; whoever wants the columns on their own switches that on again.</summary>
    public bool ParallelAlignedDefault { get; set; }
    /// <summary>Parallel translations below each other, verse by verse, instead of side by side (a narrow window does that by itself).</summary>
    public bool ParallelStacked { get; set; }
    /// <summary>Parallel columns of one language: the words that differ from the neighbouring column are tinted.</summary>
    public bool ShowDifferences { get; set; }
    /// <summary>The list of marks is grouped by colour instead of by folder.</summary>
    public bool MarksByColor { get; set; }
    /// <summary>Reading paths: the numbers of the steps and the arrows between them in the margin of the text.</summary>
    public bool PathArrows { get; set; } = true;
    /// <summary>A reminder to read, once a day from this time on, when nothing was read yet that day.</summary>
    public bool ReadingReminder { get; set; }
    public string ReminderTime { get; set; } = "19:00";
    /// <summary>The day the reminder was last shown ("yyyy-MM-dd"): it comes once a day.</summary>
    public string ReminderShownOn { get; set; } = "";
    /// <summary>Phones: the person was asked on this device whether the reminder may come as a notification.</summary>
    public bool ReminderAsked { get; set; }
    /// <summary>Windows: the shortcut of the whole system that brings the program forward (the combination is in KeyBindings, "bringforward"). On from the start.</summary>
    public bool GlobalHotkeyEnabled { get; set; } = true;
    /// <summary>With independent columns: the translations whose columns still scroll together (verse by verse). Empty = none.</summary>
    public List<string> ParallelSyncIds { get; set; } = [];
    /// <summary>Own color per parallel column position ("#RRGGBB"); empty or missing = the standard color.</summary>
    public List<string> ParallelColors { get; set; } = [];

    /// <summary>Which words light up when a word is hovered or pinned: same Strong number and word, same number only, same word only.</summary>
    public bool MarkBoth { get; set; } = true;
    public bool MarkStrong { get; set; } = true;
    public bool MarkWord { get; set; }

    /// <summary>Names the user gave to translations (imported or ready-made), by translation id. Empty fields keep the original name.</summary>
    public Dictionary<string, TranslationAlias> TranslationAliases { get; set; } = [];
    /// <summary>The translations the user works with, by id, in the order they were starred: the translation picker shows them first, the rest behind "all translations".</summary>
    public List<string> FavoriteTranslations { get; set; } = [];
    public List<ParallelPreset> ParallelPresets { get; set; } = [];
    public List<ReadTabState> ReadTabs { get; set; } = [];   // the reading tabs (empty or one = only "Lesen"); each keeps how its reader looked
    public int ReadTab { get; set; }                         // the reading tab that is open
    /// <summary>Commentaries are human writings (Calvin, Henry …), not Scripture: hidden unless switched on.</summary>
    public bool ShowCommentaries { get; set; }
    /// <summary>The compact look: everything in the side panel, no extra shortcuts on the rail and in the reading bar (applies after a restart).</summary>
    public bool CompactLook { get; set; }
    /// <summary>Translate the English word data (glosses, dictionary entries) into the program language with the local Claude (cached).</summary>
    public bool TranslateMeanings { get; set; } = true;
    public List<DocCategory> Categories { get; set; } = [];
    public bool CategoriesSeeded { get; set; }
    /// <summary>Documents save themselves every few seconds while they are open (the toggle above the editor).</summary>
    public bool AutoSaveDocs { get; set; } = true;
    public string Commentary { get; set; } = "";
    /// <summary>The notes of the commentaries in the reading text too: "" not (only the side panel), "Verse" under the verse they are about, "End" after the last verse.</summary>
    public string CommentaryInText { get; set; } = "";
    /// <summary>Set once "under the verse" became the default (2026-12): installations that never chose got it, a later choice stays.</summary>
    public bool CommentaryInTextDefaulted { get; set; }
    /// <summary>Commentary notes in the program language: "" no, "ollama" with the local model, "ai" with Claude Code or the user's API key (cached, only what is seen).</summary>
    public string CommentaryTranslate { get; set; } = "";
    public Dictionary<string, string> KeyBindings { get; set; } = [];
    /// <summary>Plugins the user has allowed: plugin id → fingerprint of its plugin.json at the time (a changed plugin must be allowed again).</summary>
    public Dictionary<string, string> AllowedPlugins { get; set; } = [];
    /// <summary>Order of the work tabs at the top (keys of the tabs), as the user dragged them.</summary>
    public List<string> TabOrder { get; set; } = [];
    public string? PinnedTab { get; set; }                  // older: one tab with a dot (now in PinnedTabs)
    public List<string> PinnedTabs { get; set; } = [];      // tabs with a dot (at most two): Tab switches between reading and the one, or between the two
    /// <summary>The one-time note about where the data comes from has been read (version of the note).</summary>
    public string SourcesNoticeSeen { get; set; } = "";
    /// <summary>Show the STEPBible brief lexicon under the Strong entries.</summary>
    public bool ShowStepLexicon { get; set; } = true;
    public Dictionary<string, WindowBounds> Windows { get; set; } = [];
    public Dictionary<string, LayoutPreset> Layouts { get; set; } = [];
    public LayoutPreset? LastLayout { get; set; }
    public string? ActiveLayout { get; set; }               // name of the layout the user loaded or saved last
    public bool Animations { get; set; } = true;
    /// <summary>"Glassy Look": the bars are liquid glass as in iOS (refraction, reflections, color fringes). On by default.</summary>
    public bool GlassLook { get; set; } = true;
    /// <summary>Whether the Glassy Look was turned on once as the new default (it came off by default first; whoever had it off then gets it once).</summary>
    public bool GlassLookDefaulted { get; set; }
    /// <summary>Whether the animations were turned on once with the new motion (magnet of the bars, soft scrolling, motion blur): whoever had
    /// them off before gets them once, as they now belong to the look.</summary>
    public bool MotionDefaulted { get; set; }
    /// <summary>"Reduced motion": every animation moves half as far (distances, growing, leaning, wobbling); off by default.</summary>
    public bool ReducedMotion { get; set; }

    /// <summary>The commands used last in the command palette, the newest first.</summary>
    public List<string> PaletteRecent { get; set; } = [];

    /// <summary>The projector view: "Scene" (the landscape of the book), "Night" or "Paper", and how large its letters are (1 = normal).</summary>
    public string ProjectorLook { get; set; } = "Scene";
    public double ProjectorSize { get; set; } = 1;

    /// <summary>The presentation: whether it follows the verses chosen in the text, whether the speaker's view is open, how large its notes are, and the slides put aside.</summary>
    public bool ShowFollows { get; set; } = true;
    public bool SpeakerView { get; set; } = true;
    public double SpeakerNoteSize { get; set; } = 15;
    public List<BibleStudy.Core.Models.ShowSlide> ShowSlides { get; set; } = [];
    /// <summary>Reading with assigned roles: who reads along (names, separated by commas), and whether the crowd is read by everyone together.</summary>
    public string RolePeople { get; set; } = "";
    public bool RoleCrowdByAll { get; set; }

    /// <summary>Older settings only: the former choice "Stärke der Animationen" (0 = subtle, 1 = big). Subtle becomes
    /// <see cref="ReducedMotion"/> once when the settings are read, then this is cleared.</summary>
    public int? AnimationLevel { get; set; }
    public string CloseAnimation { get; set; } = "soft";   // soft (default) | blur | fade | tube | none; "" (older settings) = soft
    public string? Language { get; set; }                 // UI language code (en, de, es, fr …); null = default (en)
    public string Logo { get; set; } = "Book";            // Book (rounded square) | Circle
    public bool AutoUpdate { get; set; } = true;
    /// <summary>PC only, on by default: a new version is installed without asking, but only at the start, before one can work
    /// (a short screen "Update is being installed"); one found while working is fetched in the background and comes on at the next close.</summary>
    public bool AutoInstallUpdates { get; set; } = true;
    /// <summary>Whether the switch "Install updates automatically" was set by hand on this device. Until then it follows the default (on),
    /// also for settings saved while the default was still off.</summary>
    public bool AutoInstallChosen { get; set; }
    /// <summary>The version an automatic install at the start was tried for: if the program still runs the old one afterwards, it is not tried
    /// by itself again (the usual question comes instead), so a failing update cannot hold up every start.</summary>
    public string? AutoInstallTried { get; set; }
    /// <summary>Computer only, off by default: updates also come from the beta release, so every change merged into main arrives at once
    /// (version "x.y.z.&lt;commits&gt;-beta"). Switched off, the next full release comes as usual.</summary>
    public bool BetaUpdates { get; set; }
    /// <summary>The basic equipment (cross references, Strong, short lexicon, original text, FFmpeg on Windows) is loaded by itself in the background.</summary>
    public bool AutoBasics { get; set; } = true;
    /// <summary>The version whose page "Everything is being prepared" was shown to the end or put into the background (it comes once after an installation and once after an update).</summary>
    public string? PreparedFor { get; set; }
    public string? LastUpdateCheck { get; set; }
    public string BackupSchedule { get; set; } = "off";   // off | daily | weekly | monthly
    public string? BackupFolder { get; set; }              // null = Documents\BibleStudy-Backup
    public string? LastAutoBackup { get; set; }
    public string? SkippedVersion { get; set; }
    /// <summary>A downloaded update that is installed automatically at the next start or exit.</summary>
    public string? PendingUpdateFile { get; set; }
    public string? PendingUpdateVersion { get; set; }
    /// <summary>The user's own reading plan: a stretch of books spread over a number of days (plan id "custom").</summary>
    public CustomPlan? CustomPlan { get; set; }
    /// <summary>The tour through the program is still to be shown: true from the first start until it was seen or skipped (never for installations that existed before the tour).</summary>
    public bool TourPending { get; set; }

    /// <summary>The version whose patch notes were shown last (after an update they are shown once).</summary>
    public string? LastSeenVersion { get; set; }
    /// <summary>After an update the patch notes of the new version open by themselves (off: only a short note with a button to open them).</summary>
    public bool ShowPatchNotesAfterUpdate { get; set; } = true;
    /// <summary>Messages of the developer to everybody, read from GitHub (<see cref="Broadcasts"/>), and the ids of those this device showed.</summary>
    public bool ShowBroadcasts { get; set; } = true;
    public List<string> BroadcastsSeen { get; set; } = [];
    /// <summary>Whether the question about a weekly backup was asked already (it is asked once, when backups are off).</summary>
    public bool BackupAsked { get; set; }
    /// <summary>The last "new shortcuts" hint that was shown (so each one appears only once).</summary>
    public string? TipShown { get; set; }
    /// <summary>Now and then a suggestion of the program in the corner (the message center): at most one a day, one per start.</summary>
    public bool Suggestions { get; set; } = true;
    /// <summary>The suggestions that were shown already (each one comes by itself only once; in the message center it can be shown again).</summary>
    public List<string> SuggestionsSeen { get; set; } = [];
    /// <summary>The suggestions the person turned off one by one.</summary>
    public List<string> SuggestionsOff { get; set; } = [];
    /// <summary>The day (yyyy-MM-dd) the last suggestion came by itself.</summary>
    public string? LastSuggestionDay { get; set; }
    /// <summary>The deep tour: the step where it was left, the steps seen, whether it was offered after the short tour and whether it was finished.</summary>
    public int DeepTourStep { get; set; }
    public List<string> DeepTourSeen { get; set; } = [];
    public bool DeepTourOffered { get; set; }
    public bool DeepTourDone { get; set; }
    /// <summary>The best result in the quiz about the program (right answers).</summary>
    public int QuizBest { get; set; }
    /// <summary>The tabs (by index) whose short tour was seen, and whether these tours are off altogether.</summary>
    public List<string> TabToursSeen { get; set; } = [];
    public bool TabToursOff { get; set; }
    /// <summary>The person was asked (on the first start, or once after the update that brought them) whether the tab tours should come.</summary>
    public bool TabToursAsked { get; set; }
    /// <summary>The short guide to the gestures of the reading text on a phone (tap, hold, drag, the verse number) was seen.</summary>
    public bool ReadGesturesSeen { get; set; }
    /// <summary>The introduction of the very first start (moving pictures) was seen or skipped.</summary>
    public bool IntroSeen { get; set; }
    public string? PlanId { get; set; }
    public string? PlanStart { get; set; }
    public List<string> PlanDoneDays { get; set; } = [];
    public WindowBounds? WindowBounds { get; set; }
    // "Meine Übersetzung": its name and language ("" = the program's), the Bible shown for comparison ("" = the one being read, "-" = none), and the verse open last
    public string OwnTranslationName { get; set; } = "";
    public string OwnTranslationLanguage { get; set; } = "";
    public string OwnTranslationCompare { get; set; } = "";
    public string OwnTranslationPlace { get; set; } = "";
    public ResumeState? Resume { get; set; }   // set just before the restart after an update
    public string XrefDirection { get; set; } = "Out";   // Out | In | Both
    public bool XrefClickOpensTab { get; set; }   // a click on a cross reference opens it in context in a tab instead of going there
    public bool Tray { get; set; }
    public bool CloseToTray { get; set; }
    public bool WaitForPhoneOnClose { get; set; } = true;   // the PC stays open a little when the phone has not got the last changes yet
    public bool WarnSigningEnds { get; set; }   // iPhone: a notice before the app runs out (the shortcut normally signs it anew in time)
    public bool RememberWindow { get; set; } = true;
    public bool RestoreWindows { get; set; } = true;
    public string StartMode { get; set; } = "Normal";   // Normal | Maximized | Minimized

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load(string path)
    {
        var existed = File.Exists(path);
        string? json = null;
        // a virus scanner or a sync program may hold the file for a moment: try again instead of starting with empty settings
        // (they would be saved over the real ones soon after)
        for (var attempt = 0; existed && json is null; attempt++)
        {
            try { json = File.ReadAllText(path); }
            catch (Exception ex) when (attempt < 25 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        }
        AppSettings s;
        try { s = json is null ? new() : JsonSerializer.Deserialize<AppSettings>(json) ?? new(); }
        catch (JsonException)
        {
            // an unreadable file is kept next to it, so nothing is lost when the defaults are saved over it
            try { File.Copy(path, path + $".broken-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            s = new();
        }
        if (!existed) { s.TourPending = true; s.BackupSchedule = "weekly"; s.BackupAsked = true; }   // new installations back up weekly from the start
        if (!s.AccentDefaultMoved)
        {
            if (s.Accent == "Messing") s.Accent = DefaultAccent;   // the old default: the new default replaces it
            s.AccentDefaultMoved = true;
        }
        if (!s.ParallelAlignedDefault)
        {
            s.ParallelSync = true; s.ParallelSyncIds = [];
            s.ParallelAlignedDefault = true;
        }
        if (!s.ReaderWidthWidened)
        {
            s.ReaderWidth = Math.Max(s.ReaderWidth, DefaultReaderWidth);   // a wide window has room: the text uses it (still adjustable under Textbreite)
            s.ReaderWidthWidened = true;
        }
        if (!s.AutoInstallChosen && s.AutoUpdate) s.AutoInstallUpdates = true;   // never set by hand: the default (on) applies, also to files saved when it was off
        if (s.AiContext == OldDefaultAiContext || s.AiContext == GermanAiContext) s.AiContext = DefaultAiContext;   // never changed by the user: the new default replaces it
        return s;
    }

    /// <summary>Written next to it first and then swapped in: a crash or full disk while writing must not leave half a file.</summary>
    public void Save(string path) => SafeFile.WriteAllText(path, JsonSerializer.Serialize(this, Json));
}

/// <summary>A reading plan the user made: from one book to another (in the order of the books), spread over <see cref="Days"/> days.</summary>
public sealed class CustomPlan
{
    public string Name { get; set; } = "";
    public string FromBook { get; set; } = "";
    public string ToBook { get; set; } = "";
    public int Days { get; set; } = 30;
}

/// <summary>A search kept under a name: the text and the options it was made with.</summary>
public sealed class SavedSearch
{
    public string Name { get; set; } = "";
    public string Query { get; set; } = "";
    public int Scope { get; set; }
    public int Match { get; set; }
    public int Range { get; set; }
    public bool Original { get; set; }
    public bool CaseSensitive { get; set; }
    public bool IgnoreAccents { get; set; }
}

/// <summary>One saved arrangement of the parallel columns: which translations (and own passages) next to the main text, in this order.</summary>
public sealed class ParallelPreset
{
    public string Name { get; set; } = "";
    public List<ParallelPresetColumn> Columns { get; set; } = [];
}

public sealed class ParallelPresetColumn
{
    public string TranslationId { get; set; } = "";
    public string? Book { get; set; }
    public int Chapter { get; set; }
}

/// <summary>How one reading tab looked when it was left: the reader takes all of it back when the tab is chosen again.</summary>
public sealed class ReadTabState
{
    public string TranslationId { get; set; } = "";
    public string Book { get; set; } = "";
    public int Chapter { get; set; } = 1;
    public int? Verse { get; set; }                          // the chosen verse
    public double Scroll { get; set; }                       // where the text was scrolled to
    public int TopVerse { get; set; } = -1;                  // the verse at the top edge there (0: above the first, -1: not known), and how far into it
    public double TopPixels { get; set; }
    public double TopShare { get; set; }
    /// <summary>The places visited in this tab (kept while the program runs; the window knows what is in it).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public object? Trail { get; set; }
    public List<ParallelPresetColumn> Columns { get; set; } = [];   // the parallel columns, with a passage of their own where they had one
    public bool SideOpen { get; set; } = true;
    public int SideTab { get; set; }
    public double SideWidth { get; set; } = 500;
    public bool XrefInText { get; set; }
    public bool ThreadGraph { get; set; }

    /// <summary>A tab of its own with the same look.</summary>
    public ReadTabState Copy()
    {
        var c = (ReadTabState)MemberwiseClone();
        c.Columns = Columns.Select(x => new ParallelPresetColumn { TranslationId = x.TranslationId, Book = x.Book, Chapter = x.Chapter }).ToList();
        return c;
    }
}

public sealed class TranslationAlias
{
    public string Name { get; set; } = "";
    public string Short { get; set; } = "";
}

/// <summary>A friend for studying together: their lasting id, name, the address and port last used, the shared secret that proves them, and whether their request is accepted at once.</summary>
public sealed class CollabFriend
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public int Port { get; set; }
    public string Token { get; set; } = "";
    public bool AutoAccept { get; set; }
}
