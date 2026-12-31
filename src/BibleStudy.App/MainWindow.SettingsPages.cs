using Avalonia.Controls;

namespace BibleStudy.App;

/// <summary>
/// What stands where in the settings: every area with its groups and rows, in the order of the page. A new setting is a control in the holder
/// "SettingsParts" of MainWindow.axaml (or made in code) and one line here; the search, the jumps and the phone take it from here.
/// The page of the vaults is in MainWindow.VaultSettings.cs.
/// </summary>
public partial class MainWindow
{
    const string VaultsArea = "Vaults";

    internal static readonly SettingsArea[] SettingsAreas =
    [
        new(K("Grundlagen"), K("Allgemein"), K("Sprache, Buchnamen, Einfach-Modus"), "M2 12a10 10 0 1 0 20 0a10 10 0 1 0-20 0z M2 12h20 M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z", w => w.GeneralPage()),
        new("Grundlagen", K("Aussehen"), K("Farben, Glas, Bewegung, Programmsymbol"), "M12 22a10 10 0 1 1 10-10c0 2.2-1.8 3-3.5 3H16a2 2 0 0 0-1.5 3.3A1.6 1.6 0 0 1 12 22z M7.5 10.5h.01 M10.5 7.5h.01 M14.5 7.5h.01 M17.5 10.5h.01", w => w.LookPage()),
        new("Grundlagen", K("Landschaften"), K("Bilder hinter dem Text und der Ruhemodus"), "M3 19l6-10 4 6 3-4 5 8z M17 6.5a1.5 1.5 0 1 0 0-.01", w => w.ScenePage()),
        new("Grundlagen", K("Startseite"), K("Was sie zeigt und in welcher Reihenfolge"), "M3 11l9-8 9 8 M5 9.5V20h14V9.5 M10 20v-6h4v6", w => w.HomePage()),

        new(K("Lesen"), K("Text und Schrift"), K("Schrift, Kapitel, Überschriften, Grundtext"), "M4 7V5h16v2 M12 5v14 M9 19h6", w => w.TextPage()),
        new("Lesen", K("Lesen und Markieren"), K("Gelesenes, Farben, Querverweise"), "M9 11l-6 6v3h9l3-3 M22 12l-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4", w => w.MarkingPage()),
        new("Lesen", K("Vorlesen und Klang"), K("Stimme, Geschwindigkeit, Töne"), "M11 5L6 9H2v6h4l5 4z M15.5 8.5a5 5 0 0 1 0 7 M19 5a10 10 0 0 1 0 14", w => w.SoundPage()),
        new("Lesen", K("Bibeln und Übersetzungen"), K("Lieblinge, herunterladen, eigene einlesen"), "M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z", w => w.BiblesPage()),
        new("Lesen", K("Kommentare"), K("Eigene Kommentare zeigen und übersetzen"), "M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z M8 8h8 M8 12h5", w => w.CommentariesPage()),

        new(K("Deine Daten"), K("Vaults"), K("Anlegen, wechseln, importieren, exportieren"), "M4 20h16a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.7-.9l-.8-1.2A2 2 0 0 0 7.9 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2z", w => w.VaultsPage()),
        new("Deine Daten", K("Sicherung"), K("Automatisch sichern und zurückholen"), "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z M9 12l2 2 4-4", w => w.BackupPage()),
        new("Deine Daten", K("Synchronisieren"), K("PC und Handy auf demselben Stand"), "M21 12a9 9 0 0 0-9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5 M3 12a9 9 0 0 0 9 9 9.75 9.75 0 0 0 6.74-2.74L21 16 M16 16h5v5", w => w.SyncPage()),
        new("Deine Daten", K("Verlauf und Datenschutz"), K("Gespeicherte Chats und Suchen"), "M5 11h14v10H5z M8 11V7a4 4 0 0 1 8 0v4", w => w.PrivacyPage()),

        new(K("Programm"), K("Start und Fenster"), K("Start, Infobereich, Layouts"), "M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M2 9h20 M6 6.5h.01 M9 6.5h.01", w => w.WindowsPage(), ComputerOnly: true),
        new("Programm", K("Tastenkürzel"), K("Jede Taste selbst belegen"), "M4 6h16a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2z M6 10h.01 M10 10h.01 M14 10h.01 M18 10h.01 M8 14h8", w => w.KeysPage(), ComputerOnly: true),
        new("Programm", K("KI"), K("Welche KI antwortet und wie"), "M12 3l1.9 5.8L20 11l-6.1 2.2L12 19l-1.9-5.8L4 11l6.1-2.2z M19 3v4 M21 5h-4", w => w.AiPage()),
        new("Programm", K("Plugins"), K("Erweiterungen von anderen Leuten"), "M12 2v4 M9 2v4 M15 2v4 M7 6h10v5a5 5 0 0 1-10 0z M12 16v6", w => w.PluginsPage(), ComputerOnly: true),
        new("Programm", K("Updates"), K("Version und was neu ist"), "M21 12a9 9 0 1 1-3-6.7L21 8 M21 3v5h-5", w => w.UpdatesPage()),
        new("Programm", K("Hilfe und Feedback"), K("Handbuch, Rundgänge, Fehler melden"), "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3 M12 17h.01", w => w.HelpPage()),
        new("Programm", K("Quellen und Lizenzen"), K("Woher die Texte und Daten stammen"), "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M12 16v-5 M12 8h.01", w => w.SourcesPage()),
    ];

