# 4. Original Text, Word Study and Analysis

This chapter is one of the core features: you don't just read a translation, you get close to the original, even without any knowledge of Greek or Hebrew.

## 4.1 The three ways to the original text

| Way | Where | What you get |
|---|---|---|
| **Word study** | "Word study" toggle above the text, then click an underlined word | Original-text word, meaning, all occurrences |
| **Original text** | Right sidebar → Verse → Original text | the whole clicked verse in the original, word by word |
| **Strong's dictionary** | Right sidebar → Learn → Strong's dictionary | Look up by number, word, transliteration or English meaning |

## 4.2 Strong's numbers

In the 19th century, James Strong gave a number to every Hebrew and Greek word of the English Bible. Hebrew numbers begin with **H** (H8392), Greek ones with **G** (G3056). With the number you find the same original word everywhere, no matter how it was translated.

Not every translation comes with Strong's numbers. The program has them, for example, for the KJV. For translations without numbers there is the bundled plugin *Strong-Nummern ergänzen* (add Strong's numbers); it adds an **estimated** numbering, without guarantee, so please double-check (see [Chapter 12](12-plugins.md)).

## 4.3 Word study step by step

1. Choose a translation with Strong's numbers (for example KJV).
2. Turn on **Word study**. Words with a number are underlined.
3. Click a word. The **Word** tab opens on the right.
4. You see the original-text word with its transliteration and its meaning. If you like, you can have the meaning translated into your language (AI with your Claude; the result is saved).
5. **All occurrences** shows every passage where this original word appears, with the verse text.
6. Below the entry there are further cards, for example detailed dictionaries (see 4.5).

A word can have several numbers; in that case a card appears for each one.

## 4.4 The "Original text" tab

The tab shows the clicked verse in the original: at the top the whole verse, below it a card for every word with its meaning. The switch **Hebrew | Greek** changes the language: the New Testament can also be read in Hebrew, where meaning, grammar and Strong's number are taken from the same word forms in the Old Testament (a word form that does not occur there has no information). Words can be clicked to learn more. For Hebrew you can show or hide vowel points and accent marks (cantillation) in the settings.

## 4.5 Dictionaries and lexicons

Depending on the word, the program shows the following sources (all freely licensed, loaded on demand):

- **Strong's dictionary** (brief).
- **STEPBible brief lexicon** below the Strong's entries (can be turned off in the settings).
- **Brown-Driver-Briggs** (BDB) for Hebrew, detailed. BDB dates from 1906 and is in the public domain, digitized by the Open Scriptures Hebrew Lexicon Project (CC BY 4.0).
- **Liddell-Scott-Jones** (LSJ) for Greek, detailed, edited by Tyndale House Cambridge (STEPBible, CC BY 4.0).
- **Bible dictionary (Dictionary tab)** for people and places: Easton's Bible Dictionary via Theographic. The names in the current chapter are listed at the top.

## 4.6 How else is the word translated?

For an original-text number, the program shows **how the word is rendered in other passages**. One click shows all passages with that rendering. This is one of the best ways to understand the range of a word.

There are also **German synonyms** (source: openthesaurus.de, CC BY-SA 4.0). One click searches for the word in the Bible text; this way you can see whether another word makes the passage clearer.

## 4.7 Morphology and syntax

In the New Testament (Greek) and in the Old Testament (Hebrew), the program knows the **morphology** of every word: part of speech, time, mood, voice, person, number, gender, case. The **syntax** shows the sentence structure with subject, verb, object and so on.

### Grammar search

Under *Verse → Analysis → Grammar* you search for grammatical features. You choose part of speech, time, mood, voice, person, number, gender and case, and can add a base form or Strong's number (for example G26). This way you can find, for instance, all aorist passive participles or all imperatives of a particular verb.

