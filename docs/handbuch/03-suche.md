# 3. Suche

Die Suche ist das mächtigste Werkzeug im Programm. Du findest sie in der Leiste unter **Suchen → Text** (oder mit Strg+F). 

Der Bereich ist von oben nach unten geordnet:

1. **Suchfeld** mit ✕ zum Leeren, der Tastatur **α א** und der Lupe.
2. **Wörter** oder **In eigenen Worten** (siehe 3.14).
3. **Wo** gesucht wird, **wie** Wörter passen und der Knopf mit den Reglern für **Mehr Optionen**. Ein Punkt daran zeigt, dass eine Option an ist.
4. Darunter die Startseite der Suche: die Werkzeuge **Suche bauen**, **Themensuche**, **Wort-Rechner** und **Suchhilfe**, deine gemerkten und deine letzten Suchen. Nach einer Suche stehen hier die Treffer; die Werkzeuge findest du dann unter **⋯**. Leerst du das Suchfeld, ist die Startseite wieder da.

## 3.0 Schreib einfach, was du noch weißt

Du musst den genauen Wortlaut nicht kennen. Schreib es ins normale Suchfeld:

- **beschrieben:** `der Vers mit dem guten Hirten`, `David kämpft gegen den Riesen`
- **halb erinnert** oder aus einer anderen Übersetzung: `also hat Gott die Welt so geliebt`
- **falsch geschrieben:** `der her ist mein hirte`, `nebukadnezer`

Enthält kein Vers genau diese Wörter, zeigt die Suche die Stellen, die am besten passen, das Passendste zuerst. War nur ein Wort falsch geschrieben, sucht sie nach der richtigen Schreibweise und sagt das dazu. Gibt es Verse mit genau deinen Wörtern, bleiben sie, wie sie sind, und die passendsten Stellen stehen unter einer eigenen Überschrift dabei: bei wenigen Treffern darunter, bei vielen die besten drei darüber.

Das geht ohne Internet und mit jeder Übersetzung. Mit dem kleinen Sprachmodell aus 3.14 findet die Suche auch, was mit ganz anderen Wörtern gesagt ist. Sobald du die Zeichen von unten benutzt (`"…"`, `/`, `-`, `*` und so weiter), tut die Suche genau das und fügt nichts hinzu. Ganz abschalten kannst du es unter **Mehr Optionen → Auch ähnliche Stellen zeigen**.

**Gut zu wissen:** Das ist geraten, nicht ausgelegt. Lies den Zusammenhang, und nimm diese zusätzlichen Stellen nicht zum Zählen von Wörtern; gezählt werden nur Verse mit genau deinen Wörtern.

## 3.1 Die Grundregeln

| Du schreibst | Gefunden wird |
|---|---|
| `Gnade` | Verse mit dem Wort Gnade |
| `Mose Elia` | Verse, in denen **beide** Wörter vorkommen (UND) |
| `"Ich bin"` | die genaue Wendung |
| `Gnade / Wahrheit` | Verse mit dem einen **oder** dem anderen (ODER) |
| `Gnade -Wahrheit` | Gnade, aber **ohne** Wahrheit |
| `(Gnade / Friede) Jesus` | Klammern gruppieren: (Gnade oder Friede) und Jesus |
| `Haus*` | Platzhalter am Ende: Haus, Hauses, Häuser … (Wortanfang) |
| `*keit` | Platzhalter am Anfang: Wortende |
| `*geist*` | Wortteil |
| `Gnade NAH5 Wahrheit` | beide höchstens **5 Wörter** voneinander entfernt, in beliebiger Reihenfolge |
| `Herr DANN3 Gott` | Gott steht **nach** Herr, höchstens 3 Wörter dahinter |
| `L=gehen` | alle Formen der **Grundform** (ging, gingen, gegangen) |
| `L~haus` | Grundform, Groß-/Kleinschreibung egal |
| `M?nn` | `?` steht für **genau einen** Buchstaben (Mann, Männ …) |
| `"Engel * Herrn"` | in einer Wendung steht `*` für genau ein beliebiges Wort |
| `~Gnaden` | **unscharf**: auch ähnliche Schreibweisen (ein Buchstabe mehr, weniger oder anders) |
| `Gnade in:"Mt 5-7"` | nur in dieser Stelle oder diesem Buch suchen (`in:Joh`, `in:"Röm 1-8; Gal"`) |

