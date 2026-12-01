# BibleStudy relay

The small server that lets people **study together across different networks** (the "room code" in *Study together*).
Up to five BibleStudy programs meet in a room and the relay passes their messages on.

It is also the **mailbox of the device sync over the internet**: the devices of one sync group (same pairing code) leave a sealed copy
of each vault in a box, so phone and PC get each other's state even when they are never in the same Wi-Fi and never on at the same time.
The program looks there when it starts or comes to the front (takes over what the others left) and when it closes or goes to the
background (leaves what is new).

## Why it is safe

- **It cannot read anything.** Every program seals its messages end to end (ECDH key agreement mixed with the room code, AES-GCM).
  The relay only sees sealed bytes.
- **It does not learn the room code.** Rooms are named by a SHA-256 hash of the code.
- **Rooms store nothing.** No logs of content; a room exists only while people are in it.
- **Sync boxes store only sealed copies.** The program encrypts each vault and its name with a key made from the pairing code
  (AES-GCM) before it leaves the device; the box is named by a hash of the code. A box holds at most 50 MB and is deleted
  90 days after it was last used.
- **Recovery codes stay secret too.** A recovery code (32 letters, written down by the person) opens the pairing code again on a new
  device. The relay keeps the pairing code sealed with a key from the recovery code, in a slot named by a hash of it, so it learns
  neither code. A new recovery code deletes the old slot; deleting a box (new pairing code after a lost device) or its 90-day expiry
  deletes the slot with it.
- **It holds no secrets.** There is no password or key in the app or in this folder. Deploying needs a Cloudflare login on the
  computer that deploys, and nothing of that login ever goes into the app or the repository.
- **Limits against misuse:** at most five people per room, at most 256 KB per message, people who vanish are removed after about a minute.
- **No bill by surprise:** on the free Workers plan, Cloudflare simply refuses requests for the rest of the day once the daily limit is
  reached. There is no credit card on the free plan.

## Deploy (free Cloudflare account)

You need Node.js 20 or newer.

```
cd relay
npm install
npx wrangler login      # opens the browser once to sign in to Cloudflare
npx wrangler deploy
```

On Windows PowerShell, write `npx.cmd` instead of `npx` if scripts are blocked.

```
```

`wrangler deploy` prints the address (the built-in one is `https://biblestudy-relay.troflineblack.workers.dev`), for example `https://biblestudy-relay.<your-name>.workers.dev`.
That address (as `wss://…`) is the built-in relay in `src/BibleStudy.App/MainWindow.Collab.cs` (`DefaultCollabServer`);
anyone else can enter their own under *Study together → Own relay server (optional)*.

Check it: opening the address in a browser shows `BibleStudy relay: ok`.

## Test locally

```
npx wrangler dev                  # starts it on http://127.0.0.1:8787
node test/relay.test.mjs          # in a second window
node test/box.test.mjs            # the sync boxes
node test/recovery.test.mjs       # the recovery codes
```

The program's own tests can use the local relay too: `BIBLESTUDY_TEST_RELAY=http://127.0.0.1:8787 dotnet test --filter RelayCloud`.

## Protocol

See the comment at the top of `src/index.js`. In short: `GET /r/<64 hex letters>` as a WebSocket; the relay numbers the people of a
room and says `hello`, `join`, `left` and `full` in text; binary messages start with the number of the person they are for (0 = all),
which the relay replaces with the number of the sender.

Sync boxes: `GET /s/<64 hex letters>` lists the files, `GET` / `PUT /s/<box>/f/<device>/<file>` reads or stores one, `DELETE /s/<box>`
deletes the whole box. Recovery codes: `GET` / `PUT /s/<box>/recovery` and `GET` / `PUT /k/<slot>` (see the comment at the top of `src/index.js`).

## Free plan in numbers (checked November 2026)

Durable Objects on the free plan: 100,000 requests a day (reset at 00:00 UTC). Incoming WebSocket messages count 20 to one request,
**whatever their size**; outgoing messages and pings are free, and a room that waits between messages is not billed for time. So the relay
manages about 2 million incoming messages a day, for all rooms together.

BibleStudy gathers what it sends for 100 ms into one message (cut into pieces of 200 KB), so one person sends about 10 a second while
active, camera included: the camera goes as a video stream (H.264), and even Full HD at 60 pictures a second fits in one message per
100 ms. Two people with camera, voice and pointer are about 76,000 messages an hour, so the daily limit holds for about 25 hours of such
a session. (Single JPEG pictures, as before, would split a Full HD batch into 4 or 5 pieces: about 6 hours.)

The sync boxes are plain requests (one each): a look with nothing new is one request, and each vault that changed one more. With a
look at every start and every close that is a few dozen requests a day per person. They use the storage of SQLite-backed Durable
Objects, which the free plan includes (5 GB for the whole account, so about a hundred full boxes); no R2 and no credit card.
