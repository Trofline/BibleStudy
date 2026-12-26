# 17. Fehlersuche und häufige Fragen

## 17.1 Probleme beim Start

**Windows warnt vor dem Installer (SmartScreen).** Der Installer ist nicht signiert, weil das für kostenlose Software ohne Budget nicht vorgesehen ist. Vergleiche die Prüfsumme der Datei mit `SHA256SUMS.txt` aus dem Release. Bei „Weitere Informationen → Trotzdem ausführen“ startet er.

**macOS sperrt das Programm.** BibleStudy ist nicht bei Apple angemeldet. Versuche es einmal zu öffnen und wähle dann *Systemeinstellungen → Datenschutz & Sicherheit → Trotzdem öffnen*. Steht da „ist beschädigt“, nimm das ZIP statt der `.dmg` und führe `Start-BibleStudy.command` aus, wie es in `README-macOS.txt` steht.

**Linux startet nicht.** Lies `README-Linux.txt` im Paket. Bitte melde Probleme als Ticket (Feedback-Knopf).

**Das Programm zeigt nur ein weißes Fenster oder stürzt ab.** *Einstellungen → Hilfe und Feedback → Letzter Fehler* nennt, was protokolliert wurde. Hänge das einem Ticket an.

**Eine neue Version macht Probleme.** *Einstellungen → Updates → Andere Version installieren …* geht zu einer älteren zurück; vorher werden deine Daten gesichert. Startet eine neue Version gar nicht, kommt die alte von selbst zurück.

## 17.2 Texte fehlen oder laden nicht

**Eine Übersetzung lädt nicht.** Du brauchst beim ersten Öffnen eine Internetverbindung. Danach liegt sie im Zwischenspeicher. Zum Arbeiten ohne Netz: *Offline verfügbar machen*.

**Keine Strong-Nummern.** Nur manche Übersetzungen bringen sie mit (zum Beispiel KJV). Wähle eine davon oder nutze das Plugin *Strong-Nummern ergänzen* (geschätzt, ohne Gewähr).

**Wörterbuch nicht verfügbar.** Die Wörterbücher werden bei Bedarf geladen; ohne Verbindung erscheint dort eine Meldung mit dem Grund.

## 17.3 Bedienung

**Ich finde einen Knopf oder Reiter nicht.** Wahrscheinlich ist der Einfach-Modus an. *Alle Funktionen zeigen* oben (am Handy unter *Mehr*) holt alles zurück (siehe [Kapitel 1.7](01-erste-schritte.md)).

**„Wort erklären“ ist grau.** Markiere erst ein einzelnes Wort (oder zwei) im Text, dann Rechtsklick.

**Ein Kürzel tut nichts.** Prüfe in den Einstellungen, ob es anders belegt wurde. Strg+B im Editor macht Text fett, nicht die Leiste.

**Es bewegt sich zu viel, oder es ruckelt.** *Einstellungen → Aussehen → Reduzierte Bewegung* macht alle Animationen halb so stark; Animationen, Glassy Look und lebende Landschaften lassen sich auch einzeln abschalten.

**Meine Parallel-Spalten haben zu ähnliche Farben.** Ändere sie unter *Farben …* in der *Ansicht der Spalten* (Knopf mit den Reglern) ([Kapitel 2.5](02-lesen.md)).

**Die Leiste ist zu voll.** Schalte in den Einstellungen den *Einfach-Modus* ein oder lagere selten gebrauchte Ansichten in eigene Fenster aus.

## 17.4 Daten

**Ich habe etwas gelöscht.** Schau zuerst in den **Papierkorb** (unten im Baum des Explorers): Gelöschtes bleibt dort 30 Tage. Einen älteren Text einer Notiz oder eines Dokuments findest du unter *Frühere Fassungen …*. Sonst suche in den automatischen Sicherungen (*Einstellungen → Sicherung*) und importiere die ZIP als neuen Vault.

**Ich möchte Daten auf einen anderen Computer mitnehmen.** Am einfachsten geht es mit der Synchronisation (siehe [Kapitel 19.3](19-handy.md)). Oder *Exportieren …* auf dem alten, *Importieren …* auf dem neuen Gerät; oder kopiere den Ordner `Data` der portablen Version.

**Wo sind meine Daten?** Siehe [Kapitel 1.3](01-erste-schritte.md).

## 17.5 Zusammen studieren

Siehe [Kapitel 10.4](10-zusammen-studieren.md).

## 17.6 Plugins

**Das Plugin erscheint nicht.** Ordner liegt falsch oder `plugin.json` fehlt: *Plugin-Ordner öffnen*, Ordner prüfen, *Neu einlesen*.

**Das Plugin fragt erneut um Erlaubnis.** Das ist Absicht: Hat sich seine `plugin.json` geändert, musst du es neu erlauben.

## 17.7 Fragen und Antworten

**Ist das Programm wirklich kostenlos?** Ja, MIT-Lizenz, ohne Werbung und ohne Konto.

**Wer steckt dahinter?** Ein einzelner Entwickler; Beiträge sind willkommen (Pull Request, mit Zustimmung zur MIT-Lizenz). Bitte nur Daten mit klarer, freier Lizenz hinzufügen.

**Warum fehlen moderne deutsche Übersetzungen wie Luther 2017, Elberfelder oder Schlachter?** Sie sind urheberrechtlich geschützt. Das Programm lädt nur Texte, die ihre Quelle zur freien Nutzung anbietet. Wenn du eine Datei besitzt, kannst du sie für den privaten Gebrauch selbst importieren (siehe [Kapitel 13.8](13-einstellungen.md)).

**Kann ich mehrere Fenster nebeneinander nutzen?** Ja: Ansichten aus der Leiste ziehen, auch auf einen zweiten Monitor. Als Layout speichern.

**Wo melde ich einen Fehler?** Feedback-Knopf oben (ohne Konto) oder direkt auf GitHub als Ticket. Antworten findest du unter *Mein Feedback*.

**Wo sehe ich, was neu ist?** Auf die Versionsnummer in der Fußzeile klicken (Patch Notes).
