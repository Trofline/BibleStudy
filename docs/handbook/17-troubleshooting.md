# 17. Troubleshooting and Frequently Asked Questions

## 17.1 Problems at Startup

**Windows warns about the installer (SmartScreen).** The installer isn't signed, because code signing isn't in the budget for free software. Compare the file's checksum with `SHA256SUMS.txt` from the release. Click "More info → Run anyway" and it will start.

**macOS blocks the program.** BibleStudy is not registered with Apple. Try to open it once, then choose *System Settings → Privacy & Security → Open Anyway*. If it says "is damaged", take the ZIP instead of the `.dmg` and run `Start-BibleStudy.command` as described in `README-macOS.txt`.

**Linux won't start.** Read `README-Linux.txt` in the package. Please report problems as a ticket (Feedback button).

**The program shows only a white window or crashes.** *Settings → Help and feedback → Last error* tells you what was logged. Attach that to a ticket.

**A new version causes trouble.** *Settings → Updates → Install another version …* goes back to an older one; your data is backed up first. If a new version does not start at all, the old one comes back by itself.

## 17.2 Texts Are Missing or Won't Load

**A translation won't load.** You need an internet connection the first time you open it. After that, it's kept in the cache. To work without a network: *Make available offline*.

**No Strong's numbers.** Only some translations include them (for example KJV). Choose one of those, or use the plugin *Add Strong's numbers* (estimated, no guarantee of accuracy).

**Dictionary unavailable.** The dictionaries are loaded on demand; without a connection, a message appears there giving the reason.

## 17.3 Using the Program

**I can't find a button or a tab.** Simple mode is probably on. *Show all features* at the top (on a phone under *More*) brings everything back (see [Chapter 1.7](01-getting-started.md)).

**"Explain word" is greyed out.** First mark a single word (or two) in the text, then right-click.

**A shortcut does nothing.** Check in Settings whether it has been reassigned. Ctrl+B in the editor makes text bold, not the bar.

**It moves too much, or it stutters.** *Settings → Look → Reduced motion* makes all animations half as strong; animations, Glassy Look and living landscapes can also be switched off one by one.

**My parallel columns have colors that are too similar.** Change them under *Colors …* in the *Column view* (button with the sliders) ([Chapter 2.5](02-reading.md)).

**The bar is too crowded.** Switch on *simple mode* in the settings, or move rarely used views into their own windows.

## 17.4 Data

**I deleted something.** Look first in the **trash** (bottom of the Explorer tree): deleted items stay there for 30 days. An older text of a note or a document is under *Earlier versions …*. Otherwise look in the automatic backups (*Settings → Backup*) and import the ZIP as a new vault.

**I want to take my data to another computer.** The easiest way is syncing (see [Chapter 19.3](19-phone.md)). Or use *Export …* on the old device and *Import …* on the new one; or copy the `Data` folder of the portable version.

**Where is my data?** See [Chapter 1.3](01-getting-started.md).

## 17.5 Studying Together

See [Chapter 10.4](10-studying-together.md).

## 17.6 Plugins

**The plugin doesn't appear.** The folder is in the wrong place or `plugin.json` is missing: *Open plugin folder*, check the folder, *Reload*.

**The plugin asks for permission again.** This is intentional: if its `plugin.json` has changed, you have to allow it again.

## 17.7 Questions and Answers

**Is the program really free?** Yes, MIT license, no ads and no account.

**Who is behind it?** A single developer; contributions are welcome (pull request, agreeing to the MIT license). Please only add data with a clear, free license.

**Why are modern German translations like Luther 2017, Elberfelder or Schlachter missing?** They are protected by copyright. The program only loads texts that their source offers for free use. If you own a file, you can import it yourself for private use (see [Chapter 13.8](13-settings.md)).

**Can I use several windows side by side?** Yes: drag views out of the bar, also onto a second monitor. Save it as a layout.

**Where do I report a bug?** Feedback button at the top, or directly on GitHub as a ticket.

**Where can I see what's new?** Click the version number in the footer (Patch notes).
