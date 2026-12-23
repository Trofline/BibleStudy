// The page's own texts. English is the main language of the project; a text missing in German falls back to it.
const T = {
  en: {
    title: "BibleStudy in the browser", loading: "Loading …", skip: "Skip to the text",
    search: "Passage or words, e.g. John 3:16", searchBtn: "Search", open: "Choose book and chapter", tr: "Choose translation", compare: "Compare with a second translation",
    mine: "My notes", settings: "Settings", close: "Close", back: "Back to reading", prev: "Previous chapter", next: "Next chapter", chapter: "Chapter {0}",
    law: "Law", history: "History", poetry: "Poetry", major: "Major prophets", minor: "Minor prophets", gospels: "Gospels", acts: "Acts", paul: "Letters of Paul", general: "General letters", revelation: "Revelation", other: "More books",
    trFind: "Language or translation", trNone: "No translation found.", recent: "Recently used", noCompare: "No second translation", trCount: "1 translation|{0} translations", partial: "1 book|{0} books",
    offline: "No connection right now. Chapters you have read before still open.", retry: "Try again", noChapter: "This translation does not have this chapter.", noHere: "– not in this translation –",
    verse: "Verse {0}", original: "Original", refs: "References", names: "People & places", note: "Note",
    highlight: "Highlight", yellow: "Yellow", green: "Green", blue: "Blue", pink: "Pink", purple: "Purple", noColor: "Remove highlight",
    mark: "Bookmark", marked: "Remove bookmark", copy: "Copy", link: "Copy link", copied: "Copied", copyFail: "Copying was not allowed by the browser.", more: "Add next verse",
    noOriginal: "No original text for this verse.", noRefs: "No cross-references for this verse.", noNames: "No people or places listed in this chapter.", inVerse: "In this verse", inChapter: "In the chapter",
    noteHint: "Write a note on this verse …", noteSaved: "Saved in this browser", notSaved: "This browser does not allow saving (private window or storage full). Your note will be lost when you close the page.",
    dict: "Dictionary", showMore: "Show more", footnote: "Footnote", listen: "Listen", mentions: "Mentioned in 1 verse|Mentioned in {0} verses",
    results: "1 verse|{0} verses", noResults: "Nothing found. The beginning of a word is enough, and quotation marks search for a phrase.", searchTitle: "Search: {0}", searchIn: "in {0}", needText: "To search, this translation is loaded once as a whole and kept in your browser. That is a few MB, and afterwards it also works offline.",
    needBtn: "Load and search", got: "{0} MB loaded …", preparing: "Preparing the text …", everywhere: "Whole Bible", ot: "Old Testament", nt: "New Testament", notKept: "The text could not be kept in this browser, so it has to be loaded again next time.", searchHelp: "All words must occur · \"a phrase\" · -without this word",
    mineTitle: "My notes", mineEmpty: "Nothing here yet. Tap a verse to highlight it, bookmark it or write a note.", all: "All", notes: "Notes", highlights: "Highlights", bookmarks: "Bookmarks",
    mineWhere: "Everything here is stored only in this browser. Clearing the browser data deletes it, and Safari may delete it after a week without a visit. Save a backup now and then.",
    save: "Save backup", load: "Load backup", toApp: "Notes for the app", toAppHint: "A ZIP of Markdown files. Unpack it, then in the program choose Settings → My data → Read a Markdown folder. Highlights and bookmarks do not come along.", noNotes: "There are no notes yet.",
    restored: "1 verse taken over.|{0} verses taken over.", badFile: "This is not a backup of the browser version.", forget: "Delete everything", forgetAsk: "Really delete all notes, highlights and bookmarks in this browser? This cannot be undone.", forgetYes: "Yes, delete everything", cancel: "Cancel",
    uiLang: "Language of this page", theme: "Appearance", auto: "Automatic", light: "Light", dark: "Dark", size: "Text size", wordStudy: "Tapping a word opens its original word", jesus: "Words of Jesus in red",
    stored: "Loaded for searching", remove: "Remove", nothingStored: "Nothing yet.",
    limits: "What only the app can do", limitsText: "This is the small version for the browser. The app also has: vaults with documents and folders, word study across the whole Bible, morphology and syntax search, graphs, map, timeline and family tree, sermon editor, reading plans, studying together, syncing between devices, AI, plugins and importing your own Bibles.",
    getApp: "Get the app", about: "Sources", aboutText: "Texts, original words and cross-references come straight from the Free Use Bible API (bible.helloao.org) when you open them. Cross-references: OpenBible.info, CC BY 4.0. Original text: Berean Standard Bible Interlinear, public domain. People and places: Theographic Bible Metadata, CC BY-SA 4.0, with Easton's Bible Dictionary (1897). Dictionary: STEPBible (Tyndale House Cambridge), CC BY 4.0; Greek with Abbott-Smith (1922).",
    privacy: "Privacy", website: "Project page", licence: "Licence and source", publicDomain: "Public domain",
    intro: "This is BibleStudy for the browser: read, compare, search and take notes without installing anything. Tap a verse to begin.", introOk: "Got it", helloFail: "The list of translations could not be loaded.",
  },
  de: {
    title: "BibleStudy im Browser", loading: "Lädt …", skip: "Zum Text springen",
    search: "Stelle oder Wörter, z. B. Joh 3,16", searchBtn: "Suchen", open: "Buch und Kapitel wählen", tr: "Übersetzung wählen", compare: "Mit zweiter Übersetzung vergleichen",
    mine: "Meine Notizen", settings: "Einstellungen", close: "Schließen", back: "Zurück zum Lesen", prev: "Voriges Kapitel", next: "Nächstes Kapitel", chapter: "Kapitel {0}",
    law: "Mosebücher", history: "Geschichtsbücher", poetry: "Lehrbücher", major: "Große Propheten", minor: "Kleine Propheten", gospels: "Evangelien", acts: "Apostelgeschichte", paul: "Briefe des Paulus", general: "Weitere Briefe", revelation: "Offenbarung", other: "Weitere Bücher",
    trFind: "Sprache oder Übersetzung", trNone: "Keine Übersetzung gefunden.", recent: "Zuletzt benutzt", noCompare: "Keine zweite Übersetzung", trCount: "1 Übersetzung|{0} Übersetzungen", partial: "1 Buch|{0} Bücher",
    offline: "Gerade keine Verbindung. Kapitel, die du schon gelesen hast, gehen trotzdem auf.", retry: "Noch einmal versuchen", noChapter: "Diese Übersetzung hat dieses Kapitel nicht.", noHere: "– nicht in dieser Übersetzung –",
    verse: "Vers {0}", original: "Grundtext", refs: "Querverweise", names: "Personen & Orte", note: "Notiz",
    highlight: "Markieren", yellow: "Gelb", green: "Grün", blue: "Blau", pink: "Rosa", purple: "Lila", noColor: "Markierung entfernen",
    mark: "Lesezeichen", marked: "Lesezeichen entfernen", copy: "Kopieren", link: "Link kopieren", copied: "Kopiert", copyFail: "Der Browser hat das Kopieren nicht erlaubt.", more: "Nächsten Vers dazu",
    noOriginal: "Zu diesem Vers gibt es keinen Grundtext.", noRefs: "Zu diesem Vers gibt es keine Querverweise.", noNames: "In diesem Kapitel sind keine Personen oder Orte verzeichnet.", inVerse: "In diesem Vers", inChapter: "Im Kapitel",
    noteHint: "Notiz zu diesem Vers schreiben …", noteSaved: "In diesem Browser gespeichert", notSaved: "Dieser Browser erlaubt kein Speichern (privates Fenster oder Speicher voll). Deine Notiz geht verloren, wenn du die Seite schließt.",
    dict: "Wörterbuch", showMore: "Mehr anzeigen", footnote: "Fußnote", listen: "Anhören", mentions: "In 1 Vers erwähnt|In {0} Versen erwähnt",
    results: "1 Vers|{0} Verse", noResults: "Nichts gefunden. Der Anfang eines Wortes genügt, und Anführungszeichen suchen eine Wortfolge.", searchTitle: "Suche: {0}", searchIn: "in {0}", needText: "Zum Suchen wird diese Übersetzung einmal ganz geladen und in deinem Browser behalten. Das sind ein paar MB, danach geht es auch ohne Internet.",
    needBtn: "Laden und suchen", got: "{0} MB geladen …", preparing: "Text wird vorbereitet …", everywhere: "Ganze Bibel", ot: "Altes Testament", nt: "Neues Testament", notKept: "Der Text konnte in diesem Browser nicht behalten werden und muss beim nächsten Mal neu geladen werden.", searchHelp: "Alle Wörter müssen vorkommen · \"Wortfolge\" · -ohne dieses Wort",
    mineTitle: "Meine Notizen", mineEmpty: "Hier ist noch nichts. Tippe einen Vers an, um ihn zu markieren, zu merken oder eine Notiz zu schreiben.", all: "Alle", notes: "Notizen", highlights: "Markierungen", bookmarks: "Lesezeichen",
    mineWhere: "Alles hier liegt nur in diesem Browser. Wer die Browserdaten löscht, löscht es mit, und Safari kann es nach einer Woche ohne Besuch löschen. Speichere ab und zu eine Sicherung.",
    save: "Sicherung speichern", load: "Sicherung laden", toApp: "Notizen für die App", toAppHint: "Ein ZIP mit Markdown-Dateien. Entpacken, dann im Programm Einstellungen → Meine Daten → Markdown-Ordner einlesen wählen. Markierungen und Lesezeichen kommen nicht mit.", noNotes: "Es gibt noch keine Notizen.",
    restored: "1 Vers übernommen.|{0} Verse übernommen.", badFile: "Das ist keine Sicherung der Browser-Version.", forget: "Alles löschen", forgetAsk: "Wirklich alle Notizen, Markierungen und Lesezeichen in diesem Browser löschen? Das lässt sich nicht rückgängig machen.", forgetYes: "Ja, alles löschen", cancel: "Abbrechen",
    uiLang: "Sprache dieser Seite", theme: "Aussehen", auto: "Automatisch", light: "Hell", dark: "Dunkel", size: "Textgröße", wordStudy: "Tippen auf ein Wort öffnet das Grundtextwort", jesus: "Worte Jesu in Rot",
    stored: "Zum Suchen geladen", remove: "Entfernen", nothingStored: "Noch nichts.",
    limits: "Was nur die App kann", limitsText: "Das hier ist die kleine Version für den Browser. Die App hat außerdem: Vaults mit Dokumenten und Ordnern, Wortstudie über die ganze Bibel, Suche nach Formen und Satzbau, Graphen, Karte, Zeitleiste und Stammbaum, Predigt-Editor, Lesepläne, Zusammen studieren, Abgleich zwischen Geräten, KI, Plugins und den Import eigener Bibeln.",
    getApp: "App holen", about: "Quellen", aboutText: "Texte, Grundtext und Querverweise kommen beim Öffnen direkt von der Free Use Bible API (bible.helloao.org). Querverweise: OpenBible.info, CC BY 4.0. Grundtext: Berean Standard Bible Interlinear, gemeinfrei. Personen und Orte: Theographic Bible Metadata, CC BY-SA 4.0, mit Easton's Bible Dictionary (1897). Wörterbuch: STEPBible (Tyndale House Cambridge), CC BY 4.0; Griechisch mit Abbott-Smith (1922).",
    privacy: "Datenschutz", website: "Projektseite", licence: "Lizenz und Quelle", publicDomain: "Gemeinfrei",
    intro: "Das ist BibleStudy für den Browser: lesen, vergleichen, suchen und Notizen machen, ohne etwas zu installieren. Tippe zum Anfangen einen Vers an.", introOk: "Alles klar", helloFail: "Die Liste der Übersetzungen konnte nicht geladen werden.",
  },
};
let now = "en";
export const languages = { en: "English", de: "Deutsch" };
export const use = l => { now = l in T ? l : "en"; };
export const ui = () => now;
/** A text; "one|many" has a form for the number 1. */
const form = (s, n) => (s.includes("|") ? s.split("|")[String(n) === "1" ? 0 : 1] : s);
export const t = (k, ...a) => form(T[now][k] ?? T.en[k] ?? k, a[0]).replace(/\{(\d)\}/g, (_, i) => a[i] ?? "");
export const tables = T;   // for the tests
