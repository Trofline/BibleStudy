# BibleStudy relay

The small server that lets people **study together across different networks** (the "room code" in *Study together*).
Up to five BibleStudy programs meet in a room and the relay passes their messages on.

It is also the **mailbox of the device sync over the internet**: the devices of one sync group (same pairing code) leave a sealed copy
of each vault in a box, so phone and PC get each other's state even when they are never in the same Wi-Fi and never on at the same time.
The program looks there when it starts or comes to the front (takes over what the others left) and when it closes or goes to the
background (leaves what is new).

It also takes **feedback without a GitHub account**: the program's form (bug, idea, feedback) sends the report to `POST /feedback`,
and the relay opens the issue on GitHub. See *Feedback: set up once* below. With `POST /feedback/status` the program later asks
how its own reports stand and gets the replies of the owner and maintainers ("My feedback" in the program). With `POST /feedback/reply`
the reporter answers from the program: the relay adds the text as a comment to the own issue (only with the device's secret; links shown
as plain text, no pictures or HTML, at most 2000 letters and 3 links; 10 an hour per address, 20 a day per device, 200 a day in all).
Because the comment is posted with the owner's token, GitHub sends the owner no notice: the relay adds the label `reply from app`
(create it once in the repository so it shows).

It also collects **errors the program reports by itself**, only from people who ticked that box: `POST /errors`. See *Error reports: set up once*.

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
- **The GitHub token stays in Cloudflare.** For feedback the relay needs a token that may open issues. It is a Worker *secret*
  (`wrangler secret put`), so it is neither in the app nor in this folder nor in the repository, and nobody can read it back out.
  The token can only open issues in this one repository; a report can never change code. `@names` in a report are defused so
  nobody gets pinged, and at most 5 reports an hour come from one address (kept only as a hash, for an hour), 40 a day in all.
- **"My feedback" shows nobody else's reports.** Each device makes a random secret (64 hex letters) and keeps it; the issue only
  carries a hash of it as an invisible HTML comment, which cannot be used to ask. `POST /feedback/status` takes the secret and at most
  20 issue numbers and answers only for issues whose hash matches (others count as gone), with only the comments of the owner and
  maintainers (`OWNER`, `MEMBER`, `COLLABORATOR`), never those of strangers or bots. At most 30 questions an hour from one address,
  1500 an hour in all; the same token is enough (*Issues: Read and write* includes reading).
- **Error reports hold nothing personal and are not public.** A report is made of single names of the program (kind of error, methods, source file, buttons), version and system; the relay checks each part against a strict form and refuses everything else (`src/errors.js`). It stores no address and no code of a device, only how often an error came, with which versions and systems. They are read as issues of a private repository; before it writes there, the relay asks GitHub whether the repository is private and otherwise sends nothing. In the relay an entry goes 90 days after it last came; the issues stay until you delete them. At most 20 requests an hour from one address and 3000 reports a day in all.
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

## Feedback: set up once

Without a token the relay answers `503` and the program offers the prefilled GitHub page instead, so nothing breaks before this is done.

1. On GitHub: *Settings → Developer settings → Personal access tokens → Fine-grained tokens → Generate new token*.
   Repository access: *Only select repositories* → `BibleStudy`. Permissions: *Issues: Read and write* (nothing else).
   Choose an expiry date and note it, a new token is needed then (step 2 again).
2. In `relay/`:  `npx wrangler secret put GITHUB_TOKEN`  and paste the token when asked (it is not shown and not saved anywhere else).
3. `npx wrangler deploy`
4. The labels `bug`, `enhancement` and `feedback` should exist in the repository (GitHub leaves a missing label off).

Never put the token into a file, a commit, the app or a chat.

## Error reports: set up once

1. On GitHub, create a **private** repository `BibleStudy-errors` (the name is `ERRORS_REPO` in `wrangler.toml`).
2. On GitHub, open the token of the feedback (*Settings → Developer settings → Fine-grained tokens*), *Edit*, and add `BibleStudy-errors` under
   *Only select repositories*. The token itself stays the same, so the Worker needs no new secret.
3. In `relay/`:  `npx wrangler deploy`

If you prefer a token of its own for the error reports (only `BibleStudy-errors`, *Issues: Read and write*), set it with
`npx wrangler secret put ERRORS_TOKEN`; it then goes before the other one.

The same error is one issue with a count, there about a minute after the first report and brought up to date at most once an hour; at most 20 new
issues a day (the others wait). Close an issue when the error is settled: it opens again only when a version newer than all before still has it.
Closed as *not planned* it stays closed. GitHub sends you no notice of these issues, because they are opened with your own token.

Without a token the reports wait in the relay. When GitHub refuses (token expired, repository public), the relay tries again every hour.

## Test locally

```
npx wrangler dev                  # starts it on http://127.0.0.1:8787
node test/relay.test.mjs          # in a second window
node test/box.test.mjs            # the sync boxes
node test/recovery.test.mjs       # the recovery codes
node test/feedback.test.mjs http://127.0.0.1:8787   # feedback (without a token it must answer 503)
node test/errors.test.mjs http://127.0.0.1:8787   # error reports (without the address: only the checks and the issues, with a pretended GitHub)
```

For a local test with a token, put `GITHUB_TOKEN=…` into `relay/.dev.vars` (ignored by git) and delete it afterwards.

The program's own tests can use the local relay too: `BIBLESTUDY_TEST_RELAY=http://127.0.0.1:8787 dotnet test --filter "RelayCloud|ErrorReport"`.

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