    SetGroup[] GeneralPage() =>
    [
        Group(L("Sprache"), null,
            Pick(UiLanguageBox, L("Sprache des Programms")),
            Info(LanguageNote),
            Pick(BookNamesBox, L("Namen der Bibelbücher")),
            Fold(L("Eigene Sprache hinzufügen"), L("Deine Sprache fehlt? Speichere die Vorlage mit der Anweisung, lass sie von einer KI übersetzen und importiere das Ergebnis. Fehlende Texte bleiben Deutsch."),
                Buttons(LangTemplateBtn, LangImportBtn, LangMissingBtn), Info(LangProgressText), Info(LangImportInfo))),
        Group(L("Umfang"), null,
            Switch(EasyModeCheck, L("Einfach-Modus"), L("Für den Einstieg: Bibel lesen, Verse markieren und merken, Notizen, Suche, Lesepläne. Alles andere (Grundtext, Graphen, Dokumente, Zusammen studieren, KI …) ist nur ausgeblendet. Deine Daten bleiben, und du kannst jederzeit zurückschalten."))),
    ];

    SetGroup[] LookPage() =>
    [
        Group(L("Farben"), null,
            Pick(ThemeBox, L("Design")),
            Pick(AccentPanel, L("Akzentfarbe")),
            Pick(DarkBackgroundBox, L("Dunkler Hintergrund")),
            Switch(HighContrastCheck, L("Hoher Kontrast"), L("Text, Rahmen und Hinweise kräftiger"))),
        Group(L("Oberfläche"), null,
            Switch(GlassLookCheck, L("Glassy Look"), L("Leisten, Knöpfe und Karten aus flüssigem Glas wie in iOS. Braucht etwas mehr Rechenleistung.")),
            Pick(LogoPanel, L("Programmsymbol"), L("Fenster, Taskleiste, Titelleiste und Startbild"))),
        Group(L("Bewegung"), null,
            Switch(AnimationsCheck, L("Animationen"), L("Seitenleiste, Reiter und Kapitel gleiten sanft ein")),
            Switch(ReducedMotionCheck, L("Reduzierte Bewegung"), L("Alles bewegt sich nur halb so weit, die Animationen bleiben an"), under: AnimationsCheck),
            Pick(CloseAnimBox, L("Schließ-Animation")),
            Switch(FrameMeterCheck, L("Bildrate anzeigen"), L("Zum Prüfen, ob alles flüssig läuft. Braucht mehr Akku und ist beim nächsten Start wieder aus."))),
        Group((string?)null, null,
            Do(ResetSettingsBtn, L("Darstellung zurücksetzen"), L("Schrift, Farben und Bewegung wieder wie am Anfang"), L("Zurücksetzen"))),
    ];

    SetGroup[] ScenePage() =>
    [
        Group(L("Landschaft"), null,
            Switch(SceneCheck, L("Landschaft des Buches zeigen"), L("Hinter dem Kapitelkopf und auf der Startseite")),
            Switch(SceneDaylightCheck, L("Folgt der Uhrzeit"), L("Morgens warm, abends Dämmerung, nachts Sterne"), under: SceneCheck),
            Switch(SceneLifeCheck, L("Lebt"), L("Wolken ziehen, Wasser schimmert, Sterne funkeln"), under: SceneCheck),
            Switch(SceneSeasonsCheck, L("Folgt der Jahreszeit"), L("Frühlingsgrün, Sommergold, Herbstlaub, Schnee"), under: SceneCheck),
            Switch(SceneWeatherCheck, L("Wetter"), L("Ab und zu Regen oder Schnee, passend zur Bibelstelle"), under: SceneCheck)),
        Group(L("Ruhemodus"), null,
            Switch(QuietModeCheck, L("Nach 3 Minuten ohne Eingabe"), L("Die Landschaft mit dem Vers des Tages füllt den Bildschirm. Eine Taste, die Maus oder ein Tippen bringt alles zurück, wie es war."), words: L("Ruhemodus")),
            Do(QuietNowBtn, L("Ruhemodus jetzt ansehen"), null, L("Ansehen"))),
    ];