**Operatoren wie in Logos** (groß geschrieben): `A BEFORE B` und `A AFTER B` (Reihenfolge, auch mit Abstand: `BEFORE 5 WORDS`), `A NEAR B` (etwa 8 Wörter), `A WITHIN 3 WORDS B`, `A WITHIN 2 VERSES B`, `A WITHIN 1 CHAPTER B`, `A WITHIN 1 SENTENCE B` (im selben Satz, auch über Versgrenzen) und mit NOT davor das Gegenteil (`Gnade NOT WITHIN 3 WORDS Wahrheit`). `AND`, `OR`, `NOT` gehen wie Leerzeichen, `/` und `-`.

**Wortabstand:** `NAH` und `DANN` brauchen immer eine Zahl (`NAH1` bis `NAH999`); ein Wort daneben zählt als Abstand 1. Beide Seiten dürfen Wendungen, Gruppen, Grundformen oder Strong-Nummern sein, zum Beispiel `"Reich Gottes" NAH10 (Gleichnis / Senfkorn)`. Englisch geht auch: `NEAR5`, `THEN3`. Ohne Zahl bleibt „dann“ ein ganz gewöhnliches Suchwort.

Satzzeichen an Suchwörtern (Komma, Bindestrich) werden ignoriert: `Gnade,` findet dasselbe wie `Gnade`. Ein einzelnes überzähliges `)` wirft die Wörter dahinter nicht mehr aus der Suche.

## 3.2 Strong-Nummern und Grundtext

- `G3056` findet alle Verse mit dieser griechischen Strong-Nummer, `H8392` mit einer hebräischen.
- `G3056=Wahrheit` kombiniert Nummer und Wort.
- `O=Gnade` sucht das **Grundtextwort hinter „Gnade“**: Es findet also auch Stellen, an denen die Übersetzung ein anderes deutsches Wort benutzt.
- Griechische und hebräische Wörter kannst du direkt tippen. Mit dem Knopf **α א** im Suchfeld öffnet sich eine Tastatur für beide Schriften; man kann auch lateinisch tippen („logos“ → λογος, „shalom“ → שלם).

Strong-Nummern gibt es nur bei Übersetzungen, die sie mitbringen. Fehlen sie, kann die Suche nach Nummern nichts finden.

## 3.3 Bereich

Neben dem Suchfeld wählst du, **wo** gesucht wird: Ganze Bibel, Altes Testament, Neues Testament, Propheten, Paulusbriefe, Evangelien und weitere Bereiche. Dazu gibt es **Nur Worte Jesu**: Dann wird nur das Rotgedruckte durchsucht (bei Übersetzungen, die es kennzeichnen, zum Beispiel KJV).

## 3.4 Wie Wörter passen

Die Auswahl neben dem Bereich bestimmt, wie ein Wort passt:

- **Wortanfang** (lieb → liebe, lieben, Liebe),
- **Ganzes Wort**,
- **Wortende** (… → -keit),
- **Wortteil**.

## 3.5 Mehr Optionen

Der Knopf mit den Reglern neben den beiden Auswahlfeldern. **Zurücksetzen** schaltet alles wieder aus.