At the top you choose the **language**. With *Hebrew (Old Testament)* the fields change: instead of time, mood and voice there are **Verb form** (qatal, yiqtol, wayyiqtol, weqatal, Imperative, Jussive, Infinitive, Participle), **Stem** (Qal, Niphal, Piel, Pual, Hiphil, Hophal, Hithpael) and **State** (Absolute, Construct). This way you can find, for example, all Hiphil verbs in the wayyiqtol or all construct forms of a noun. The Hebrew data (about 930 chapter files) is loaded once on first use and then read from the cache. A base form may also be typed without vowel points.

### Clause role search

The clause role search finds clauses in which all the chosen roles occur together, for example *Subject Jesus* and *Object Peter*. The word can be a Strong's number, the base form (Greek or Hebrew) or the English meaning; empty means: any word in this role. It applies to the language you chose above it, so it also covers the Hebrew sentence structure of the Old Testament.

## 4.8 The "Analysis" tab

The tab bundles tools for understanding words and chapters better. It is based on the Strong's numbers of the KJV, which are loaded once. You will find:

- **Words of the clicked verse** with their original-text numbers,
- **Key words** of the chapter,
- **unique words** (occurring only here in the Bible),
- **related words** and companion words,
- **frequencies** and the **distribution** of a word across the books of the Bible.

The first time you use it, the concordance is built; wait a moment.

## 4.9 Concordance: "Occurrences"