    SetGroup[] TextPage() =>
    [
        Group(L("Lese-Stimmung"), null, Whole(MoodPanel, false, Entry(MoodPanel, L("Lese-Stimmung"), null))),
        Group(L("Schrift"), null,
            Pick(FontPanel, L("Schriftart"), under: true),
            Whole(FontPreview),
            Slide(FontLabel, FontSlider),
            Slide(LineLabel, LineSlider),
            Slide(WidthLabel, WidthSlider),
            Switch(ReadableTextCheck, L("Leichter lesbare Schrift"), L("Schlicht, mit mehr Buchstabenabstand, z. B. bei Legasthenie")),
            Switch(JustifyCheck)),
        Group(L("Kapitel"), null,
            Pick(VerseNumberBox, L("Versnummern")),
            Switch(HeadingCheck, L("Großes Kapitel-Kopfstück"), L("Sonst steht der Name des Kapitels schlicht über dem Text")),
            Switch(LargeInitialCheck, L("Großer Anfangsbuchstabe"), L("Am Beginn des Kapitels")),
            Switch(PoetryCheck, L("Dichtung in Verszeilen"), L("Psalmen und andere Dichtung")),
            Switch(ReadingLineCheck, L("Lesefortschritt"), L("Zarter Farbton in der Fußzeile zeigt, wie weit du im Kapitel bist"))),
        Group(L("Überschriften"), null,
            Pick(HeadingModeBox, L("Überschriften anzeigen"), L("Eigene Überschriften schreibst du selbst, die der Übersetzung kommen aus dem Import.")),
            Slide(HeadingSizeLabel, HeadingSizeSlider)),
        Group(L("Worte Jesu"), null,
            Switch(JesusRedCheck),
            Switch(JesusFromKjvCheck, L("Fehlende ergänzen"), L("Wo die Übersetzung die Worte Jesu nicht kennzeichnet, aus der KJV geschätzt"), under: JesusRedCheck),
            Pick(JesusColorPanel, L("Farbe der Worte Jesu"))),
        Group(L("Alte Wörter"), null,
            Switch(OldWordsCheck, L("Alte Wörter der King-James-Bibel erklären (Beta, nicht alles geprüft)"), L("Ein gepunkteter Strich zeigt Wörter, die damals etwas anderes hießen. Ein Klick darauf zeigt, was gemeint ist."), words: "KJV King James")),
        Group(L("Grundtext"), null,
            Switch(HebrewVowelsCheck),
            Switch(HebrewAccentsCheck),
            Switch(TranslateMeaningsCheck, L("Wortbedeutungen übersetzen"), L("In deine Sprache, mit deiner KI. Jede Übersetzung wird gespeichert.")),
            Switch(ShowStepCheck, L("STEPBible-Kurzlexikon"), L("Unter den Strong-Einträgen anzeigen"))),
    ];

    SetGroup[] MarkingPage() =>
    [
        Group(L("Gelesen"), null,
            Switch(AutoReadCheck, L("Beim Weiterblättern als gelesen markieren")),
            Switch(ScrollReadCheck, L("Am Ende des Kapitels als gelesen markieren"), L("Sobald du bis zum Schluss gescrollt hast")),
            Switch(ReminderCheck, L("Erinnerung zum Lesen"), AppPlatform.ReminderWhenClosed
                ? L("Einmal am Tag, solange du heute noch kein Kapitel gelesen hast. Auch wenn die App geschlossen ist.")
                : L("Einmal am Tag, solange du heute noch kein Kapitel gelesen hast. BibleStudy muss dafür laufen, minimiert genügt.")),
            Pick(ReminderTimeBox, L("Erinnern ab"), sub: true),
            Do(ReminderAllowBtn, L("Mitteilungen sind ausgeschaltet"), L("Ohne sie kommt die Erinnerung nur, während die App offen ist"), L("Erlauben"))),
        Group(L("Markieren"), null,
            Pick(SelectModeBox, L("Text auswählen")),
            Switch(SelectionPopupCheck, L("Farben gleich über dem Text zeigen"), L("Sobald du Text auswählst")),
            Pick(SelectionColorBox, L("Farbe der Auswahl")),
            Pick(DefaultColorPanel, L("Standard-Markierfarbe")),
            Pick(SubMarkPanel, L("Farbe der Untermarkierung")),
            Switch(ShareMarksCheck, L("Markierungen aus anderen Übersetzungen mitzeigen"), L("Bei gleichen Wörtern oder gleichen Strong-Nummern")),
            Switch(KeywordsCheck, L("Schlüsselwörter im Text zeigen"), L("Mit dem Zeichen und der Farbe, die du ihnen gegeben hast")),
            Switch(AutoTagCheck, L("Buchname als Tag"), L("Jede neue Markierung bekommt ihn beim Speichern")),
            Fold(L("Farbbedeutungen"), L("Gib Farben einen Namen, etwa „Verheißung“ oder „Gebot“. Beim Markieren steht der Name dann neben der Farbe."), Whole(ColorNamesPanel))),
        Group(L("Querverweise"), null,
            Switch(XrefTabCheck, L("In neuem Reiter öffnen"), L("Ein Klick auf einen Querverweis zeigt ihn im Zusammenhang")),
            Do(HiddenXrefsBtn, L("Ausgeblendete Querverweise"), null, L("Ansehen"))),
    ];

