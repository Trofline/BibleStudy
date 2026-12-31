# 1. Erste Schritte

Dieses Kapitel führt dich vom Download bis zur ersten gelesenen Bibelstelle. Wenn du das Programm schon kennst, springe zu [Kapitel 2](02-lesen.md).

## 1.1 Was BibleStudy ist

BibleStudy ist ein kostenloses, quelloffenes Programm zum Bibelstudium für Windows, Linux, macOS, Android und iPhone. Es ist in C# mit .NET 10 und Avalonia geschrieben und steht unter der MIT-Lizenz. Du kannst damit

- die Bibel in vielen freien Übersetzungen lesen, vergleichen und durchsuchen,
- den Grundtext (Hebräisch und Griechisch) Wort für Wort ansehen, mit Strong-Nummern, Morphologie und Syntax,
- eigene Notizen, Markierungen, Lesezeichen, Dokumente, To-dos und Gebete führen,
- Predigten vorbereiten,
- Querverweise als Graphen, auf der Karte, in einer Zeitleiste und als Stammbaum erkunden,
- aus dem Grundtext deine eigene Übersetzung schreiben,
- Verse, Notizen und Bilder frei auf einer Canvas anordnen,
- mit bis zu fünf Personen zusammen studieren und deine Geräte synchronisieren,
- auf Wunsch einen KI-Assistenten (Claude, Gemini, ChatGPT oder ein lokales Ollama-Modell) nutzen.

Das Leitprinzip heißt **Scripture alone**: Der Bibeltext steht an erster Stelle. BibleStudy bringt **keine Kommentare** mit; wer möchte, liest eigene ein (siehe [Kapitel 4.17](04-grundtext-wortstudie.md)).

**Das Programm enthält keine Bibeltexte.** Übersetzungen, Wörterbücher und Daten werden nach der Einrichtung einmal von ihrer Originalquelle geladen (mit Fortschrittsanzeige) und liegen dann im Zwischenspeicher auf deinem Computer. Lizenz und Herkunft siehst du in der Fußzeile und unter *Einstellungen → Quellen und Lizenzen*.

## 1.2 Installation

