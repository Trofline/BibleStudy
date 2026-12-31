# 15. Vaults, Backup and Privacy

## 15.1 What a vault is

A **vault** is a single file (SQLite) holding everything personal in a study project:

- Highlights (with folders, tags, categories),
- Notes and bookmarks,
- Documents (including sermons),
- Reading list, to-dos, prayers,
- Memory verses, your own cross-references, reading paths, canvases, flows of thought.

What you have **read** is not tied to a vault: it counts for all vaults together.

You can keep several vaults, for example "Sermon" and "Private", and switch between them with the vault button at the top. This is the best way to keep things separate.

## 15.2 Backup

### Automatic

*Settings → Backup*: **Daily, Weekly or Monthly**; the destination is a folder of your choice. Before every update and before deleting a vault, the program also creates a backup on its own.

**Cleaning up:** of the backups before updates, only the 3 newest are kept. Others can take a lot of space: *Settings → Backup → Clean up backups* lists all backups with date, kind (for example “Before the update to 1.5.2”) and size. Check what can go, or choose “All but the 3 newest”; deleting asks first and is permanent.

### Manual

- **Back up now** creates a ZIP with all your data.
- **Export …** writes only the active vault, along with its settings, as a ZIP.

### Bringing it back

**Import …** creates a **new vault** from an export ZIP; your existing one stays untouched.

### Multiple devices

PC and phone keep each other up to date with the built-in **sync** (see [Chapter 19.3](19-phone.md)). That is the easiest way and needs no account.

If you prefer to carry **backups** between computers yourself, put them in a Syncthing or cloud folder. **Never sync the live data folder**, as this can corrupt files.

## 15.3 Safe storage

The program writes files **atomically**: first a temporary file is created, which then takes the place of the old one. A crash in the middle of saving therefore never leaves a half-written file behind. If the settings ever become unreadable or locked, the old file is kept instead of being overwritten.

## 15.4 Privacy

The full privacy policy is at [trofline.github.io/BibleStudy/privacy.html](https://trofline.github.io/BibleStudy/privacy.html). In short:

- **No account, no sign-in, no analytics of what you do.** For updates and messages to everybody the program only reads from GitHub.
- The program contains no Bible texts; it downloads them from their original sources when you need them. The same goes for the audio Bible (eBible.org): a chapter is only downloaded when you want to hear it.
- Your notes, documents and highlights stay on your devices unless you send them yourself (sync, Study together, export).
- **Syncing over the internet** (on by default, *Settings → Sync*): each device leaves a copy of its vaults and settings (and of the translations and commentaries you imported) on the BibleStudy server at Cloudflare, **encrypted on the device** with your pairing code. The server cannot read it; it is used **only for syncing**. At most 50 MB; deleted 90 days after the last use, or at once with *Delete my data from the server*. A **recovery code** brings your data back to a new device if all are lost; whoever has it (or the pairing code) can read your synced data, so keep it private.
- **AI:** With Claude Code, Gemini CLI or Codex your question (with the files you attach) goes to that provider through your own sign-in; with your **own API key** it goes directly from your device to Anthropic, Google or OpenAI. With **Ollama** or the **phone's built-in AI** (Apple Intelligence, Gemini Nano), your question stays on the device. (On Android, Google's ML Kit reports technical usage data to Google, never your texts.)
- **Feedback:** A report from the form becomes a **public** ticket on GitHub, with program version and system (and the last error only if you tick it). No name or e-mail is sent. Under **My feedback** (bug symbol at the top or Settings → Help and feedback, on a phone under “More”) you see where your reports stand (sent, open, done) and my replies; when a new one comes, the app shows a notice at the start. For this the ticket only carries a one-way hash of a random code that stays on your device.
- **Automatic error reports** (off until you tick them, *Settings → Help and feedback*): the kind of error, the place in the program, the buttons used last, version and system go through the BibleStudy server to a private list of the developer at GitHub, which nobody else can read. Never your notes, texts, search words, file names or your name, and not the message text of an error either. *Show sent error reports …* shows every report word for word. The server deletes them at the latest 90 days after the error last occurred; the entry in the private list stays until the developer deletes it.
- **Study together:** In the same network the other person sees your internet address. With a room code the relay passes on only end-to-end encrypted messages and stores nothing.

## 15.5 Uninstalling

When you remove the program, it always asks whether **your data should stay**. Without the checkmark, vaults and settings are kept.

## 15.6 Liability

BibleStudy is free software provided **without warranty** (see the MIT license). Third-party content (translations, commentaries, data), your own imports, and anything you share are your responsibility.