    SetGroup[] SoundPage() =>
    [
        Group(L("Vorlesen"), null,
            Slide(SpeakLabel, SpeakSlider),
            Pick(SpeakVoiceBox, L("Stimme")),
            Whole(SpeakVoicePanel),
            Info(SpeakVoiceInfo),
            Switch(LiveReadingCheck, L("Auf dem Sperrbildschirm zeigen"), L("Kapitel und Lesezeit, auch in der Dynamic Island"))),
        GroupUnder(AudioHeading, null,
            Switch(SoundTonesCheck, L("Leise Töne"), L("Beim Abhaken und wenn ein Buch fertig gelesen ist"), words: AudioSearchWords),
            Switch(AmbienceCheck, L("Audio im Hintergrund"), L("Jedes Buch klingt leise nach seinem Ort: Wüstenwind, See, Bach, Feuer oder Regen. Beim Vorlesen und in einem Gespräch schweigt es."), words: AudioSearchWords),
            Slide(SoundVolumeLabel, SoundVolumeSlider, AudioSearchWords),
            Switch(HapticsCheck, L("Kurzes Tippen spüren"), L("Beim Markieren, Merken und Abhaken"))),
    ];

    SetGroup[] BiblesPage() =>
    [
        Group(L("Lieblingsübersetzungen"), L("Tippe auf den Stern bei den Übersetzungen, mit denen du arbeitest. Beim Wechseln der Übersetzung stehen sie ganz oben als Bücher im Regal, auch aus anderen Sprachen; alle anderen findest du dort unter „Alle Übersetzungen“."),
            Whole(_favSettingsPanel!, false, Entry(_favSettingsPanel!, L("Lieblingsübersetzungen"), null))),
        Group(L("Herunterladen"), null,
            Do(DownloadAllBtn, L("Download-Manager"), L("Übersetzungen, Wörterbücher, Grundtext, Querverweise und Stimmen laden oder wieder entfernen"), L("Öffnen")),
            Do(OfflineBtn, L("Diese Übersetzung offline lesen"), L("Lädt die Übersetzung, die du gerade liest, ganz auf dein Gerät"), L("Laden")),
            Info(OfflineInfo),
            Note(L("Es werden nur Texte geladen, die die Quelle zur freien Nutzung anbietet; Lizenz und Namensnennung stehen unten in der Fußzeile. Die Daten liegen lokal und gehören dir."))),
        Group(L("Eigene Übersetzung importieren"), L("Für Bibeltexte, die du besitzt und die nicht frei verfügbar sind."),
            Pick(BibleFileRow(), L("Datei einlesen"), L("Format, Sprache und Buchnamen werden erkannt, und du siehst das Ergebnis, bevor etwas gespeichert wird"), words: "Import"),
            Info(ImportBibleInfo),
            Buttons(ImportAiBtn, ImportCheckBtn),
            Pick(LocalBibleBox, L("Importierte Übersetzungen")),
            Joined(Buttons(RemoveBibleBtn)),
            Do(ReimportBtn, L("Alte Importe aktualisieren"), L("Liest alle Bibeln, die noch nach der alten Art eingelesen sind, auf einmal neu ein, mit den Einstellungen von damals"), L("Aktualisieren")),
            Do(ExportBibleTxtBtn, L("Übersetzung als TXT exportieren"), L("Die Übersetzung, die du gerade liest, mit Strong-Nummern, Fußnoten, Überschriften und Worten Jesu. Der Import liest die Datei genau so wieder ein."), L("Exportieren …")),
            Fold(L("Unterstützte Formate"), null, Note(L("Für Bibeltexte, die du besitzt und die nicht frei verfügbar sind. BibleStudy erkennt Format, Sprache, Zeichensatz und Buchnamen selbst (in fast 1.200 Sprachen), prüft jeden Vers und zeigt dir das Ergebnis, bevor etwas gespeichert wird. Liegt die Bibel in vielen Dateien, wähle sie alle zusammen. Unterstützt: e-Sword, MySword und MyBible, SWORD-Module (Xiphos, BibleTime, AndBible: .zip oder .conf), theWord, BibleQuote, Exporte aus Logos (Word, RTF, PDF), Zefania, OpenSong, OSIS, USX, USFX, USFM, EPUB, Word (.docx), OpenDocument (.odt), RTF, FictionBook (.fb2), PDF, Webseiten (HTML), Markdown, Text, CSV, JSON, ZIP-Dateien damit und die Offline-HTML der CSV-Bibel. Kopiergeschützte Dateien (DRM, z. B. Kindle) werden nicht gelesen, und BibleStudy entfernt keinen Kopierschutz. Der Text bleibt nur auf diesem Rechner. Benutzung auf eigene Gefahr: Du allein bist dafür verantwortlich, dass du eine Datei so nutzen darfst. Das Projekt prüft die Dateien nicht und übernimmt keine Haftung für das, was du damit tust.")))),
    ];