- **Im Grundtext suchen:** findet ein Wort auch dort, wo die Übersetzung ein anderes Wort benutzt. Das geht über die Strong-Nummern; sie erscheinen als Knöpfe unter dem Feld.
- **Groß-/Kleinschreibung beachten:** HERR ≠ Herr.
- **Nur in den letzten Treffern suchen:** engt eine Trefferliste weiter ein.
- **Nähe:** „Suchwörter im selben Vers / innerhalb von 2 oder 5 Versen / im selben Kapitel“.

## 3.6 Personen, Orte, Verweise

| Du schreibst | Gefunden wird |
|---|---|
| `Person:Abraham` | jeder Vers, in dem Abraham erwähnt wird, auch als Abram |
| `Ort:Jerusalem` | dasselbe für Orte |
| `Person:Abraham Verheißung` | Person und Wort verbunden |
| `Bezug:"Jer 31"` | Verse des Neuen Testaments, die auf diese Stelle verweisen |
| `Bezug:"Hebr 10"` | umgekehrt: auf welche AT-Verse ein NT-Abschnitt verweist (Querverweise mit Stimmenzahl, die stärksten zuerst; nicht nur Zitate) |

## 3.7 Suche bauen

Wer die Schreibweise nicht kennen will, klickt auf **Suche bauen** (auf der Startseite der Suche oder unter **⋯**). Pro Zeile wählst du aus einer Liste:

- alle Wörter,
- eines der Wörter,
- genaue Wendung,
- ohne,
- beginnt mit,
- endet auf,
- Wortteil,
- Grundform,
- Grundtextwort,
- Strong-Nummer,
- (auch Person, Ort, Bezug).

Daraus wird die Suche zusammengesetzt und steht danach im Suchfeld. So lernst du die Schreibweise nebenbei.

## 3.8 Suchhilfe, Verlauf, gemerkte Suchen

- **Suchhilfe** zeigt alle Beispiele, nach Gruppen geordnet, zum Anklicken.
- Mit **☆ Merken** neben der Trefferzahl merkst du eine Suche samt ihren Optionen; **Gemerkte Suchen** ruft sie wieder auf.
- **Zuletzt gesucht** steht auf der Startseite der Suche. **Leeren** löscht den Verlauf, ebenso der Knopf in den Einstellungen.

## 3.9 Mit den Treffern arbeiten

Die gefundenen Wortformen und die Bücher mit Treffern stehen in je einer Zeile; der kleine Pfeil am Ende klappt sie auf (am Handy wischst du). Ein Klick zeigt nur diese Form oder dieses Buch.

Darunter wählst du, **wie** sie angezeigt werden:

- **Verse:** die Trefferliste.
- **Ausgerichtet:** jedes gefundene Wort untereinander, mit dem Text links und rechts davon (wie eine Konkordanz).
- **Raster:** Bücher gegen Übersetzungen, die Zahl der Treffer je Feld; je dunkler, desto mehr.
- **Vergleich:** jeder Treffer gleich in mehreren Übersetzungen untereinander. Welche, wählst du mit **Übersetzungen ▾**.
- **Analyse:** Verteilung über die Bibel, die gefundenen Wortformen und die Kapitel mit den meisten Treffern.

Unter **Treffer ▾**:

- **Treffer als Dokument:** legt die Verse als Dokument ab.
- **Treffer als Tabelle (CSV):** exportiert sie für Tabellenprogramme.
- **Orte auf der Karte:** zeigt, wo die genannten Orte liegen (größerer Punkt = mehr Verse).

Ein Klick auf einen Treffer springt zur Stelle; die Treffer sind markiert.

### Wortstatistik

Der Knopf **Wortstatistik** unter den Treffern öffnet ein Fenster mit drei Auswertungen:

