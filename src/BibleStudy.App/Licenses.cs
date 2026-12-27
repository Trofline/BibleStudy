namespace BibleStudy.App;

/// <summary>Where the program's data comes from and under which license (mirrors THIRD-PARTY-NOTICES.md).</summary>
static class Licenses
{
    public static readonly (string Name, string Use, string License)[] Sources =
    [
        (L("Free Use Bible API (HelloAO)"), L("Übersetzungen, Datensätze"), L("Freie Nutzung; jede Übersetzung nennt ihre eigene Lizenz in der Fußzeile")),
        (L("Berean Standard Bible und Interlinear"), L("Wort für Wort Hebräisch/Griechisch"), L("Gemeinfrei")),
        (L("Open Cross Reference (OpenBible.info)"), L("Querverweise"), L("CC BY 4.0")),
        (L("Theographic Bible Metadata"), L("Personen, Orte, Ereignisse, Zeitleiste"), L("CC BY-SA 4.0")),
        (L("MACULA Greek / Hebrew (Clear Bible)"), L("Morphologie und Syntax"), L("CC BY 4.0")),
        ("MACULA Quotation and Speaker Data (Clear Bible), Glyssen (SIL, FCBH)", L("Wer in der Bibel wo spricht, für das Lesen mit verteilten Rollen"), "CC BY 4.0, MIT"),
        (L("Easton's Bible Dictionary"), L("Bibellexikon"), L("Gemeinfrei (1897)")),
        (L("STEPBible Lexikon (Tyndale House)"), L("Strong-Wörterbuch"), L("CC BY 4.0")),
        (L("STEPBible TAHOT (Tyndale House)"), L("Wort für Wort im hebräischen Neuen Testament"), L("CC BY 4.0")),
        ("paraphrase-multilingual-MiniLM-L12-v2 (Sentence-Transformers)", L("Bibelstellen dem Sinn nach finden"), "Apache-2.0"),
        (L("Freie Bibelübersetzungen (eBible.org, Berean)"), L("Sinn-Index der Verse für die Suche in eigenen Worten"), L("Gemeinfrei")),
        ("OpenThesaurus", L("Deutsche Synonyme"), L("CC BY-SA 4.0 / LGPL")),
        (L("Natural Earth"), L("Weltkarte"), L("Gemeinfrei")),
        ("NOAA ETOPO1, USGS/NGA GMTED2010", L("Relief des Bibel-Globus"), L("Gemeinfrei")),
        ("QRCoder", L("QR-Code für die Handys"), "MIT"),
        ("LiquidGlassAvaloniaUI (KaranocaVe)", L("Glas-Effekt des Glassy Look"), "MIT"),
        (L("Avalonia UI, Microsoft.Data.Sqlite, ModelContextProtocol"), L("Programmbibliotheken"), L("MIT / Apache-2.0")),
        ("Inter, Crimson Text, Literata, Source Serif 4, EB Garamond, Lora", L("Schriften"), L("SIL Open Font License 1.1")),
    ];

    public static string Own => L("BibleStudy selbst steht unter der MIT-Lizenz. Das Programm enthält keine Bibeltexte: Alles wird auf deinen Wunsch von der Originalquelle geladen. Eigene Dateien, die du importierst (z. B. eine Elberfelder-CSV), bleiben auf deinem Rechner, sind als „nur private Nutzung“ markiert und werden nie weitergegeben.");
}
