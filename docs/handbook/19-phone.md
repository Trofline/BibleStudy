# 19. On the phone (Android and iPhone)

BibleStudy also runs on your phone, with the same vaults, marks, notes and documents as on the PC. Both phone versions are **beta**: please report what does not work.

## 19.1 Installing on the iPhone (without a paid Apple account)

This works with **SideStore**. It signs the app with your own free Apple ID and renews it by itself afterwards. You need a computer (Windows or Mac) and a cable **once**. All in all it takes about 15 minutes.

> **Don't worry:** **Developer Mode** is an official Apple switch. It only lets apps run that you installed yourself. Passcode, Face ID, Find My and iOS updates stay on, the iPhone is not "jailbroken", and you can switch it off again at any time. "Trust your own Apple ID" means you trust yourself. LocalDevVPN runs only on the iPhone and sends no data to the internet.

1. **Put SideStore on the iPhone (about 4 min).** On Windows install *Apple Devices* (Microsoft Store) or iTunes (not needed on a Mac), then open the program *iloader* and connect the iPhone with the cable. If the iPhone asks **"Trust This Computer?"**: tap **Trust** and enter your passcode. In iloader sign in with your Apple ID, scroll down a little in the list and install the **normal version** of **SideStore** (not Nightly or Beta). If SideStore later says the pairing file is missing: in iloader click **Manage Pairing File** at the bottom and place it for SideStore.
2. **Trust your own Apple ID (1 min).** Otherwise SideStore will not start ("Untrusted Developer"). **Settings → General → VPN & Device Management** → under *Developer App* tap your Apple ID (email address) → **Trust "…"** → **Trust**.
3. **Turn on Developer Mode (2 min).** The switch only appears after SideStore is installed.
   1. **Settings → Privacy & Security** → all the way down → **Developer Mode** → switch on.
   2. Tap **Restart**.
   3. After the restart **"Turn On Developer Mode?"** appears: tap **Turn On** and enter your passcode.

   If the entry is missing: tap SideStore once, then it shows up. Otherwise step 1 did not finish.
4. **Install LocalDevVPN (1 min).** Get it from the App Store, open it once and **Allow** the VPN configuration. It is a VPN on the phone itself that SideStore uses to talk to the phone; it sends no data anywhere.
5. **Install BibleStudy (2 min).** Sign in to SideStore, then tap this link on the iPhone: `sidestore://source?url=https://trofline.github.io/BibleStudy/sidestore.json`. Or in SideStore → **Sources → +** → `https://trofline.github.io/BibleStudy/sidestore.json`. Then BibleStudy → **Install**. You do not download the `.ipa` file yourself; through the source SideStore fetches it from the latest release. Only if the source does not work: download the `.ipa` from the release and pick it in SideStore under **My Apps** → **+**.
   **Signing in to SideStore fails?** That is a known SideStore bug at the moment. In SideStore → **Settings** → under **User Customization** switch **On-Device Anisette** off → **Anisette Client Configuration** → **Raw JSON**. In the text field **do not delete or change anything else**, only replace `macos;` with `Mac OS X;`. Save and sign in again.
6. **Add the ready-made shortcut (3 min).** It switches the VPN on and off for SideStore and re-signs BibleStudy every 6 days. See **19.4**, also for the short check afterwards.

**If the app has expired after all:** open SideStore and tap **Refresh** at BibleStudy. Your data is kept.

**SideStore says "unable to reach the device endpoint":** SideStore cannot find the iPhone through LocalDevVPN (seen with newer versions of LocalDevVPN; your data stays). Open **LocalDevVPN** → **Disconnect** → **gear** at the top right → **Tunnel IP** `10.7.0.2/30`, **Device IP** `10.7.0.1/32` → save. **Restart the iPhone**, switch Wi-Fi on, tap **Connect** in LocalDevVPN, wait about 5 seconds, then in SideStore **My Apps** → **Refresh All**.

**Updates:** BibleStudy tells you when a new version is out. You do the update by hand in SideStore: open SideStore → pull down in **Sources** → **My Apps** → **Update** at BibleStudy.

### Limits, honestly

- A free Apple ID allows at most **3 self-signed apps** at the same time; SideStore counts as one.
- After a long time switched off, or after big iOS updates, a manual refresh may be needed once.
- Apple may restrict this method one day.
- The live Bible study only runs while the app is in the foreground.
- Claude Code, Ollama and the MCP server exist only on the PC.