The tab *Verse → Occurrences* shows all passages where a word (Strong's number) occurs, with the verse text. The verse texts appear as soon as the search has run once for the chosen translation.

## 4.10 Variant readings of the Greek editions

In the New Testament, the major Greek editions differ in some places. Right-click a verse → *Variant readings of the Greek editions* shows the differences. If the editions agree, or the differences don't change the translation, it says so there as well.

## 4.11 Cross-references

The tab *Verse → Cross-references* shows verses that are related to the clicked verse, with vote count, strongest first. You can

- **read a cross reference in context**: right click → *Open in context in a new tab* shows the whole chapter in a tab of its own with the verses of the reference highlighted, while your reader stays where it is. With *In its own window* (or by dragging the tab downward) you read both passages side by side. To make a plain click open it this way, switch that on under *Settings → Reading and marking*,
- **hide a cross reference permanently** (and show it again under *Settings → Reading and marking → Hidden cross references*),
- add an **own cross reference** (right-click the verse → *Add own cross reference …*): enter a passage and a short note. It appears as a golden chip with ★ below the verse and as a way back below the target verse; right-clicking the chip deletes it. Own cross references belong to the vault and are included in the backup.

**What shows in the text and in the graph beside it** you set at the top under *Cross-references* (this applies to the whole program, not to one vault):

- **Which cross references:** *Printed and your own*, *Only mine* or *Printed only*.
- **Minimum votes:** printed cross references with fewer votes are left out (for example 100: only the most important ones).
- **Your own count as this many votes:** how heavy your own cross references are in the graph (thicker line, higher up). Your own cross references **from all vaults** count, whichever one is open.

Cross-references can also be viewed as a graph (see [Chapter 9](09-graphs-map.md)).

## 4.12 The Verse overview

Right-click a verse → Verse overview (or Ctrl+G): everything about the clicked verse at a glance, namely your notes and documents on it, other translations, cross-references, as well as people, places and key words of the verse.

### Chapter report

Right-click a verse → **Chapter report** (or Ctrl+K → "Chapter report"): one page with everything the program knows about the open chapter.

- **In numbers:** verses, words and distinct words.
- **Typical words:** what sets this chapter apart from the whole Bible (log-likelihood test), with a click to the search.
- **Words that occur nowhere else:** the unique words of the translation.
- **People and places** with a click into the dictionary.
- **Original text in numbers:** parts of speech, verb forms and the most frequent words (Greek and Hebrew).
- **What this chapter points to:** the chapters that the cross-references of the verses point to most strongly.
- **Your work:** number of your notes and highlights.

*Copy as Markdown* puts the whole report on the clipboard, for example for a document or sermon preparation. Parts without data (no internet, translation not yet loaded for search) are missing, the rest remains.

### Highlighting identical words

With **Word study** switched on (button at the top of the bar), **hovering** the mouse makes all words in the chapter that belong to the word under the pointer light up:

- **purple:** same Strong's number **and** same word,
- **green:** same Strong's number, but a different word (the original-text term is translated differently here),
- **blue:** same word, but a different Strong's number (not recognizable from the English alone, but a different word in the original). Blue is off by default because it adds a lot of color for frequent words.

The pointer also shows the Strong's number, the base form, the pronunciation, a short meaning and, once the analysis data is loaded, how often the word occurs in the Bible.

**Right-clicking a word** offers, among other things:

- **Pin highlight:** the colors stay in place even when you move the mouse away or change the chapter. Several words can be pinned.
- **Next / Previous marked word:** jumps one by one through all marked passages of the chapter.
- **Remove all pinned highlights.**
- The **purple / green / blue** toggles, which colors are shown at all.

This only works for translations with Strong's numbers (for example KJV); for the others there is nothing to link.

### Occurrences as a chart

In the word study (click a word) there is the **Occurrences as a chart** button. The window shows:

- a **bar for each book** of the matching testament (Hebrew numbers: Old, Greek: New Testament) with the number of occurrences; clicking a bar jumps to the first passage in that book,
- a **ring** with the words the KJV uses to translate the term, including counts.

Counting is based on the Strong's numbers of the KJV. The first time, the program builds the index once (as in the Analysis tab).

## 4.13 Learning Greek and Hebrew

If you want to go deeper, learn the scripts yourself: *Planning → Languages* (see [Chapter 7](07-planning.md)).

## 4.14 The sentence diagram

The **Sentence diagram** tab (group *Study*) draws the sentence of the clicked verse as a **classical sentence diagram** (Reed–Kellogg), from the syntax data of the Greek and Hebrew text (MACULA, Clear Bible, CC BY 4.0):

- Subject, verb and object stand on the **horizontal line**. The **vertical bar that crosses the line** separates subject and verb, a **short bar** separates verb and object, a **slanted bar** separates verb and complement (for example "was" + "God").
- **Slanted lines below** carry words that describe something more closely: articles, adjectives, adverbs. A **preposition** stands on the slanted line, its object on the horizontal one.
- **Dashed lines** join clauses and subordinate clauses, with the conjunction on them. A subordinate clause on a solid post is the subject, object or complement of the clause above it.
- **In brackets** stands a subject that is only in the verb form (usual in Greek and Hebrew: "(he)").
- **Colours:** subject green, verb red, object blue, complement purple, preposition orange, link grey.
- **Hebrew sentences** run from right to left.

Use: **◀ ▶** or the list switch the sentence (the list shows all sentences of the chapter). **Original** writes the original words on the lines, **Meaning** their meaning (the original words are then small above). **Ctrl + mouse wheel** zooms, **Fit** fits the picture. A **click on a word** looks it up in the Strong dictionary, the mouse pointer shows lemma and meaning. **Open in its own window** gives long sentences room. **Save as picture** (PNG) and **Save as SVG** (vector picture, stays sharp at any size) put the file into the folder *Documents\BibleStudy\Export*.

As with every sentence diagram, the **word order is lost**; it is in the sentence text above the picture. The assignment of the parts of the sentence comes from the syntax trees; in rare cases (nested sentences, participles) it is an interpretation that should be checked against the text.

## 4.15 The pericope analysis

The **Pericope** tab (group *Study*) shows a passage in pictures. Choose **From verse … to …** (or **Whole chapter**) and **Analyse**:

- **Key figures:** verses, words, different words, sentences, clauses, verbs, words per sentence.
- **At a glance:** a few sentences on what stands out (much narrative or teaching, imperatives, most frequent key word, longest sentence, most frequent link). These are hints from the numbers, not interpretation.
- **Word classes** as a ring.
- **Verb forms** as a grid: Greek tense × mood, Hebrew stem × form. The darker the field, the more often.
- **Key words:** nouns, verbs and adjectives that occur at least twice, as bars (click: Strong dictionary) and as a **trace**: a dot in every verse where the word stands. This shows repetition, frames and turning points.
- **Rhythm of the verses:** one column per verse (words, split into nouns, verbs and the rest, green dots for connecting words). A click selects the verse.
- **Sentence build:** one column per sentence (length in words, number of clauses). A click opens the sentence diagram.
- **Links:** how the sentences are joined (addition, reason, contrast, purpose, condition …), ordered by the connecting words.

**Save as picture** saves the whole analysis as a picture. Everything is worked out on your computer from the original-text data (only for books with syntax data, so the Old and the New Testament). Sorting a connecting word into a relation is a rule of thumb (a "καί" counts as addition, a "γάρ" as reason).

## 4.16 Synopsis of the gospels

The **Synopsis** tab (in the "Study" rail) shows an event as Matthew, Mark, Luke and John tell it, **side by side** in the chosen translation. If you are reading a gospel, it opens at the verse clicked; otherwise you choose from the list (more than 110 sections from the birth to the ascension) or turn the pages with ‹ and ›.

**Colour what is only in one gospel** highlights the words that only this gospel has at that place. So you see at a glance what each evangelist tells differently or in addition. The comparison is made in the chosen translation; short words (and, the, he …) stay without colour. A click on the heading of a column opens the passage in the Read tab.

The list of parallels was compiled for this program and follows the usual division into sections.

## 4.17 Own commentaries

BibleStudy brings **no commentaries** and loads none from the net: what a commentary teaches is for you to judge. But you can **read in commentaries of your own**, ones you own or wrote yourself. They stay on your computer and are not checked.

- **Reading in:** *Settings → Commentaries → Read in your own commentary* or, in the **Commentaries** tab (under *Books* in the **+** of the tab strip), the button **Read in own commentary …**. Reading one in switches the commentaries on and opens it.
- **Formats:** e-Sword (`.cmtx`, `.cmti`), MySword (`.cmt.mybible`), MyBible (`.SQLite3`), theWord (`.cmt.twm`), SWORD (`.zip`, `.conf`, `.imp`), OSIS, an e-book (**EPUB**) or a **document** (Word, RTF, PDF, HTML, Markdown, text), also one exported from Logos. In an EPUB, notes that are numbered by verse ("26." or "1-3.") land at their verse. Copy-protected files are not read.
- **Documents:** a line that holds only a Bible reference (also as a heading, bold or with a colon, for example `## John 3:16-18`) starts the entry for these verses; the lines below belong to it. A heading with a book and a chapter (`## John 3`) is the introduction of that chapter. A first heading that is no Bible reference becomes the name of the commentary.
- **Reading:** The tab shows the entries of the open chapter; the verse clicked is highlighted. The verse overview shows the entries of **all** commentaries you have read in, the chosen one first. Works in several volumes change the volume by themselves. **Quote in document** takes it over, and the search box above finds words in the whole commentary.
- **In the reading text:** *Settings → Commentaries → Commentaries in the reading text* shows the notes under each verse, at the end of the chapter or only in the side panel. Long notes are shortened; *Read more* opens them.
- **Translating:** *Translate commentaries* in the same place brings notes into your language, with Ollama (free, on your computer) or with the AI. Only notes you actually see are translated, each one once; *Show original* brings the original back. These are machine translations, so check important passages.
- **Removing:** The **Remove** button takes the chosen commentary out of BibleStudy; your file stays. Reading the same file in again replaces the commentary of the same name.
- **As notes:** *Import notes from e-Sword …* turns the entries of an e-Sword or MySword commentary into your own notes on the verses instead (see [Chapter 6.15](06-documents-knowledge.md)).

## 4.18 My translation

Here you translate the Bible **yourself from the original text**, verse by verse. Your text then stands in the list of translations as a Bible of its own: you can read it, search it, highlight in it and put it next to other Bibles.

- **Opening:** *Views → My translation*, the command palette (**Ctrl+K**, "My translation") or the button **Translate it yourself** in the **Original text** tab. It opens the chosen verse, otherwise the place where you left off.
- **A verse:** At the top stand the Hebrew or Greek words with transliteration and meaning. In color below them you see how a Bible with Strong's numbers translates the word here (English: KJV). Tap a word for its grammar, the dictionary and the verses in which you have already translated the same word. A button with **+** puts the word into your text.
- **Writing:** Everything is saved by itself. **Done, next** (or **Enter**) finishes the verse and opens the next one, **Ctrl+↑/↓** changes the verse without finishing it. Verses without "Done" count as drafts, but already stand in your Bible.
- **Note:** What you write here is shown as a footnote of the verse when reading.
- **Name, language, Bible to compare:** with the slider button. With **None (translate it yourself first)** you see only the original text. There you also save the translation **as a file** (.txt) that can be imported again.
- **Verse numbers:** If your Bible counts differently from the original text (often in the Psalms, where the title is verse 1), BibleStudy shows the words of the matching verse and names its number.
- **Devices:** The verses go along when your devices sync. If you changed the same verse on two devices, the later change counts.

## 4.19 Changing single verses

You can word single verses of **any** Bible differently without translating the whole Bible yourself. The original is always kept.

- **Change:** right-click the verse (long-press on a phone) → **Change verse …**. The original is at the top, your wording below it. A note appears as a footnote of the verse.
- **Sign:** **≠** stands beside the verse number. In colour, you are reading your version. Pale, you are reading the original. Point at it (tap it on a phone) to see the other version.
- **Switch:** right-click → **Show original** or **Show changed verse**. The command palette (**Ctrl+K**) lists all changed verses of a Bible under “Changed verses”.
- **Saving as a file:** in the .txt export every changed verse has its original, the new wording and the note.
- **Importing:** when a file brings changed verses along, BibleStudy shows original and change one below the other, and you decide for each verse. Both versions are kept.
- **Copying:** a changed verse copied with its reference says “changed by me”.
- **Devices:** changes travel with the sync. The later change wins.

## 4.20 Echoes in the original text

The Bible often quotes itself, sometimes with just one rare word. The **Echoes** tab (group *Study*) finds verses that have **the same rare words or fixed expressions** in Hebrew or Greek as the verse you clicked. Example: "without form and void" from Genesis 1:2 stands like that only once more, in Jeremiah 4:23.

- **Open it:** click a verse, then *Study → Echoes*. Or right-click the verse (long press on a phone) → *Study → Echoes in the original text*, or the command palette (**Ctrl+K**, "Echoes"). The tab follows the verse you click.
- **Verse or Whole chapter:** for a chapter you see the strongest echoes of all its verses in the rest of the Bible, each with the verse it belongs to. Several chosen verses count together.
- **Old / New Testament:** shows only places from that part.
- **A card:** at the top is the verse in your Bible, below it both verses in the original. **Shared words have the same color.** In the translation they are colored only when the Bible has Strong's numbers (English: King James, for example). A click on a word at the bottom lists all its occurrences.
- **strong, clear, faint:** rare words count more than frequent ones, and words that stand close together in both verses count extra. Names count little.
- **Between the Testaments** BibleStudy compares by way of the **Septuagint**, the old Greek translation of the Old Testament. That is how Isaiah 53:7 finds Acts 8:32.
- **Keep as cross-reference** saves the echo as your own cross-reference at the verse (see 4.11). *Also known as a cross-reference* means the place is already among the cross-references.

The echoes are **worked out, not chosen by people**. The same words can be a coincidence, and an allusion in other words is not found this way. Check every echo in its context. The comparison runs on your device and needs no internet; only the text of the verse comes from the network when the Bible is not downloaded.
