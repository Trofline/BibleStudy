using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// The symbols of the menus: the same thing has the same symbol in every menu, and what deletes is red. A menu entry finds its symbol by its text,
/// so an entry added anywhere with a text of this list gets it without another word; one that brings its own symbol keeps it.
/// The texts are the German keys of the language files (a UI test checks that each is still one).
/// </summary>
static class MenuSymbols
{
    const string Trash = "M3 6h18 M8 6V4h8v2 M19 6l-1 14H6L5 6 M10 11v6 M14 11v6";
    const string Cut = "M6 9a3 3 0 1 0 0-6a3 3 0 0 0 0 6z M6 21a3 3 0 1 0 0-6a3 3 0 0 0 0 6z M20 4L8.1 15.9 M14.5 14.5L20 20 M8.1 8.1L12 12";
    const string Paste = "M8 4H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V6a2 2 0 0 0-2-2h-2 M8 2h8v4H8z";
    const string Rename = "M12 20h9 M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z";
    const string NewFolder = "M2 7a2 2 0 0 1 2-2h5l2 2h9a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2z M12 10.5v6 M9 13.5h6";
    const string Into = "M2 7a2 2 0 0 1 2-2h5l2 2h9a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2z M8 13.5h7 M12.5 11l2.5 2.5-2.5 2.5";
    const string Import = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5 M12 15V3";
    const string Export = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M17 8l-5-5-5 5 M12 3v12";
    const string Print = "M6 9V2h12v7 M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2 M6 14h12v8H6z";
    const string Back = "M3 7v6h6 M21 17a9 9 0 0 0-15-6.7L3 13";
    const string Tag = "M12 2H4a2 2 0 0 0-2 2v8l10 10 10-10z M7 7h.01";
    const string Palette = "M12 22a10 10 0 1 1 10-10c0 2.8-2.2 4-4 4h-2a2 2 0 0 0-1.5 3.3A1.6 1.6 0 0 1 12 22z M7.5 10.5h.01 M10.5 6.5h.01 M15.5 7.5h.01";
    const string Window = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M3 9h18";
    const string Columns = "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M12 3v18";
    const string Hide = "M9.9 4.2A10 10 0 0 1 12 4c7 0 10 8 10 8a18 18 0 0 1-2.2 3.2 M6.6 6.6A18 18 0 0 0 2 12s3 8 10 8a9.7 9.7 0 0 0 5.4-1.6 M2 2l20 20";
    const string Split = "M16 3h5v5 M8 3H3v5 M12 22v-8.3a4 4 0 0 0-1.2-2.9L3 3 M15 9l6-6";
    const string Unfold = "M7 15l5 5 5-5 M7 9l5-5 5 5";
    const string Fold = "M7 20l5-5 5 5 M7 4l5 5 5-5";
    const string Book = MainWindow.IcoBook, Doc = MainWindow.IcoDoc, Folder = MainWindow.IcoFolder, Path = MainWindow.IcoPath, Note = MainWindow.IcoNote, Plus = MainWindow.IcoPlus;