## 19.2 Using it on the phone

At the bottom is a bar with five areas: **Read**, **Search**, **Tools**, **Notes** and **More**. *Tools* holds what you do with the open chapter: read, report, cross-references, *Views* (graph, map, places in 3D …), Parallel, word study, font size, highlighting, key words and listening. *Notes* holds the Explorer, Quick Editor, notes and bookmarks. *More* holds all other areas (verse, documents, planning, studying together, settings …), *Go to and commands*, vault, help and *My feedback*. A new installation starts in **simple mode**, which shows only the essentials; switch it off under *More*.

- **Swipe** left or right to turn the chapter; the page follows your finger. A tap on the **title** at the top goes to another passage.
- **Tap** selects a verse, **long press** opens the menu (on the PC: right click).
- **Several whole verses:** hold your finger on a verse number and move it down; lifting it shows the colors for all chosen verses.
- **Selecting text:** a **loupe** above your finger shows exactly where you are. Footnote marks can be tapped even if you do not hit them exactly.
- **Several entries in the Explorer:** long press on one entry (or **Select**), tick the others, then act on all of them from the bar below.
- Below the top bar an **arrow** folds the tabs and toolbar away, so there is more room for the text.
- **Split view** and several translations side by side turn the phone to landscape by themselves (Android).
- **Exporting** opens the share sheet: save to Files, send by messenger, open in another app.
- **Felt feedback:** the phone gives a short tap when you mark, save or tick something off. To switch it off: Settings → **Reading aloud and sound**.
- **Widgets on the iPhone (iOS 17 or later):** *Verse of the day* (small, wide, large) over the landscape of its book, *Continue reading* with the chapter where you stopped, and *Reading progress* with a ring for the whole Bible and the last seven days. All three also come for the lock screen. Hold your finger on the home screen → *Edit* → *Add Widget* → *BibleStudy*. Open the app once first, so they have something to show.
- **Reading aloud on the lock screen (iPhone, iOS 17 or later):** while a chapter is read aloud (audio Bible or reading voice), the iPhone shows the chapter and your reading time on the lock screen and in the Dynamic Island as soon as you leave the app. When the reading ends or pauses, or you close the app, it disappears; after a pause it comes back once you open the app and listen on. If you only read and leave the app, nothing stays behind. It needs the widget extension from 19.1 (in SideStore **Register App ID for Each Extension**). To switch it off: Settings → **Reading aloud and sound**.

## 19.3 Syncing devices (PC, Android, iPhone)

