# Third-party notices and data sources

BibleStudy's own code is MIT-licensed (see LICENSE). The program ships **no Bible text or commentary**, and only the few data files marked as bundled below.
Everything else below is downloaded at the user's request from its original source, or imported by the user from their own files.
The license of each translation or commentary is shown in the program next to the text.

## Data sources (loaded at runtime)

| Source | Used for | License |
|---|---|---|
| [Free Use Bible API](https://bible.helloao.org) (HelloAO) | Translations, commentaries, datasets | Free use; each translation carries its own license, shown in the footer |
| Berean Standard Bible and interlinear | Hebrew/Greek word data | Public domain |
| Open Cross Reference data (OpenBible.info) | Cross references | CC BY 4.0 |
| [Theographic Bible Metadata](https://github.com/robertrouse/theographic-bible-metadata) (Robert Rouse) | People, places, family tree; the timeline is an adaptation bundled as `src/BibleStudy.Core/Data/timeline.txt` (names in five languages, corrections and further events; the changes are listed at its top), itself under the same license; the ids in `src/BibleStudy.Core/Data/person_names.txt` (names of the persons in four languages, built by `tools/PersonNames/build_person_names.py`) | CC BY-SA 4.0 |
| [MACULA Greek / Hebrew](https://github.com/Clear-Bible) (Clear Bible, Biblica) | Morphology and syntax trees; base forms and Septuagint equivalents for the echoes (`Data/echo_words.tsv.gz`, shipped with the app) | CC BY 4.0 |
| Easton's Bible Dictionary (via Theographic) | Bible dictionary | Public domain (1897) |
| STEPBible lexicon (Tyndale House, Cambridge) | Strong's dictionary | CC BY 4.0 |
| [STEPBible TAHOT](https://github.com/STEPBible/STEPBible-Data) (Tyndale House, Cambridge) | Word for word in the Hebrew New Testament: a table of the Old Testament's Hebrew word forms with meaning, Strong's number and grammar, bundled as `src/BibleStudy.Core/Data/hebrew_forms.tsv.gz` (built by `tools/HebrewForms/build_hebrew_forms.py`) | CC BY 4.0 |
| Commentaries via the Free Use Bible API (Matthew Henry, Jamieson-Fausset-Brown, Keil-Delitzsch, Calvin, Tyndale Open Study Notes …) | Commentaries | Per commentary, shown in the program (mostly public domain; Tyndale notes CC BY-SA 4.0) |
| [OpenThesaurus](https://www.openthesaurus.de) | German synonyms | CC BY-SA 4.0 / LGPL |
| [Natural Earth](https://www.naturalearthdata.com) | World map outlines; coasts, rivers, lakes and ice of the Bible globe, bundled in `src/BibleStudy.App/Assets/Globe` (built by `tools/Globe/build_globe.py`) | Public domain |
| NOAA ETOPO1 and USGS/NGA GMTED2010 (via the [Terrain Tiles](https://registry.opendata.aws/terrain-tiles/) on AWS) | Relief of the Bible globe, bundled in the same folder | Public domain |
| [Historical Christian Faith – Commentaries Database](https://github.com/HistoricalChristianFaith/Commentaries-Database) | Church fathers on a verse (downloaded once on request, about 180 MB) | Public domain dedication; some excerpts of later authors included under fair use according to the source |
| Brown-Driver-Briggs lexicon (Open Scriptures Hebrew Lexicon) | Hebrew dictionary and root families for the root search | Public domain (1906); digitisation CC BY 4.0 |
| [MACULA Quotation and Speaker Data](https://github.com/Clear-Bible/speaker-quotations/), © 2023 by Clear Bible, Inc | Where a speech begins and ends, for reading with assigned roles; changed and put together with Glyssen by `tools/SpeakerRoles/build_speakers.py` (`Data/speakers.txt`) | CC BY 4.0 |
| [Glyssen](https://github.com/sillsdev/Glyssen) (`CharacterVerse.txt`), Copyright (c) 2014-2020 SIL LSDev and Faith Comes By Hearing | Who speaks in which verse, in the same file | MIT |
| Gospel parallels for the synopsis | Compiled for this program | MIT (with the program) |
| Names of well-known passages (`src/BibleStudy.Core/Data/passages.txt`) | Compiled for this program | MIT (with the program) |
| [eBible.org](https://ebible.org/eng-web/audio/) – World English Bible audio, read by Winfred W. Henson | Audio Bible (chapter recordings, played on request) | Public domain |
| [Piper](https://github.com/rhasspy/piper) and its voices (Thorsten, LJ Speech, Cori, Bryce, John, Norman, Alba, Kristin, Joe, Sam, DaveFX, Claude, Ald, SIWIS, Gilles, Denis, Dmitri) | Natural voice for reading aloud (downloaded only when chosen; Piper itself bundles eSpeak NG, GPL-3.0, which stays a separate downloaded program) | MIT; voices CC0 / public domain / Unlicense / Apache-2.0 / CC BY 4.0 |
| [paraphrase-multilingual-MiniLM-L12-v2](https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2) (Sentence-Transformers, UKP Lab) | Language model of the search in your own words: cut down to the word pieces of a few languages and stored in one-byte numbers by `tools/MeaningSearch/build_pack.py`; downloaded once on request | Apache-2.0 |
| World English Bible, Berean Standard Bible, Luther 1912, Textbibel 1899, Louis Segond 1910, Reina-Valera 1909, Синодальный перевод, via bible.helloao.org | The meaning of each verse as numbers for that search (no text is contained) | Public domain |
| Reading plans, topic search | Generated by the program from the user's own texts | — |
| Verse counts of the SWORD versifications (KJV, Luther, NRSV, Catholic, Synodal …), as defined by the [SWORD project](https://crosswire.org/sword/) (CrossWire) and taken from [pysword](https://gitlab.com/tgc-dk/pysword) | Finding the verses in SWORD modules the user imports (`Data/sword_versifications.txt`) | Factual data (verse counts per chapter) |
| Names of the books of the Bible and common words of about 1,200 languages, made by `tools/BibleNames/generate.py` from [bible.helloao.org](https://bible.helloao.org) (names of books and word counts only, no text of a Bible), [bible-passage-reference-parser](https://github.com/openbibleinfo/Bible-Passage-Reference-Parser) (ways to write book names) and [stopwords-iso](https://github.com/stopwords-iso/stopwords-iso) | Recognising books and the language when the user imports a Bible (`Data/bible_names.tsv.gz`, `Data/bible_words.tsv.gz`) | Factual data; the two npm packages: MIT |

## Libraries and fonts

| Component | License |
|---|---|
| Avalonia UI 12 (incl. Avalonia.Controls.ColorPicker) | MIT |
| Inter font (Avalonia.Fonts.Inter) | SIL OFL 1.1 |
| Noto fonts for Hebrew, Arabic, Devanagari, symbols and emoji, partly cut down to the needed characters (Copyright The Noto Project Authors, github.com/notofonts; browser version only) | SIL OFL 1.1 |
| Crimson Text (Copyright 2010 The Crimson Text Project Authors, github.com/skosch/Crimson-Text) | SIL OFL 1.1 |
| Literata (github.com/googlefonts/literata), Source Serif 4 (github.com/adobe-fonts/source-serif), EB Garamond (github.com/octaviopardo/EBGaramond12), Lora (github.com/cyrealtype/Lora-Cyrillic, Reserved Font Name "Lora") | SIL OFL 1.1 |
| Microsoft.Data.Sqlite, Microsoft.Extensions.Hosting, System.Speech | MIT |
| ModelContextProtocol C# SDK | MIT / Apache-2.0 |
| UglyToad.PdfPig (reading text from PDF files the user imports) | Apache-2.0 |
| PDFtoImage (showing the pages of PDF files in the materials tab) | MIT |
| QRCoder (the QR code that takes the phones into a live Bible study) | MIT |
| LiquidGlassAvaloniaUI (KaranocaVe; the liquid glass of the optional "Glassy Look", vendored in src/BibleStudy.App/ThirdParty/LiquidGlass) | MIT |
| PDFium (Google, built by bblanchon/pdfium-binaries; draws the PDF pages) | BSD-3-Clause / Apache-2.0 |

## User-imported files

Translations that the user imports from their own files (for example a private Elberfelder CSV) stay on the user's computer,
are marked as "local import, private use only", and are never uploaded or redistributed by the program.
The same holds for commentaries the user reads in (e-Sword, MySword, MyBible, theWord, SWORD, OSIS, or documents exported from
Logos and other programs). Protected files (Logos resources, locked SWORD modules, encrypted modules) are not read, and BibleStudy
removes no copy protection.

## Names

"Obsidian" and other product names belong to their owners. BibleStudy is not affiliated with them.