    /// <summary>Text (key), symbol, and whether it takes something away.</summary>
    internal static readonly (string Text, string Icon, bool Danger)[] All =
    [
        // open, go there
        ("Öffnen", MainWindow.IcoEnter, false), ("Zur Stelle springen", MainWindow.IcoEnter, false), ("Dokument öffnen", MainWindow.IcoEnter, false),
        ("Im Lesefenster dorthin gehen", MainWindow.IcoEnter, false), ("Im Zusammenhang in neuem Reiter öffnen", Book, false), ("Bibelstelle öffnen", Book, false),
        ("In eigenem Fenster", Window, false), ("Geteilte Ansicht: neben dem Bibeltext zeigen", Columns, false), ("In einem neuen Bereich daneben zeigen", Columns, false),
        ("Aus der geteilten Ansicht nehmen", Columns, false), ("Schließen", MainWindow.IcoClose, false), ("Lese-Reiter verdoppeln", MainWindow.IcoCopy, false),
        ("Lesen – neuer Lese-Reiter", Book, false), ("Quick Editor", MainWindow.IcoGrid, false), ("Anderen Bildschirm wählen …", Window, false),
        ("Auf dem Beamer zeigen", MainWindow.IcoEye, false), ("Bibelstelle auf dem Beamer zeigen", MainWindow.IcoEye, false), ("Absatz auf dem Beamer zeigen", MainWindow.IcoEye, false),
        // change
        ("Umbenennen …", Rename, false), ("Umbenennen (F2)", Rename, false), ("Bearbeiten", Rename, false), ("Überschrift bearbeiten", Rename, false),
        ("Ausschneiden (Strg+X)", Cut, false), ("Hier einfügen (Strg+V)", Paste, false), ("Kopieren", MainWindow.IcoCopy, false), ("Duplizieren", MainWindow.IcoCopy, false),
        ("Verschieben", Into, false), ("Verschieben nach", Into, false), ("Verschieben nach …", Into, false), ("In Ordner verschieben", Into, false), ("In anderen Vault", MainWindow.IcoVault, false),
        ("Neuer Ordner …", NewFolder, false), ("Neuer Unterordner …", NewFolder, false), ("Neuer Ordner hier …", NewFolder, false), ("Neue Markierungen in Ordner …", Into, false),
        ("Kategorie", Palette, false), ("Angezeigte Farben", Palette, false), ("Tags", Tag, false), ("Tag entfernen", Tag, false),
        ("Zu einer Markierung zusammenfassen", MainWindow.IcoMerge, false), ("In einzelne Verse trennen", Split, false),
        ("Rückgängig: {0} (Strg+Z)", Back, false), ("Alle wiederherstellen", Back, false), ("Wiederherstellen", Back, false), ("{0} Einträge wiederherstellen", Back, false),
        ("Ursprünglichen Namen wiederherstellen", Back, false), ("Lesefortschritt dieses Abschnitts zurücksetzen", Back, false),
        ("Alle aufklappen", Unfold, false), ("Alle zuklappen", Fold, false),
        ("Diesen Querverweis dauerhaft ausblenden", Hide, false),
        ("Alle {0} Kapitel als gelesen markieren", "M20 6L9 17l-5-5", false),
        // reading paths
        ("Lesepfad", Path, false), ("Lesepfade bearbeiten …", Rename, false), ("Lesepfade importieren …", Import, false),
        ("Neuer Lesepfad ab hier …", Plus, false), ("Neuer Lesepfad aus diesem Ordner …", Path, false), ("Neuer Lesepfad aus der Auswahl …", Path, false),
        ("＋ An „{0}“ anhängen (Schritt {1})", Path, false),
        // documents, notes, sharing
        ("Leeres Dokument", Doc, false), ("Aus Studienvorlage", MainWindow.IcoSchool, false), ("Datei verknüpfen …", MainWindow.IcoLink, false), ("Aus dem angeklickten Vers", Book, false),
        ("Markieren mit Notiz …", Note, false), ("Markierten Text als Notiz speichern", Note, false), ("Diese Antwort (mit der Frage) als Notiz speichern", Note, false), ("Ganzes Gespräch als Notiz speichern", MainWindow.IcoChat, false),
        ("Exportieren", Export, false), ("Als Markdown speichern …", Doc, false), ("Als HTML-Datei speichern …", MainWindow.IcoGlobe, false), ("Als Markdown-Datei", Doc, false),
        ("Drucken / PDF", Print, false), ("Als PDF / Drucken …", Print, false), ("Zum Teilen mit BibleStudy …", MainWindow.IcoSend, false),
        ("Ganzen Vault als Markdown-Ordner exportieren …", Export, false), ("Markdown-Ordner einlesen …", Import, false), ("Geteilte Datei hier importieren …", Import, false),
        ("Farbe ändern …", Palette, false), ("Farbe von {0} Markierungen ändern …", Palette, false), ("Tag hinzufügen …", Tag, false), ("Tag zu {0} Markierungen hinzufügen …", Tag, false),
        ("Lesepfade", Path, false), ("An „{0}“ anhängen (Schritt {1})", Path, false), ("Teilen …", MainWindow.IcoSend, false), ("{0} Einträge teilen …", MainWindow.IcoSend, false),
        ("Rückgängig (Strg+Z)", Back, false), ("In anderen Vault verschieben", MainWindow.IcoVault, false), ("Als To-do in anderen Vault verschieben", MainWindow.IcoVault, false),
        ("Notiz schreiben", Note, false), ("Notiz schreiben …", Note, false), ("Notiz bearbeiten …", Note, false), ("Markierten Text kopieren", MainWindow.IcoCopy, false),
        ("Nur die Stelle kopieren (Strg+C)", MainWindow.IcoCopy, false), ("Vers mit Stelle kopieren (Strg+Umschalt+C)", MainWindow.IcoCopy, false), ("Link zur Stelle kopieren (öffnet BibleStudy)", MainWindow.IcoLink, false),
        ("Teil-To-do hinzufügen", Plus, false), ("Angeklickten Vers anhängen", Book, false), ("Nach oben", "M12 19V5 M6 11l6-6 6 6", false), ("Nach unten", "M12 5v14 M6 13l6 6 6-6", false),
        // taken away
        ("Löschen", Trash, true), ("Löschen …", Trash, true), ("Entfernen", Trash, true), ("Endgültig löschen …", Trash, true), ("Papierkorb leeren …", Trash, true),
        ("{0} Einträge löschen", Trash, true), ("Dokument löschen", Trash, true), ("Notiz löschen", Trash, true), ("Nicht mehr merken", Trash, true), ("Markierung löschen", Trash, true), ("Markierung entfernen", Trash, true),
        ("Ordner löschen (der Inhalt bleibt erhalten)", Trash, true), ("Ordner löschen (Inhalt bleibt)", Trash, true), ("Ordner löschen (die Notizen bleiben)", Trash, true),
        ("Ordner löschen (die Dokumente bleiben erhalten)", Trash, true), ("Kategorie löschen", Trash, true), ("Überschrift löschen", Trash, true), ("Eigenen Querverweis löschen", Trash, true),
        ("Gespeicherte Anordnung löschen", Trash, true),
    ];

