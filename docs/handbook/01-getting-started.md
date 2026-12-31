# 1. Getting Started

This chapter takes you from the download to the first Bible passage you read. If you already know the program, skip ahead to [Chapter 2](02-reading.md).

## 1.1 What BibleStudy Is

BibleStudy is a free, open-source Bible study program for Windows, Linux, macOS, Android and iPhone. It is written in C# with .NET 10 and Avalonia and is released under the MIT license. With it you can

- read, compare, and search the Bible in many free translations,
- view the original text (Hebrew and Greek) word by word, with Strong's numbers, morphology, and syntax,
- keep your own notes, highlights, bookmarks, documents, to-dos, and prayers,
- prepare sermons,
- explore cross-references as graphs, on the map, in a timeline, and as a family tree,
- write your own translation from the original text,
- arrange verses, notes and pictures freely on a canvas,
- study together with up to five people and keep your devices in sync,
- use an AI assistant (Claude, Gemini, ChatGPT or a local Ollama model) if you like.

The guiding principle is **Scripture alone**: the Bible text comes first. BibleStudy brings **no commentaries**; if you like, you read in your own (see [Chapter 4.17](04-original-text-word-study.md)).

**The program contains no Bible texts.** Translations, dictionaries, and data are downloaded once from their original source after the setup (with a progress page) and are then kept in the cache on your computer. You can see the license and origin in the footer and under *Settings → Sources and licenses*.

## 1.2 Installation