- **Nachbarwörter:** welche Wörter auffällig oft in der Nähe der Treffer stehen (3, 5 oder 10 Wörter Abstand). Gerechnet wird mit dem Log-Likelihood-Test nach Dunning: Häufige Füllwörter wie „und“ fallen heraus, nur wirklich auffällige Partner bleiben. Ein Klick auf ein Wort sucht beide zusammen, zum Beispiel `(Gnade) NAH5 Rechtfertigung`.
- **Schlüsselwörter:** welche Wörter das **aufgeschlagene Buch** ausmachen, verglichen mit dem Rest der Bibel (der Römerbrief etwa ist voller „Gesetz“, „Glaube“, „gerecht“). Ein Klick sucht das Wort.
- **Seltene Wörter:** Wörter des Buches, die in der ganzen Übersetzung nur **einmal** vorkommen. Ein Klick springt zur Stelle.

Die Zahlen gelten für die gerade gewählte Übersetzung. Für Hapax im Sinne der Sprachwissenschaft (nur einmal im Grundtext) brauchst du die Strong-Nummern und die Konkordanz.

## 3.10 Grammatiksuche und Satzrollen

Die **Grammatiksuche** (unter *Vers → Analyse*) gibt es für das griechische Neue und das hebräische Alte Testament, zum Beispiel alle Aorist-Passiv-Partizipien oder alle Piel-Formen. Die **Satzrollen-Suche** findet Sätze nach Rollen, etwa Subjekt Jesus und Objekt Petrus, ebenfalls in beiden Testamenten (siehe [Kapitel 4](04-grundtext-wortstudie.md)).

Die Grammatik geht auch direkt im Suchfeld und lässt sich mit Wörtern verbinden: `Gram:"verb aorist passive" Gnade`, `Gram:"noun genitive G26"`, hebräisch `Gram:"piel qatal"`. Die griechischen oder hebräischen Wörter stehen dann unter jedem Treffer.

## 3.11 Suche nach Bedeutung im Grundtext

Diese Suchen arbeiten mit den Daten von MACULA (Clear Bible, frei lizenziert) und lassen sich wie `Person:` mit gewöhnlichen Wörtern verbinden. Die Daten werden beim ersten Mal einmalig geladen.

| Du schreibst | Gefunden wird |
|---|---|
| `Sinn:G863` | jedes Wort mit **derselben Bedeutung**: zu ἀφίημι (vergeben) auch ἄφεσις, χαρίζομαι, ἱλασμός … Grundlage sind die Bedeutungsfelder nach Louw-Nida (Griechisch) und SDBH (Hebräisch) |
| `Sinn:H2617` | zu chesed (Gnade, Treue) auch emet, emunah, chasid … |
| `Sinn:forgive` | ein englisches Wort wählt die Bedeutung selbst; ein deutsches geht über die Strong-Nummern der gewählten Übersetzung |
| `Sinn:G863=forgive` | hat ein Wort **mehrere Bedeutungen**, nennt das Programm sie (lassen, vergeben, erlauben) und nimmt die markierte; mit `=` wählst du eine andere |
| `Meint:Jesus` | wo Jesus **genannt oder gemeint** ist: auch „er“, „ihn“, „sein“ und Verben, deren Subjekt er ist, ohne dass sein Name dasteht. `Meint:G4074 weinte` (G4074 = Petrus) findet auch „und er weinte bitterlich“. Namen gehen als Strong-Nummer, englisch (`Meint:Peter`) oder deutsch, wenn die gewählte Übersetzung Strong-Nummern hat |
| `LXX:G26` | welche **hebräischen Wörter** das griechische Alte Testament (Septuaginta) mit ἀγάπη übersetzt |
| `LXX:H2617` | umgekehrt: wo chesed steht und mit welchem griechischen Wort die Septuaginta es jeweils übersetzt (über der Liste die Zählung) |
| `Kongruenz:"adjective ~ noun G26"` | zwei Wörter nah beieinander (bis 4 Wörter), die in **Fall, Zahl und Geschlecht übereinstimmen**, etwa ein Adjektiv und sein Nomen; Hebräisch in Zahl und Geschlecht |
| `Ereignis:Taufe` | die Stellen eines **Ereignisses** der Zeitleiste, mit seinem Namen (Taufe, Auszug, Pfingsten …) |
| `Wurzel:H6` | alle Wörter einer **hebräischen Wurzel** nach dem BDB-Lexikon: zu אבד (verloren gehen) auch „Verderben“, „Verlorenes“, „Untergang“. Geht auch mit der Grundform oder einem englischen Wort (`Wurzel:perish`) |