    /// <summary>The language code and the button that chooses the file, in one line.</summary>
    Grid BibleFileRow()
    {
        var row = new Grid { ColumnDefinitions = new("Auto,Auto"), ColumnSpacing = 8, Children = { Out(ImportLangBox), Out(ImportBibleBtn) } };
        Grid.SetColumn(ImportBibleBtn, 1);
        return row;
    }

    SetGroup[] CommentariesPage() =>
    [
        Group((string?)null, null,
            Switch(CommentariesCheck, L("Eigene Kommentare anzeigen"), L("BibleStudy bringt keine mit; du liest eigene Dateien ein")),
            Pick(CommentaryInTextBox, L("Kommentare im Lesetext")),
            Do(CommentaryImportSettingsBtn, L("Eigenen Kommentar einlesen"), L("Aus e-Sword, MySword, MyBible, theWord, SWORD, OSIS, einem E-Book (EPUB) oder einem Dokument. Der Kommentar bleibt auf deinem Gerät."), L("Datei wählen …"))),
        Group(L("Übersetzen"), null,
            Pick(CommentaryTranslateBox, L("Kommentare übersetzen"), L("In die Sprache des Programms. Übersetzt wird nur eine Anmerkung, die du wirklich siehst, und jede nur einmal.")),
            Info(CommentaryTranslateInfo)),
    ];

    SetGroup[] BackupPage()
    {
        var restore = new Button();
        restore.Click += async (_, _) => { RevealSetting(ImportBtn); await ImportAsync(); };
        return
        [
            Group(OperatingSystem.IsBrowser() ? L("Sicherung") : L("Automatische Sicherung"), L("Alle Vaults, Einstellungen und eigenen Übersetzungen in einer ZIP."),
                Pick(BackupScheduleBox, L("Automatisch sichern")),
                Info(AutoBackupInfo),
                Do(BackupNowBtn, L("Jetzt sichern"), null, L("Sichern"))),
            Group(L("Wiederherstellen"), null,
                Do(restore, L("Aus einer Sicherung zurückholen"), L("Du siehst vorher, was darin ist. Was du jetzt hast, bleibt erhalten."), L("Datei wählen …"))),
            Group(L("Sicherungsordner"), null,
                Info(BackupFolderText),
                Buttons(BackupFolderBtn, BackupSyncBtn),
                Note(L("Zwischen mehreren Geräten: Lege die Sicherungen in einen Syncthing-Ordner. Synchronisiere nie den laufenden Datenordner selbst, das kann Dateien beschädigen."), BackupSyncBtn),
                Do(BackupCleanupBtn, L("Sicherungen aufräumen"), null, L("Ansehen"))),
        ];
    }

