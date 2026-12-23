# 1. Getting Started

This chapter takes you from the download to the first Bible passage you read. If you already know the program, skip ahead to [Chapter 2](02-reading.md).

## 1.1 What BibleStudy Is

BibleStudy is a free, open-source Bible study program for Windows, Linux, and macOS. It is written in C# with .NET 10 and Avalonia and is released under the MIT license. With it you can

- read, compare, and search the Bible in many free translations,
- view the original text (Hebrew and Greek) word by word, with Strong's numbers, morphology, and syntax,
- keep your own notes, highlights, bookmarks, documents, to-dos, and prayers,
- prepare sermons,
- explore cross-references as graphs, on the map, in a timeline, and as a family tree,
- study together with another person, connected directly,
- use an AI assistant (Claude or a local Ollama model) if you like.

The guiding principle is **Scripture alone**: the Bible text comes first. BibleStudy brings **no commentaries**; if you like, you read in your own (see [Chapter 4.17](04-original-text-word-study.md)).

**The program contains no Bible texts.** Translations, dictionaries, and data are downloaded once from their original source after the setup (with a progress page) and are then kept in the cache on your computer. You can see the license and origin in the footer and under *Settings → Sources and licenses*.

## 1.2 Installation

Download the right file from [Releases](https://github.com/Trofline/BibleStudy/releases):

| File | Purpose |
|---|---|
| `BibleStudy-Setup-x.y.z.exe` | Windows installer without administrator rights, with uninstaller and automatic updates |
| `BibleStudy-Portable-x.y.z.zip` | Windows portable: extract and start. All data is stored in the `Data` folder next to it |
| `BibleStudy-Linux-x64-x.y.z.tar.gz` | Linux |
| `BibleStudy-macOS-arm64-x.y.z.zip` / `BibleStudy-macOS-x64-x.y.z.zip` | macOS (Apple chip / Intel) |
| `SHA256SUMS.txt` | Checksums to verify your download |

Notes:

- The Linux and macOS packages are built on Windows. So far the program has only been started on an Intel Mac; other systems are untested. The packages include instructions (`README-macOS.txt`, `README-Linux.txt`). On the Mac, you start `Start-BibleStudy.command`.
- The Windows installer is not signed, so Windows (SmartScreen) may show a warning. This is normal for free software without a certificate; you can compare the checksum from `SHA256SUMS.txt` with that of your file.

### Without installing: BibleStudy in the browser

At [trofline.github.io/BibleStudy/app](https://trofline.github.io/BibleStudy/app/) there is a small version for the browser, on the computer and on the phone:

- **It can:** read in all free translations, show two side by side, search a whole translation (it is loaded once for that), show the original words with dictionary, cross-references, people and places, and keep highlights, bookmarks and notes. Chapters you have opened also come up without internet.
- **Only the app can:** everything else, for example vaults with documents, word study across the whole Bible, graphs, map, sermons, plans, studying together, syncing, AI, plugins and your own imported Bibles.
- **Your entries** stay in that browser and are not synced. Clearing the browser data deletes them, and Safari may delete them after a week without a visit, so save a backup under *My notes* now and then.
- **Taking your notes into the app:** *My notes → Notes for the app* saves a ZIP. Unpack it and choose *Settings → My data → Read a Markdown folder …* in the program. Every note lands at its verse. Highlights and bookmarks do not come along.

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

On first start, the program asks you to agree to short terms of use. After that you see the **Home** page with all the books of the Bible. Click a book to see its chapters, and click a chapter to open it.

After the setup the page **Getting everything ready** appears: BibleStudy loads once what you will need later, namely the chosen translation with its search (also the one in your own words), cross references, dictionaries, original text, syntax and the map. That is about 900 MB on a computer and about 400 MB on a phone. The translation comes first; with **Start reading** you go on right away and the rest loads in the background (on a computer the footer shows how far it is, on a phone *More* does). If it breaks off, it goes on later where it stopped. A phone asks before it uses mobile data for this. After an update the page only comes when something bigger is new. If you do not want this, untick *Load everything now* in the setup.

Another translation is loaded chapter by chapter as soon as you open it, and is complete after the next start (see [Chapter 13](13-settings.md)).

### The Tour

On the **Help** tab (right sidebar, "More" group), the *Start tour* button starts a guided tour through the most important buttons. The button or area currently being explained is **outlined in red**, so it is clear what the text refers to.

## 1.5 The Interface at a Glance

The window consists of four areas.

### Top Bar

From left to right (some buttons only appear in Advanced mode):

- **House icon:** Home page with all books (Alt+Home).
- **Vault:** shows the active folder; click to switch.
- **Easy / Advanced:** switches between the full feature set and the streamlined interface (see 1.7).
- **To-dos:** your free-form checklist, reachable from anywhere.
- **Feedback:** report bugs, suggest ideas.
- **Keyboard shortcuts:** view and change them.
- **Layouts:** save and load window arrangements.
- **Settings:** Settings, help, info.
- **Window buttons:** minimize, maximize, close.

### Selection Row

- **Go to …** (Ctrl+K): a field for Bible passages, search, and commands.
- **Language, Translation, Book, Chapter** and the ◀ ▶ arrows for paging.

### Toolbar Above the Text

**Read**, **A− / A+** (Font size), **View**, **Graph**, **Map**, **Timeline**, **Family tree**, **Parallel**, **Word study**, **Read aloud**, **Listen**, **Highlight**, **Bookmark**.

### Reading Area and Right Sidebar

The Bible text is in the middle. On the right is the **sidebar** with the groups *Search, Verse, Books, Notes, Bookmarks, Documents, Sermon, Planning, Together, AI*, and *More*. Clicking an icon shows the group's views as pills; below them, a sentence explains what the selected view is for. With Ctrl+B you hide the whole sidebar, and you drag its edge to change its width.

You can drag any view out of the sidebar or move it into its **own window** with the ⧉ button (Ctrl+Shift+O), even onto a second monitor.

### Footer

On the left is the status message; on the right are the update status and the version number (clicking it shows the patch notes). The license of the selected translation is also shown here.

## 1.6 Quick Access to Everything: Ctrl+K

The **Go to …** field understands:

- Bible passages ("Rom 8:28", "John 15:11; 16:24", "Matt 14:13-21"),
- books,
- commands (for example "Switch theme"),
- your documents, notes, prayers,
- Strong's numbers, people, and places,
- free words: then the text search starts.

Results appear as you type. Arrow keys select, Enter opens.

## 1.7 Easy and Advanced

The *Easy / Advanced* button at the top switches between two interfaces:

- **Advanced:** everything is visible.
- **Easy:** only Reading, Search, Notes, Settings, Help, and Documentation. Buttons such as Parallel, Graph, Word study, To-dos, Feedback, and Keyboard shortcuts disappear, as does the "Verse" group.

Nothing is lost in the process, and your choice is remembered.

## 1.8 The Program's Language

The interface is available in German, English, Spanish, French, and Russian. The translations were made by AI, and corrections are welcome. You can add another language yourself (see [Chapter 13](13-settings.md), section "Custom language").

## 1.9 When Something Doesn't Work

See [Chapter 17](17-troubleshooting.md). You can report a bug via the feedback icon at the top: a small form sends it, no account needed. Only what you write there is sent, plus the program version and system.