    static Dictionary<string, (Geometry Icon, bool Danger)>? _exact;
    static List<(string Start, string End, Geometry Icon, bool Danger)>? _patterns;

    /// <summary>Every menu entry of the program that gets its text from now on is looked up.</summary>
    public static void Install() => MenuItem.HeaderProperty.Changed.AddClassHandler<MenuItem>((m, e) => { if (e.NewValue is string text) Dress(m, text); });

    static void Dress(MenuItem m, string text)
    {
        if (Find(text) is not { } hit) return;
        if (m.Icon is null)
        {
            var sign = new Icon { Data = hit.Icon, IconSize = 16, Classes = { "menusign" } };
            if (hit.Danger) sign.Classes.Add("danger");
            m.Icon = sign;
        }
        if (hit.Danger) m.Classes.Add("danger");
    }

    static (Geometry Icon, bool Danger)? Find(string text)
    {
        if (_exact is null || _patterns is null)
        {
            (_exact, _patterns) = ([], []);
            foreach (var (key, icon, danger) in All)
            {
                var shown = L(key); var g = Geometry.Parse(icon);
                var open = shown.IndexOf('{'); var close = shown.LastIndexOf('}');
                if (open < 0) _exact.TryAdd(shown, (g, danger)); else _patterns.Add((shown[..open], shown[(close + 1)..], g, danger));
            }
        }
        if (_exact.TryGetValue(text, out var hit)) return hit;
        foreach (var p in _patterns)
            if (text.Length > p.Start.Length + p.End.Length && text.StartsWith(p.Start, StringComparison.Ordinal) && text.EndsWith(p.End, StringComparison.Ordinal)) return (p.Icon, p.Danger);
        return null;
    }
}