Download the right file from [Releases](https://github.com/Trofline/BibleStudy/releases):

| File | Purpose |
|---|---|
| `BibleStudy-Setup-x.y.z.exe` | Windows installer without administrator rights, with uninstaller and automatic updates |
| `BibleStudy-Portable-x.y.z.zip` | Windows portable: extract and start. All data is stored in the `Data` folder next to it |
| `BibleStudy-Linux-x64-x.y.z.tar.gz` | Linux |
| `BibleStudy-macOS-arm64-x.y.z.dmg` / `BibleStudy-macOS-x64-x.y.z.dmg` | macOS disk image (Apple chip / Intel) |
| `BibleStudy-macOS-arm64-x.y.z.zip` / `BibleStudy-macOS-x64-x.y.z.zip` | macOS as a ZIP with a set-up script |
| `BibleStudy-Android-x.y.z.apk` | Android |
| `BibleStudy-iOS-x.y.z.ipa` | iPhone, installed through SideStore (see [Chapter 19](19-phone.md)) |
| `SHA256SUMS.txt` | Checksums to verify your download |

Notes:

- **Mac:** open the `.dmg` and drag BibleStudy into *Applications*. The program is not registered with Apple (that costs money every year), so macOS blocks it the first time: then choose *System Settings → Privacy & Security → Open Anyway*. If that does not help, take the ZIP; its `README-macOS.txt` explains the set-up with `Start-BibleStudy.command`.
- **Linux:** the package comes with a `README-Linux.txt`. Linux and macOS have been tried on fewer computers than Windows, so reports are welcome.
- The Windows installer is not signed, so Windows (SmartScreen) may show a warning. This is normal for free software without a certificate; you can compare the checksum from `SHA256SUMS.txt` with that of your file.

### Without installing: BibleStudy in the browser

At [trofline.github.io/BibleStudy/web](https://trofline.github.io/BibleStudy/web/) the same program runs in the browser, on the computer and on the phone. It is meant for a first look: the installed app is much faster, looks better and has more features.

- **The first start** loads the whole program (about 27 MB) and takes a while. After that it comes from the browser's memory.
- **Slower than the app:** opening big things takes longer. A 3D place can need several minutes until you can walk through it.
- **Only the installed app can:** keep AI keys (in the browser they are gone when you close the page), find other devices in your home network, make automatic backups and be controlled by other programs. Very large downloads, such as the one for searching in your own words, do not come by themselves.
- **Your entries** stay in that browser. Clearing the browser data deletes them, and Safari may delete them after a week without a visit. Save a backup in the settings now and then.
- **One tab at a time:** a second tab with BibleStudy only tells you that it is already open.

#### The small version

For slow connections and old devices there is a small version at [trofline.github.io/BibleStudy/app](https://trofline.github.io/BibleStudy/app/). It keeps its own notes, separate from the ones above:

- **It can:** read in all free translations, show two side by side, search a whole translation (it is loaded once for that), show the original words with dictionary, cross-references, people and places, and keep highlights, bookmarks and notes. Chapters you have opened also come up without internet.
- **It cannot do:** everything else, for example vaults with documents, word study across the whole Bible, graphs, map, sermons, plans, studying together, syncing, AI, plugins and your own imported Bibles.
- **Your entries** stay in that browser and are not synced. Clearing the browser data deletes them, and Safari may delete them after a week without a visit, so save a backup under *My notes* now and then.
- **Taking your notes into the app:** *My notes → Notes for the app* saves a ZIP. Unpack it and choose *Settings → Vaults → Read in a Markdown folder* in the program. Every note lands at its verse. Highlights and bookmarks do not come along.

## 1.3 Where Your Data Lives

Your data is kept separate from the program:

- **Installed:** `%LOCALAPPDATA%\BibleStudy`
- **Portable:** the `Data` folder next to the program

Updates and reinstallations never touch this folder. Before every update, the program creates a backup. When you uninstall, you are always asked whether the data should be kept.

The data folder contains, among other things:

- the **vaults** (your folders with highlights, notes, documents …), each a single file,
- the **settings** (a JSON file),
- the **cache** with downloaded translations and dictionaries,
- backups and plugins.

## 1.4 The First Start

On first start, the program asks you to agree to short terms of use. Then a short **introduction** shows with moving pictures what BibleStudy can do; you can skip it and watch it again later (*Help → Watch the introduction*). After that come seven short steps, each of which can be skipped and changed later in the settings:

1. **Language** of the program.
2. **How much do you want to see?** *Simple* shows only the essentials (recommended), *All features* shows everything (see 1.7).
3. **Accent color.**
4. **Landscapes** behind the chapter heading and on the start page, or a plain look.
5. **Translation** to read.
6. **Load data now**, so that you do not have to wait later.
7. **Report errors automatically?** Off unless you tick it; no personal data is sent (see [Chapter 15.4](15-backup-privacy.md)).

After the setup the page **Getting everything ready** appears: BibleStudy loads once what you will need later, namely the chosen translation with its search (also the one in your own words), cross references, dictionaries, original text, syntax and the map. That is about 900 MB on a computer and about 400 MB on a phone. The translation comes first; with **Start reading** you go on right away and the rest loads in the background (on a computer the footer shows how far it is, on a phone *More* does). If it breaks off, it goes on later where it stopped. A phone asks before it uses mobile data for this. After an update the page only comes when something bigger is new. If you do not want this, untick *Load everything now* in the setup.

Then you see the **Home** page with all the books of the Bible (see [Chapter 2.2](02-reading.md)). Click a book to see its chapters, and click a chapter to open it.

Another translation is loaded chapter by chapter as soon as you open it, and is complete after the next start (see [Chapter 13](13-settings.md)).

### The Tours

On the **Help** tab (right sidebar) you find several ways to get to know the program:

- **All features** is the big collection: every feature of the program, from the timer to your own translation. Type what you are looking for in the search field at the top and click a feature: you read how to use it, where to find it and which keys it has. **Open** takes you straight there.
- **Start tour** shows the most important buttons in two minutes. The button or area currently being explained is **outlined in red**, so it is clear what the text refers to.
- The **Deep tour** goes through the program step by step with a real example (John 3:16). You do every step yourself, can stop at any time and go on later where you were.
- The **Quiz** asks how well you know BibleStudy.

## 1.5 The Interface at a Glance

In simple mode (1.7) you see only a part of these buttons.

### Top Bar

- **Arrows and house:** back to the previous passage (Alt+←, a right click lists the last places), forward again (Alt+→), **Home** with all books (Alt+Home).
- **Language, Translation, Book, Chapter** and the ◀ ▶ arrows for paging.
- **Go to …** (Ctrl+K): one field for Bible passages, search, and commands.
- **Vault:** shows the active folder; click to switch.
- On the right: marks of all vaults, **split view**, **To-dos**, **Feedback** (report bugs, suggest ideas, see replies), **Keyboard shortcuts**, **Layouts**, **Settings**, light or dark, side panel on or off, and the window buttons.

On a **Mac** the window buttons are at the top left as usual, and all important commands are in the menu bar as well (File, Edit, View, Go, Tools, Window, Help).

### Toolbar Above the Text

- **Read** marks the chapter as read.
- **Cross-references** shows them in the text and as threads beside it.
- **Views** opens Graph, Map, Timeline, Family tree, Presentation, My translation, Canvas and Flow of thought, and under *Discover* the Bible globe, From Adam to Jesus, My artwork and Places in 3D.
- **Parallel** adds further translations, **Word study** makes words with a Strong's number clickable.
- **Listen** reads aloud or plays the audio Bible.
- **Highlight** holds the colors, quick marking and bookmarks.
- **A− / A+** changes the font size.

When the window is wide enough, Report, Pericope, Sentence diagram, Statistics and By heart stand here too.

### Reading Area and Right Sidebar

The Bible text is in the middle. On the right is the **sidebar** with these groups:

| Group | Contains |
|---|---|
| **Search** | text search |
| **Verse** | Overview, Original text, Word, Cross-references, Occurrences |
| **Notes** | Notes, Bookmarks |
| **Explorer** | Explorer, Quick Editor |
| **Documents** | your own texts |
| **Material** | Materials, Live, Read roles, Archive |
| **Planning** | Reading list, To-dos, Prayers, Reading plans, Memorize, Sermon, Statistics |
| **Together** | Study together |
| **AI** | the AI assistant |
| **Study** | Pericope, Sentence diagram, Analysis, Synopsis |
| **Learn** | Strong's dictionary, Languages |
| **Options** | Settings |
| **Help** | Help, Documentation, Measures & info |

*Books* (Bible dictionary and your own commentaries) opens with the **+** of the tab strip, from the search field and from names in the text. Clicking an icon shows the group's views as pills; below them, a sentence explains what the selected view is for. With Ctrl+B you hide the whole sidebar, and you drag its edge to change its width.

You can drag any view out of the sidebar or move it into its **own window** with the ⧉ button (Ctrl+Shift+O), even onto a second monitor.

### Footer

On the left is the status message; on the right are the update status and the version number (clicking it shows the patch notes). The license of the selected translation is also shown here.

## 1.6 Quick Access to Everything: Ctrl+K

**Ctrl+K** (or a click on **Go to …**) opens the **command palette** in the middle of the window. It understands:

- Bible passages ("Rom 8:28", "John 15:11; 16:24", "Matt 14:13-21"),
- books,
- all commands of the program, with their shortcuts (for example "Switch theme"),
- your documents, notes, prayers,
- Strong's numbers, people, and places,
- free words: then the text search starts.

Results appear as you type, and what you used last is at the top. Word order and accents do not matter, and the first letters of the words are enough. Arrow keys select, Enter opens. On a phone it is under *More → Go to and commands*.

## 1.7 Simple Mode

A new installation starts in **simple mode**. It shows only the essentials: reading, listening, highlighting, search, the verse overview, notes and bookmarks, the Explorer, reading plans, settings and help. Everything else, for example original text, graphs, documents and studying together, is hidden.

- **Show everything:** the button **Show all features** at the top (on a phone under *More*).
- **Back to simple mode:** the switch *Simple mode: show only the essentials* at the top of the settings, on a phone under *More*, on a Mac also in the *View* menu.

Nothing is lost in the process: your data stays, and your choice is remembered. **This manual describes the program with all features.** If you cannot find a button, simple mode is probably on.

## 1.8 The Program's Language

The interface is available in German, English, Spanish, French, and Russian. The translations were made by AI, and corrections are welcome. You can add another language yourself (see [Chapter 13](13-settings.md), section "Custom language").

## 1.9 When Something Doesn't Work

See [Chapter 17](17-troubleshooting.md). You can report a bug via the feedback icon at the top: a small form sends it, no account needed. Only what you write there is sent, plus the program version and system.