Settings → **Sync**: your vaults are kept in step between your own devices, **with no account**. On the same Wi-Fi the devices talk directly; on the go (on by default) they go through an **encrypted mailbox on the BibleStudy server** that only your devices can read, so the phone gets your latest marks even when the PC is off. Details and how to delete it: [Chapter 15.4](15-backup-privacy.md#154-privacy).

1. On the first device (best the PC) choose **Set up syncing**. **Show code** reveals the **QR code** and a code of 26 characters. Both are covered otherwise and disappear again after two minutes or when you leave the page. **Keep them secret:** whoever has them (even as a photo) sees all your verses, highlights and notes and can change them.
2. On the second device open BibleStudy once, then scan the QR code with the **camera app** (BibleStudy opens and pairs). Or click **Copy code** on the PC, send the link to the phone and paste it under **Code from another device**.
3. As soon as the devices reach each other, a small green notice **"Connected to …"** appears at the bottom, and once everything is transferred **"Synced with …"**: then you can close the app on the phone. From then on you never pair again. The notices go away by themselves; a tap or a swipe to the side closes them at once.

**How it runs afterwards:** when both apps are open on the **same Wi-Fi** they sync by themselves: at start, when the app comes to the front again, a few seconds after every change and otherwise every 20 seconds. The PC sends its last changes when it closes, but only to a phone where the app is open right then. **So: before you stop on the PC, open BibleStudy on the phone for a moment** and wait for "Synced with …". To sync at once use **Sync**: on the PC at the bottom next to the version number, on the phone at the top of the **Tools** menu.

**Nothing gets lost:** if you marked on both devices apart, both have all the marks afterwards. If something changed on one side only, that side wins. If the same note was changed differently on both, both versions are kept. Deletions travel along, into the trash on the other device. A new or empty device never deletes anything. Synced are marks, notes, documents, bookmarks, tasks, prayer requests, reading progress, the reading plan, memory verses, vocabulary, and categories, colors and saved searches. Your **settings** (look, font, favourite translations, languages you added …) and the **translations and commentaries you imported** travel along too; the latter can be switched off with *Also transfer imported translations and commentaries*. If a setting was changed on both, the later change counts. What belongs to one device only stays there: windows and layouts, folders, microphone and camera, audio volume, the strength of the animations, automatic updates and which vault is open. Your marks in the files of the materials folder travel along as well: they appear when the same file lies on the other device.

**Imported Bibles, old and new:** a Bible you read in anew on one device (after an update of the import, or by hand) takes the place of the older copy **of the same name** on the others, with your highlights and notes kept. For this, all devices need the current version of BibleStudy.

**Files of the materials:** switch on *Files of the materials* and the PDFs, Word files and pictures of your materials folder come to your other devices too, in both directions. It is off at first, because such a folder can be large; switching it on once applies to all devices. This works only on the **same Wi-Fi** (never through the server) and up to 50 MB per file. Nothing is overwritten or deleted: only files that are missing come over, so a file you changed later under the same name does not replace the one over there.

**Recovery code and lost device:** *Create recovery code* gives you a code of 32 characters, covered until you choose **Show code**. Write it down and show it to nobody: with it your data comes back from the server, even if all devices are gone. If a device is lost, *Device lost: create a new pairing code* cuts it off and deletes what is on the server with the old code; pair your other devices again with the new one.

**Cloud folder instead of the server:** if you choose the same folder of Google Drive, OneDrive, iCloud Drive or Dropbox on all devices, they sync through it and need not be on at the same time.

**iPhone:** iOS does not let apps work in the background, so the iPhone syncs only **while BibleStudy is open**. Until then the changes simply wait on both sides. After 3 days without a sync the app reminds you. The automation below is the easiest way.

On the PC, Windows Firewall asks the first time: allow **Private networks** only. On the iPhone, iOS asks for permission for the **local network**: allow it (otherwise Settings → Privacy & Security → Local Network → BibleStudy).

## 19.4 The ready-made shortcut (iPhone)

You build nothing yourself. One ready-made shortcut does it all: the VPN goes on as soon as SideStore opens and off again when it closes. Every 6 days the iPhone re-signs BibleStudy by itself, so the 7-day limit never hits.

1. On the iPhone open in Safari: `https://trofline.github.io/BibleStudy/BibleStudy.shortcut` → **Download**.
2. Tap the download arrow at the top right → tap the file. It opens in **Shortcuts**.
3. **Add Shortcut**.

If iOS asks on the first run whether the shortcut may use the VPN: **Always Allow**. It needs **LocalDevVPN** (19.1, step 4).

**Then check it once** (Shortcuts → long press BibleStudy → **Edit**):

1. **Choose the app again:** in the actions (and in the first trigger) tap **SideStore** → search for SideStore → tap it. After the download the iPhone cannot be sure which app is meant.
2. **First trigger** "When SideStore is opened or closed": unfold it with the arrow ⌄ → switch **Automation** on.
3. **Second trigger** "At 18:00": unfold it → Event **Time of Day**, Repeat **Every 6 Days** → switch **Automation** on.
4. **A trigger is missing:** add a new one at the top: **App** → **SideStore** → *Is Opened* and *Is Closed*; or **Time of Day** → 18:00 (a time when the iPhone is usually on) → **Every 6 Days**. Then unfold it and switch **Automation** on.

In the end both triggers show **Automation** on (picture in the README).

**Optional, sync when you get home:** **Shortcuts → Automation → +** → **Wi-Fi** → choose your Wi-Fi, tick **Joins** → **Run Immediately** → action **Open App** → **BibleStudy**. The app opens for a moment and syncs with the PC (19.3).

**Updates:** iOS lets no app install another, BibleStudy neither. So BibleStudy only tells you when a new version is out; you do the update by hand in SideStore:

1. Open SideStore yourself (the button in the notice may open it too).
2. Tap **Sources** at the bottom and pull the list down once.
3. Tap **My Apps** at the bottom and tap **Update** at BibleStudy.

If no update shows yet, wait a few minutes and pull down in **Sources** again. If an app has expired anyway: open SideStore and tap **Refresh** at BibleStudy; your data stays.