    SetGroup[] SyncPage() =>
    [
        Group(L("Deine Geräte"), L("Synchronisiert deine Vaults zwischen deinen eigenen Geräten (PC und Handy), ohne Konto: Geräte im selben WLAN finden sich von selbst, und eine Änderung ist nach wenigen Sekunden auf dem anderen. Unterwegs geht es verschlüsselt über den BibleStudy-Server (siehe unten). Wer etwas geändert hat, gewinnt; haben beide denselben Eintrag geändert, bleibt beides erhalten."),
            Info(SyncStatus),
            Whole(SyncSteps),
            Whole(SyncPairPanel, false, Entry(SyncShowBtn, L("QR-Code und Kopplungscode zeigen"), null)),
            Buttons(SyncSetupBtn, SyncNowBtn, SyncOffBtn),
            Field(SyncNameBox, L("Name dieses Geräts"), null)),
        Group(L("Mit einem anderen Gerät koppeln"), null,
            Field(SyncCodeBox, L("Code von einem anderen Gerät"), L("Hier geht auch ein Wiederherstellungscode (32 Zeichen): Dann kommen deine Daten vom Server zurück."), SyncJoinBtn)),
        Group(L("Was synchronisiert wird"), null,
            Switch(SyncAutoCheck, L("Automatisch im selben Netzwerk")),
            Switch(SyncNetCheck, L("Auch über das Internet"), L("Wenn die Geräte sich nicht im WLAN finden")),
            Fold(L("Was dabei auf dem Server liegt"), null, Info(SyncNetInfo)),
            Switch(SyncBiblesCheck, L("Importierte Übersetzungen und Kommentare"), L("Kommen ganz auf deine anderen Geräte, wenn sie dort fehlen. Eine neu eingelesene Bibel ersetzt dort die alte Fassung mit demselben Namen.")),
            Switch(SyncMaterialsCheck, L("Dateien der Materialien"), L("PDFs, Word-Dateien und Bilder aus deinem Materialien-Ordner. Nur im selben WLAN, bis 50 MB je Datei; gilt für alle deine Geräte. Ein großer Ordner braucht auch auf dem Handy Platz.")),
            Switch(SyncWaitCheck, L("Beim Schließen auf das Handy warten"), L("Wenn es den neuesten Stand noch nicht hat. „Jetzt schließen“ beendet das Programm trotzdem sofort."))),
        Group(L("Wiederherstellung"), null, Whole(RecoveryPanel, false, Entry(RecoveryNewBtn, L("Wiederherstellungscode erzeugen"), null), Entry(RekeyBtn, L("Gerät verloren: neuen Kopplungscode erzeugen"), null), Entry(DropServerBtn, L("Meine Daten vom Server löschen"), null))),
        Group(L("Über einen Cloud-Ordner"), L("Die Geräte müssen dafür nicht gleichzeitig an sein."),
            Info(CloudFolderText),
            Buttons(CloudChooseBtn, CloudRemoveBtn),
            Fold(L("So geht es"), null, Note(L("Wähle auf allen Geräten denselben Ordner, den Google Drive, OneDrive, iCloud Drive oder Dropbox synchronisiert (am PC den Ordner der jeweiligen App, am Handy in der Dateien-App). Jedes Gerät legt dort eine Kopie seiner Vaults ab und übernimmt die der anderen, sobald es offen ist. Zusammengeführt wird wie im WLAN: Es geht nichts verloren. Die Kopien liegen unverschlüsselt in deinem Cloud-Speicher.")))),
        Group(L("Gut zu wissen"), null,
            Note(L("Gelöschtes kommt auch auf dem anderen Gerät in den Papierkorb; ein neues oder leeres Gerät löscht nie etwas. Im selben WLAN geht es direkt von Gerät zu Gerät, sonst über das Internet (wenn eingeschaltet) oder den Cloud-Ordner. Die Windows-Firewall fragt beim ersten Mal nach: nur „Private Netzwerke“ erlauben."))),
    ];

    SetGroup[] PrivacyPage() =>
    [
        Group(L("Zusammen studieren"), null, ChatRows()),
        Group(L("Suche"), null, Do(ClearHistoryBtn, L("Suchverlauf löschen"), L("Die zuletzt gesuchten Wörter und Stellen auf diesem Gerät"), L("Löschen"))),
    ];

    SetGroup[] WindowsPage() =>
    [
        Group(L("Beim Start"), null,
            Switch(StartWithWindowsCheck),
            Pick(StartModeBox, L("Fenster beim Start")),
            Switch(RememberWindowCheck),
            Switch(RestoreWindowsCheck, L("Geöffnete Fenster wiederherstellen"), L("Dokumente, Bücher und andere eigene Fenster")),
            OperatingSystem.IsLinux() ? Do(StartMenuBtn, L("Programmmenü"), null, L("Eintragen")) : Do(StartMenuBtn, L("Windows-Suche"), null, L("Im Startmenü eintragen")),
            Info(StartMenuInfo)),
        Group(L("Taskleiste und Uhr"), null,
            Switch(TrayCheck, L("Symbol im Infobereich"), L("Unten rechts neben der Uhr von Windows")),
            Switch(CloseToTrayCheck, L("Beim Schließen in den Infobereich"), L("Das Programm läuft weiter. Beenden über einen Rechtsklick auf das Symbol."), under: TrayCheck),
            Switch(TaskbarRevealCheck, L("Ausgeblendete Taskleiste zeigen"), L("Ist das Fenster maximiert, holt die Maus am Bildschirmrand sie hervor")),
            Switch(ShowClockCheck, L("Uhr unten rechts"), L("Ein Klick darauf stellt einen Timer"))),
        Group(L("Layouts"), L("Jeden Bereich der Seitenleiste kannst du in ein eigenes Fenster auslagern (Knopf ⧉ neben den Reitern oder Strg+Umschalt+O) und frei verschieben, auch auf einen zweiten Monitor. Die Anordnung speicherst du als Layout und lädst sie jederzeit wieder."),
            Do(PopOutDocsBtn, L("Dokumente in einem eigenen Fenster"), null, L("Öffnen")),
            Pick(LayoutBox, L("Gespeichertes Layout")),
            Joined(Buttons(LayoutLoadBtn, LayoutDeleteBtn)),
            Field(LayoutNameBox, L("Diese Anordnung speichern"), null, LayoutSaveBtn),
            Info(LayoutInfo)),
    ];