Lade unter [Releases](https://github.com/Trofline/BibleStudy/releases) die passende Datei herunter:

| Datei | Wofür |
|---|---|
| `BibleStudy-Setup-x.y.z.exe` | Windows-Installer ohne Administratorrechte, mit Deinstallation und automatischen Updates |
| `BibleStudy-Portable-x.y.z.zip` | Windows portabel: entpacken und starten. Alle Daten liegen im Ordner `Data` daneben |
| `BibleStudy-Linux-x64-x.y.z.tar.gz` | Linux |
| `BibleStudy-macOS-arm64-x.y.z.dmg` / `BibleStudy-macOS-x64-x.y.z.dmg` | macOS als Disk-Image (Apple-Chip / Intel) |
| `BibleStudy-macOS-arm64-x.y.z.zip` / `BibleStudy-macOS-x64-x.y.z.zip` | macOS als ZIP mit Einrichtungsskript |
| `BibleStudy-Android-x.y.z.apk` | Android |
| `BibleStudy-iOS-x.y.z.ipa` | iPhone, Installation über SideStore (siehe [Kapitel 19](19-handy.md)) |
| `SHA256SUMS.txt` | Prüfsummen, um den Download zu kontrollieren |

Hinweise:

- **Mac:** Öffne die `.dmg` und zieh BibleStudy in *Programme*. Das Programm ist nicht bei Apple angemeldet (das kostet jedes Jahr Geld), deshalb sperrt macOS es beim ersten Mal: Wähle dann *Systemeinstellungen → Datenschutz & Sicherheit → Trotzdem öffnen*. Hilft das nicht, nimm das ZIP; die `README-macOS.txt` darin erklärt die Einrichtung mit `Start-BibleStudy.command`.
- **Linux:** Im Paket liegt eine `README-Linux.txt`. Linux und macOS sind auf weniger Rechnern ausprobiert als Windows, Rückmeldungen sind willkommen.
- Der Windows-Installer ist nicht signiert. Windows (SmartScreen) kann deshalb warnen. Das ist bei kostenloser Software ohne Zertifikat normal; du kannst die Prüfsumme aus `SHA256SUMS.txt` mit der deiner Datei vergleichen.

### Ohne Installation: BibleStudy im Browser

Unter [trofline.github.io/BibleStudy/web](https://trofline.github.io/BibleStudy/web/) läuft dasselbe Programm im Browser, am Computer und am Handy. Es ist für den ersten Eindruck gedacht: Das installierte Programm ist deutlich schneller, sieht schöner aus und hat mehr Funktionen.

- **Der erste Start** lädt das ganze Programm (etwa 27 MB) und dauert eine Weile. Danach kommt es aus dem Speicher des Browsers.
- **Langsamer als die App:** Großes braucht länger. Ein 3D-Ort kann mehrere Minuten brauchen, bis du hindurchgehen kannst.
- **Das kann nur die installierte App:** KI-Schlüssel behalten (im Browser sind sie weg, wenn du die Seite schließt), andere Geräte im Heimnetz finden, automatisch sichern und sich von anderen Programmen steuern lassen. Sehr große Downloads, etwa für die Suche in eigenen Worten, kommen nicht von selbst.
- **Deine Einträge** bleiben in diesem Browser. Wer die Browserdaten löscht, löscht sie mit, und Safari kann sie nach einer Woche ohne Besuch löschen. Speichere deshalb in den Einstellungen ab und zu eine Sicherung.
- **Nur ein Tab:** Ein zweiter Tab mit BibleStudy sagt dir nur, dass es schon offen ist.

#### Die kleine Version

Für langsame Leitungen und alte Geräte gibt es unter [trofline.github.io/BibleStudy/app](https://trofline.github.io/BibleStudy/app/) eine kleine Version. Sie hat ihre eigenen Notizen, getrennt von denen oben:

- **Das geht:** in allen freien Übersetzungen lesen, zwei nebeneinander zeigen, eine ganze Übersetzung durchsuchen (dafür wird sie einmal geladen), Grundtext mit Wörterbuch, Querverweise, Personen und Orte, dazu Markierungen, Lesezeichen und Notizen. Schon geöffnete Kapitel gehen auch ohne Internet auf.
- **Das kann sie nicht:** alles andere, zum Beispiel Vaults mit Dokumenten, Wortstudie über die ganze Bibel, Graphen, Karte, Predigten, Pläne, Zusammen studieren, Synchronisieren, KI, Plugins und eigene importierte Bibeln.
- **Deine Einträge** bleiben in diesem Browser und werden nicht synchronisiert. Wer die Browserdaten löscht, löscht sie mit, und Safari kann sie nach einer Woche ohne Besuch löschen. Speichere deshalb unter *Meine Notizen* ab und zu eine Sicherung.
- **Notizen in die App holen:** *Meine Notizen → Notizen für die App* speichert ein ZIP. Entpacke es und wähle im Programm *Einstellungen → Vaults → Markdown-Ordner einlesen*. Jede Notiz landet bei ihrem Vers. Markierungen und Lesezeichen kommen nicht mit.

## 1.3 Wo deine Daten liegen

Deine Daten sind vom Programm getrennt:

- **Installiert:** `%LOCALAPPDATA%\BibleStudy`
- **Portabel:** der Ordner `Data` neben dem Programm

Updates und Neuinstallationen berühren diesen Ordner nie. Vor jedem Update legt das Programm eine Sicherung an. Beim Deinstallieren wirst du immer gefragt, ob die Daten bleiben sollen.

Im Datenordner liegen unter anderem:

- die **Vaults** (deine Mappen mit Markierungen, Notizen, Dokumenten …), jeder eine einzelne Datei,
- die **Einstellungen** (eine JSON-Datei),
- der **Zwischenspeicher** mit geladenen Übersetzungen und Wörterbüchern,
- Sicherungen und Plugins.

## 1.4 Der erste Start

Beim ersten Start fragt das Programm nach der Zustimmung zu kurzen Nutzungsbedingungen. Dann zeigt eine kurze **Einführung** mit bewegten Bildern, was BibleStudy kann; du kannst sie überspringen und später wieder ansehen (*Hilfe → Einführung ansehen*). Danach kommen sieben kurze Schritte, die du alle überspringen und später in den Einstellungen ändern kannst:

1. **Sprache** des Programms.
2. **Wie viel möchtest du sehen?** *Einfach* zeigt nur das Wichtigste (empfohlen), *Alle Funktionen* zeigt alles (siehe 1.7).
3. **Akzentfarbe.**
4. **Landschaften** hinter Kapitelkopf und Startseite oder ein schlichtes Aussehen.
5. **Übersetzung** zum Lesen.
6. **Daten gleich laden**, damit du später nicht warten musst.
7. **Fehler automatisch melden?** Aus, solange du es nicht ankreuzt; persönliche Daten werden nicht gesendet (siehe [Kapitel 15.4](15-sicherung-datenschutz.md)).

Nach der Einrichtung erscheint die Seite **Alles wird vorbereitet**: BibleStudy lädt einmal, was du später brauchst, nämlich die gewählte Übersetzung samt Suche (auch der in eigenen Worten), Querverweise, Wörterbücher, Grundtext, Syntax und die Karte. Am PC sind das rund 900 MB, am Handy rund 400 MB. Die Übersetzung kommt zuerst; mit **Schon lesen** machst du gleich weiter, der Rest lädt im Hintergrund (am PC steht der Fortschritt unten in der Fußzeile, am Handy unter *Mehr*). Bricht es ab, geht es später dort weiter, wo es aufgehört hat. Das Handy fragt, bevor es dafür mobile Daten nimmt. Nach einem Update kommt die Seite nur, wenn etwas Größeres dazugekommen ist. Wer das nicht möchte, nimmt in der Einrichtung den Haken bei *Alles gleich laden* weg.

Dann siehst du die **Startseite** mit allen Büchern der Bibel (siehe [Kapitel 2.2](02-lesen.md)). Ein Klick auf ein Buch zeigt die Kapitel, ein Klick auf ein Kapitel öffnet es.

Eine andere Übersetzung wird Kapitel für Kapitel geladen, sobald du sie öffnest, und ist nach dem nächsten Start ganz da (siehe [Kapitel 13](13-einstellungen.md)).

### Die Rundgänge

Auf dem Reiter **Hilfe** (rechte Leiste) lernst du das Programm auf mehreren Wegen kennen:

- **Alle Funktionen** ist die große Sammlung: jede Funktion des Programms, vom Timer bis zur eigenen Übersetzung. Tippe oben ins Suchfeld, was du suchst, und klicke eine Funktion an: Du liest, wie du sie benutzt, wo du sie findest und welche Tasten sie hat. **Öffnen** bringt dich gleich dorthin.
- **Rundgang starten** zeigt in zwei Minuten die wichtigsten Knöpfe. Der Knopf oder Bereich, der gerade erklärt wird, ist **rot umrandet**, damit klar ist, worauf sich der Text bezieht.
- Der **Tiefen-Rundgang** geht an einem echten Beispiel (Johannes 3,16) Schritt für Schritt durch das Programm. Du machst jeden Schritt selbst, kannst jederzeit aufhören und später dort weitermachen.
- Das **Quiz** fragt, wie gut du BibleStudy kennst.

## 1.5 Die Oberfläche im Überblick

Im Einfach-Modus (1.7) siehst du nur einen Teil dieser Knöpfe.

### Obere Leiste

- **Pfeile und Haus:** zurück zur vorherigen Stelle (Alt+←, ein Rechtsklick zeigt die letzten Orte), wieder vorwärts (Alt+→), **Startseite** mit allen Büchern (Alt+Pos1).
- **Sprache, Übersetzung, Buch, Kapitel** und die Pfeile ◀ ▶ zum Blättern.
- **Gehe zu …** (Strg+K): ein Feld für Bibelstellen, Suche und Befehle.
- **Vault:** zeigt die aktive Mappe; ein Klick wechselt sie.
- Rechts: Markierungen aller Vaults, **geteilte Ansicht**, **To-dos**, **Feedback** (Fehler melden, Ideen vorschlagen, Antworten ansehen), **Tastenkürzel**, **Layouts**, **Einstellungen**, hell oder dunkel, Seitenleiste ein oder aus und die Fensterknöpfe.

Am **Mac** sitzen die Fensterknöpfe wie gewohnt oben links, und alle wichtigen Befehle stehen auch in der Menüleiste (Ablage, Bearbeiten, Ansicht, Gehe zu, Werkzeuge, Fenster, Hilfe).

### Werkzeugzeile über dem Text

- **Gelesen** markiert das Kapitel als gelesen.
- **Querverweise** zeigt sie im Text und als Fäden daneben.
- **Ansichten** öffnet Graph, Karte, Zeitleiste, Stammbaum, Präsentation, Meine Übersetzung, Canvas und Gedankengang, dazu unter *Entdecken* Bibel-Globus, Von Adam bis Jesus, Mein Kunstwerk und Orte in 3D.
- **Parallel** fügt weitere Übersetzungen hinzu, **Wortstudie** macht Wörter mit Strong-Nummer anklickbar.
- **Anhören** liest vor oder spielt die Hörbibel.
- **Markieren** enthält die Farben, Schnellmarkieren und Merken.
- **A− / A+** ändert die Schriftgröße.

Ist das Fenster breit genug, stehen hier auch Bericht, Perikope, Satzdiagramm, Statistik und Auswendig.

### Lesebereich und rechte Leiste

In der Mitte steht der Bibeltext. Rechts liegt die **Leiste** mit diesen Gruppen:

| Gruppe | Enthält |
|---|---|
| **Suchen** | Textsuche |
| **Vers** | Übersicht, Grundtext, Wort, Querverweise, Vorkommen |
| **Notizen** | Notizen, Merken |
| **Explorer** | Explorer, Quick Editor |
| **Dokumente** | deine eigenen Texte |
| **Material** | Materialien, Live, Rollen lesen, Archiv |
| **Planen** | Leseliste, To-dos, Gebete, Lesepläne, Auswendig lernen, Predigt, Statistik |
| **Zusammen** | Zusammen studieren |
| **KI** | der KI-Assistent |
| **Studium** | Perikope, Satzdiagramm, Analyse, Synopse |
| **Lernen** | Strong-Wörterbuch, Sprachen |
| **Optionen** | Einstellungen |
| **Hilfe** | Hilfe, Dokumentation, Maße & Info |

*Bücher* (Bibellexikon und eigene Kommentare) öffnest du über das **+** der Reiterleiste, über das Suchfeld und über Namen im Text. Ein Klick auf ein Symbol zeigt die Ansichten der Gruppe als Pillen; darunter erklärt ein Satz, wofür die gewählte Ansicht da ist. Mit Strg+B blendest du die ganze Leiste aus, am Rand ziehst du ihre Breite.

Du kannst jede Ansicht aus der Leiste ziehen oder mit dem Knopf ⧉ (Strg+Umschalt+O) als **eigenes Fenster** auslagern, auch auf einen zweiten Monitor.

### Fußzeile

Links die Statusmeldung, rechts der Update-Stand und die Versionsnummer (ein Klick darauf zeigt die Patch Notes). Hier steht auch die Lizenz der gewählten Übersetzung.

## 1.6 Schnell zu allem: Strg+K

**Strg+K** (oder ein Klick auf **Gehe zu …**) öffnet die **Befehlspalette** in der Mitte des Fensters. Sie versteht:

- Bibelstellen („Röm 8,28“, „Joh 15,11; 16,24“, „Mt 14,13-21“),
- Bücher,
- alle Befehle des Programms, mit ihren Tastenkürzeln (zum Beispiel „Design wechseln“),
- deine Dokumente, Notizen, Gebete,
- Strong-Nummern, Personen und Orte,
- freie Wörter: Dann startet die Textsuche.

Während du tippst, erscheinen Treffer, und zuletzt Benutztes steht oben. Reihenfolge der Wörter und Akzente sind egal, auch die Anfangsbuchstaben der Wörter reichen. Pfeiltasten wählen, Enter öffnet. Am Handy liegt sie unter *Mehr → Gehe zu und Befehle*.

## 1.7 Einfach-Modus

Eine neue Installation startet im **Einfach-Modus**. Er zeigt nur das Wichtigste: Lesen, Anhören, Markieren, Suche, Vers-Übersicht, Notizen und Merken, den Explorer, Lesepläne, Einstellungen und Hilfe. Alles andere, zum Beispiel Grundtext, Graphen, Dokumente und Zusammen studieren, ist ausgeblendet.

- **Alles zeigen:** der Knopf **Alle Funktionen zeigen** oben (am Handy unter *Mehr*).
- **Zurück zum Einfach-Modus:** der Schalter *Einfach-Modus: nur das Wichtigste zeigen* ganz oben in den Einstellungen, am Handy unter *Mehr*, am Mac auch im Menü *Ansicht*.

Nichts geht dabei verloren: Deine Daten bleiben, und die Wahl wird gemerkt. **Dieses Handbuch beschreibt das Programm mit allen Funktionen.** Findest du einen Knopf nicht, ist wahrscheinlich der Einfach-Modus an.

## 1.8 Die Sprache des Programms

Die Oberfläche gibt es auf Deutsch, Englisch, Spanisch, Französisch und Russisch. Die Übersetzungen sind KI-gemacht, Korrekturen sind willkommen. Eine weitere Sprache kannst du selbst hinzufügen (siehe [Kapitel 13](13-einstellungen.md), Abschnitt „Eigene Sprache“).

## 1.9 Wenn etwas nicht geht

Schau in [Kapitel 17](17-fehlersuche.md). Ein Fehler lässt sich über das Feedback-Symbol oben melden: Ein kleines Formular schickt ihn ab, ein Konto brauchst du dafür nicht. Gesendet wird nur, was du dort schreibst, dazu Programmversion und System.
