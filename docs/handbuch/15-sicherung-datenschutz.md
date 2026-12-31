# 15. Vaults, Sicherung und Datenschutz

## 15.1 Was ein Vault ist

Ein **Vault** ist eine einzelne Datei (SQLite) mit allem Persönlichen eines Studienprojekts:

- Markierungen (mit Ordnern, Tags, Kategorien),
- Notizen und Lesezeichen,
- Dokumente (auch Predigten),
- Leseliste, To-dos, Gebete,
- Auswendig-Verse, eigene Querverweise, Lesepfade, Canvas-Flächen, Gedankengänge.

Was du **gelesen** hast, hängt an keinem Vault: Es zählt für alle Vaults gemeinsam.

Du kannst mehrere Vaults führen, zum Beispiel „Predigt“ und „Privat“, und über den Vault-Knopf oben wechseln. Das ist der beste Weg, Dinge zu trennen.

## 15.2 Sicherung

### Automatisch

*Einstellungen → Sicherung*: **Täglich, Wöchentlich oder Monatlich**; Ziel ist ein Ordner deiner Wahl. Vor jedem Update und vor dem Löschen eines Vaults legt das Programm zusätzlich selbst eine Sicherung an.

**Aufräumen:** Von den Sicherungen vor Updates bleiben nur die 3 neuesten. Andere können viel Speicher belegen: *Einstellungen → Sicherung → Sicherungen aufräumen* listet alle Sicherungen mit Datum, Art (zum Beispiel „Vor dem Update auf 1.5.2“) und Größe. Hake an, was weg kann, oder wähle „Alle bis auf die 3 neuesten“; gelöscht wird erst nach einer Rückfrage und endgültig.

### Manuell

- **Jetzt sichern** legt eine ZIP mit allen Daten an.
- **Exportieren …** schreibt nur den aktiven Vault samt Einstellungen als ZIP.

### Zurückholen

**Importieren …** legt aus einer Export-ZIP einen **neuen Vault** an; dein bestehender bleibt unberührt.

### Mehrere Geräte

PC und Handy halten sich mit der eingebauten **Synchronisation** gegenseitig auf dem Stand (siehe [Kapitel 19.3](19-handy.md)). Das ist der einfachste Weg und braucht kein Konto.

Willst du lieber selbst **Sicherungen** zwischen Computern mitnehmen, lege sie in einen Syncthing- oder Cloud-Ordner. **Synchronisiere nie den laufenden Datenordner**, das kann Dateien beschädigen.

## 15.3 Sicherheit der Speicherung

Das Programm schreibt Dateien **atomar**: Erst entsteht eine temporäre Datei, die dann an die Stelle der alten rückt. Ein Absturz mitten im Speichern lässt so keine halbe Datei zurück. Sind die Einstellungen einmal unlesbar oder gesperrt, bleibt die alte Datei erhalten statt überschrieben zu werden.

## 15.4 Datenschutz

Die vollständige Datenschutzerklärung steht unter [trofline.github.io/BibleStudy/privacy.html](https://trofline.github.io/BibleStudy/privacy.html#de). Kurz:

- **Kein Konto, keine Anmeldung, keine Auswertung, was du tust.** Für Updates und Nachrichten an alle liest das Programm nur bei GitHub.
- Das Programm enthält keine Bibeltexte; es lädt sie von ihren Originalquellen, wenn du sie brauchst. Dasselbe gilt für die Hörbibel (eBible.org): Ein Kapitel wird erst geladen, wenn du es hören willst.
- Deine Notizen, Dokumente und Markierungen bleiben auf deinen Geräten, außer du sendest sie selbst (Synchronisieren, Zusammen studieren, Export).
- **Synchronisieren über das Internet** (standardmäßig an, *Einstellungen → Synchronisieren*): Jedes Gerät legt eine Kopie seiner Vaults und Einstellungen (und deiner importierten Übersetzungen und Kommentare) auf dem BibleStudy-Server bei Cloudflare ab, **schon auf dem Gerät verschlüsselt** mit deinem Kopplungscode. Der Server kann sie nicht lesen; sie dient **nur der Synchronisation**. Höchstens 50 MB; gelöscht 90 Tage nach der letzten Nutzung oder sofort mit *Meine Daten vom Server löschen*. Ein **Wiederherstellungscode** holt deine Daten auf ein neues Gerät, wenn alle verloren sind; wer ihn (oder den Kopplungscode) hat, kann deine synchronisierten Daten lesen, gib ihn also nicht weiter.
- **KI:** Mit Claude Code, Gemini CLI oder Codex geht deine Frage (mit den Dateien, die du anhängst) über deine eigene Anmeldung an diesen Anbieter; mit **eigenem API-Schlüssel** direkt von deinem Gerät an Anthropic, Google oder OpenAI. Mit **Ollama** oder der **eingebauten KI des Handys** (Apple Intelligence, Gemini Nano) bleibt deine Frage auf dem Gerät. (Auf Android meldet Googles ML Kit dabei technische Nutzungsdaten an Google, nie deine Texte.)
- **Feedback:** Eine Meldung aus dem Formular wird ein **öffentliches** Ticket auf GitHub, mit Programmversion und System (den letzten Fehler nur, wenn du ihn ankreuzt). Name oder E-Mail werden nicht mitgeschickt. Unter **Mein Feedback** (Käfer-Symbol oben oder Einstellungen → Hilfe und Feedback, am Handy unter „Mehr“) siehst du, wie es um deine Meldungen steht (gesendet, offen, erledigt), und meine Antworten; kommt eine neue, zeigt die App beim Start einen Hinweis. Dafür steht im Ticket nur ein Einweg-Hash eines Zufallscodes, den dein Gerät behält.
- **Automatische Fehlerberichte** (aus, bis du sie ankreuzt, *Einstellungen → Hilfe und Feedback*): Die Art des Fehlers, die Stelle im Programm, die zuletzt benutzten Knöpfe, Version und System gehen über den BibleStudy-Server an eine private Liste des Entwicklers bei GitHub, die sonst niemand lesen kann. Nie deine Notizen, Texte, Suchbegriffe, Dateinamen oder dein Name, und auch nicht der Meldungstext eines Fehlers. *Gesendete Fehlerberichte ansehen …* zeigt jeden Bericht im Wortlaut. Der Server löscht sie spätestens 90 Tage, nachdem der Fehler zuletzt vorkam; der Eintrag in der privaten Liste bleibt, bis der Entwickler ihn löscht.
- **Zusammen studieren:** Im selben Netzwerk sieht die andere Person deine Internetadresse. Mit Raum-Code reicht der Relay nur Ende-zu-Ende-verschlüsselte Nachrichten weiter und speichert nichts.

## 15.5 Deinstallieren

Beim Entfernen fragt das Programm immer, ob **deine Daten bleiben** sollen. Ohne Haken bleiben Vaults und Einstellungen erhalten.

## 15.6 Haftung

BibleStudy ist freie Software, die **ohne Gewährleistung** bereitgestellt wird (siehe MIT-Lizenz). Inhalte Dritter (Übersetzungen, Kommentare, Daten), eigene Importe und alles, was du teilst, liegen in deiner Verantwortung.