    SetGroup[] KeysPage() =>
    [
        Group((string?)null, L("Klicke auf eine Kombination und drücke die neue Taste. Entf löscht eine Belegung, Esc bricht ab."),
            Switch(HotkeyCheck, L("Tastenkürzel für ganz Windows"), L("Holt BibleStudy von überall nach vorn, auch aus dem Infobereich. Die Kombination steht in der Liste.")),
            Whole(KeysPanel),
            Do(ResetKeysBtn, L("Alle auf Standard zurücksetzen"), null, L("Zurücksetzen"))),
    ];

    SetGroup[] AiPage()
    {
        var instruction = Group(L("Anweisung für die KI"), L("Wird jedem Gespräch vorangestellt. Der Standardtext ist ein Ausgangspunkt mit klarem Standpunkt (die Bibel allein ist Maßstab). Ändere oder leere ihn nach Belieben, oder wähle „Neutral“."),
            Whole(AiContextBox, false, Entry(AiContextBox, L("Anweisung für die KI"), null)),
            Joined(Buttons(AiContextResetBtn, AiContextNeutralBtn)));
        var key = Group(L("Eigener API-Schlüssel"), null, Whole(AiApiPanel, false, Entry(AiApiKeyBox, L("Eigener API-Schlüssel"), null)));
        // the AI built into a phone; on a computer its lines stay hidden
        var phone = Group(L("KI dieses Handys"), null,
            Info(AiDeviceInfo),
            Buttons(AiDeviceLoadBtn),
            Pick(AiDeviceFirstBox, L("Wer zuerst antwortet"), under: true));
        // a phone has no AI programs, no Ollama and no MCP server: who answers comes first, then the instruction
        if (AppPlatform.IsMobile) return [phone, key, instruction];
        return
        [
            phone,
            Group(L("Wer antwortet"), null,
                Pick(AiEngineBox, L("KI-Motor"), under: true),
                Info(AiCliInfo),
                Field(AiModelBox, L("Modell"), null),
                Fold(L("So läuft die KI"), null, Whole(AiCliIntro))),
            key,
            Group(L("Ollama (lokale KI)"), null,
                Field(OllamaModelBox, L("Ollama-Modell"), null, OllamaCheckBtn),
                Info(OllamaInfo),
                Switch(OllamaAutoStartCheck, L("Ollama bei Bedarf selbst starten"), L("Im Hintergrund, und mit dem Programm wieder beenden")),
                Switch(OllamaTranslateCheck, L("Wortbedeutungen mit Ollama übersetzen"), L("Ganz ohne Internet und ohne Claude Code. Das Modell lädst du einmal im Download-Manager.")),
                Pick(OllamaSizeBox, L("Modell zum Übersetzen"), under: true),
                Info(OllamaTranslateInfo)),
            instruction,
            Group(L("Für andere Programme"), null,
                Fold(L("MCP-Server für andere Programme (Claude Code, Gemini CLI, Codex)"), L("Einmal im Terminal eingeben, dann kann das Programm BibleStudy auch außerhalb des KI-Fensters bedienen, solange BibleStudy läuft."),
                    Whole(McpCommandBox), Buttons(McpCopyBtn)),
                Fold(L("Programmierschnittstelle (API) für eigene Programme"), null, Info(ApiInfo), Buttons(ApiTokenCopyBtn, ApiDocsBtn))),
        ];
    }