Englische Schreibweisen gehen auch: `Sense:`, `Refers:`, `Agree:`, `Event:`, `Root:`. Über den Treffern steht, welche Wörter zum Bedeutungsfeld gehören oder wie oft jemand genannt und gemeint ist.

**Gut zu wissen:** Bedeutungsfelder sind eine Einordnung von Fachleuten, keine Offenbarung. Im Hebräischen haben viele Verben noch kein Feld, und manchmal ist ein Feld weiter, als man denkt (zu „Hirte“ gehört dort auch „weiden“ und „essen“). Prüfe die Treffer.

## 3.12 Strg+K findet noch mehr

Das Feld *Gehe zu …* sucht zusätzlich Bibelstellen, Bücher, Befehle, Dokumente, Notizen, Gebete, Strong-Nummern sowie Personen und Orte (Treffer öffnet das Lexikon). Was nicht passt, startet die Textsuche.

## 3.13 Die Reihenfolge, in der du suchen solltest

1. Mit einem einzelnen Wort anfangen und die Trefferzahl ansehen.
2. Zu viele Treffer? Ein zweites Wort, einen Bereich oder „Ganzes Wort“ hinzufügen.
3. Zu wenige? Platzhalter (`*`), Grundform (`L=`) oder die Grundtext-Suche nutzen.
4. Ein Thema statt eines Wortes? Strong-Nummern der wichtigen Begriffe zusammen suchen.
5. Die gute Suche mit ☆ merken.

## 3.14 Suche in eigenen Worten

Du weißt, was eine Stelle sagt, aber kein einziges Wort daraus? Schalte unter dem Suchfeld von **Wörter** auf **In eigenen Worten** und beschreibe, was du suchst: „Gott tröstet mich in der Nacht“, „Ich habe Angst vor der Zukunft“, „Jesus geht auf dem Wasser“. Gefunden werden Verse, die es dem Sinn nach sagen, auch wenn sie kein Wort mit deinem Satz gemeinsam haben. Die passendsten stehen oben, höchstens 100.

- **Kommt von selbst:** Das kleine Sprachmodell dafür (62 MB) lädt das Programm einmalig im Hintergrund, zusammen mit der Grundausstattung (am Android-Handy erst im WLAN). Suchst du schon vorher, lädst du es mit einem Klick. Danach geht die Suche ohne Internet. Was du eingibst, bleibt auf deinem Gerät. Im Download-Manager kannst du das Modell wieder entfernen.
- **Jede Übersetzung:** Die Suche geht mit jeder Übersetzung, auch mit eigenen, und versteht Deutsch, Englisch, Spanisch, Französisch und Russisch.
- **Bereich:** Die Auswahl des Bereichs (zum Beispiel Psalmen und Weisheit, nur Worte Jesu) und `in:"Mt 5-7"` gelten auch hier.
- **Überall:** Auch die normale Suche nutzt das Modell, wenn die genauen Wörter nicht reichen (siehe 3.0). Schalte um, wenn du nur nach dem Sinn suchen willst, mit bis zu 100 Stellen. In Strg+K steht sie unter den Ergebnissen. Im Verlauf und in gemerkten Suchen beginnt sie mit `≈`.

**Gut zu wissen:** Beschreibe lieber einen Gedanken als ein Stichwort; für einzelne Wörter ist die Wortsuche besser. Das Modell vergleicht Sinn, es legt nicht aus. Unter den Treffern sind auch solche, die nur ähnlich klingen: Lies immer den Zusammenhang.