    SetGroup[] PluginsPage() =>
    [
        Group((string?)null, L("Plugins sind kleine Programme von anderen Leuten, die das Programm erweitern: zusätzliche Übersetzungen, eigene Befehle im Suchfeld (Strg+K), Auswertungen und mehr. Sie können mit dem Programm zusammenarbeiten, auch deine Daten darin lesen und ändern. Ein Plugin läuft mit deinen Rechten auf deinem Computer: Erlaube nur Plugins, denen du vertraust. Das Projekt prüft keine Plugins und keine Inhalte und übernimmt dafür keine Verantwortung; auch die Frage, ob ein Plugin einen Text so abrufen und anzeigen darf, liegt bei dessen Autor und bei dir. Texte von Plugin-Übersetzungen werden nicht gespeichert und nie an andere gesendet."),
            Info(PluginsInfo),
            Whole(PluginsList, bare: true),
            Buttons(PluginsFolderBtn, PluginsReloadBtn, PluginsHelpBtn)),
    ];

    SetGroup[] UpdatesPage() =>
    [
        Group(L("Version"), null,
            Info(VersionText),
            Info(UpdateStatus),
            Buttons(CheckUpdateBtn, PatchNotesBtn),
            Joined(Buttons(InstallUpdateFileBtn, PickVersionBtn))),
        Group(L("Automatisch"), null,
            Switch(AutoUpdateCheck, L("Bei jedem Start nach Updates suchen"), L("Eine Anfrage an GitHub, es werden keine Daten gesendet")),
            Switch(AutoInstallCheck, L("Updates selbst installieren"), L("Nur direkt beim Start, bevor du etwas tun kannst, nie mitten in der Arbeit"), under: AutoUpdateCheck),
            Switch(BetaUpdatesCheck, L("Beta-Versionen erhalten"), L("Jede Verbesserung, sobald sie fertig ist. Beta-Versionen sind weniger getestet und können Fehler haben.")),
            Switch(SigningWarnCheck, L("Warnen, bevor die App abläuft"), L("Nur nötig, wenn der Kurzbefehl sie nicht automatisch neu signiert"))),
        Group(L("Mitteilungen"), null,
            Switch(PatchNotesAutoCheck, L("Nach einem Update zeigen, was neu ist")),
            Switch(BroadcastsCheck, L("Nachrichten von BibleStudy zeigen"), L("Jede einmal. Dafür wird eine Datei von GitHub gelesen, es werden keine Daten gesendet.")),
            Do(MessagesBtn, L("Mitteilungen und Vorschläge"), null, L("Ansehen"))),
        Group(L("Programm"), null, Buttons(RestartBtn, GitHubBtn, RemoveAppBtn)),
    ];

    SetGroup[] HelpPage() =>
    [
        Group(L("Hilfe"), L("Rundgänge, das Quiz und Erklärungen zu jeder Funktion findest du im Hilfe-Bereich."),
            Buttons(SettingsHelpBtn, SettingsHandbookBtn, SettingsDeepTourBtn, SettingsQuizBtn),
            Switch(TabToursCheck, L("Reiter-Rundgänge"), L("Jeder Reiter erklärt sich beim ersten Öffnen kurz")),
            Do(TabToursResetBtn, L("Reiter-Rundgänge zurücksetzen"), null, L("Zurücksetzen"))),
        Group(L("Feedback"), L("Fehler, Ideen und Rückmeldungen gehen als öffentliches Ticket an das Projekt auf GitHub, ein Konto brauchst du dafür nicht. Unter „Mein Feedback“ siehst du, wie es darum steht, und meine Antworten. Mitgeschickt werden nur Version und System, deine Daten nie."),
            Buttons(BugBtn, IdeaBtn, FeedbackBtn),
            Joined(Buttons(MyFeedbackBtn, IdeasListBtn)),
            Do(ErrorLogBtn, L("Letzter Fehler"), null, L("Ansehen"))),
        Group(L("Fehlerberichte"), null,
            Switch(ErrorReportsCheck, L("Fehler automatisch melden"), L("Gesendet werden nur die Art des Fehlers, die Stelle im Programm, die zuletzt benutzten Knöpfe, Version und System. Nie deine Notizen, Texte, Suchbegriffe, Dateinamen oder dein Name. Die Berichte sind nicht öffentlich.")),
            Joined(Buttons(ErrorReportsBtn))),
    ];

    SetGroup[] SourcesPage() =>
    [
        Group((string?)null, L("Woher jede Information im Programm stammt und was du damit tun darfst. Nichts davon ist im Programm eingebaut: Es wird erst geladen, wenn du es brauchst, und liegt dann im Zwischenspeicher auf deinem Computer."),
            Buttons(LicensesBtn, SourcesNoticeBtn),
            Joined(Buttons(SourcesCopyBtn, SourcesCacheBtn)),
            Info(SourcesNote)),
        Group(L("Alle Quellen"), null, Whole(SourcesList, bare: true)),
    ];
}
