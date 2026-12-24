# Release notes

One file per version: `<version>.md` with a German section (`## Neu in <version>`) and an English one (`## New in <version>`).
`publish-release.ps1` uses the file as the text of the GitHub release, and the program shows it in the patch notes.

## Kind labels (always use them)

Every item starts with a label in the form `**[Label]**`, so users see at a glance what an update is about.
The program shows the label as a colored tag. The first line of each section says which kinds the update contains.

| Deutsch | English | When | Color |
|---|---|---|---|
| `**[Neues Feature]**` | `**[New feature]**` | a bigger new function | green |
| `**[Mini-Feature]**` | `**[Mini feature]**` | a small addition or convenience | blue |
| `**[Verbesserung]**` | `**[Improvement]**` | something that existed got better or faster | purple |
| `**[Fehler behoben]**` | `**[Bug fix]**` | a defect is fixed | orange |
| `**[Hotfix]**` | `**[Hotfix]**` | an urgent fix released right after a version | red |
| `**[Sicherheit]**` | `**[Security]**` | a security or privacy change | crimson |

Example:

```
## Neu in 1.5.2
**Art dieses Updates:** Mini-Feature, Verbesserung
- **[Mini-Feature]** **Klick auf markierte Wörter:** …
- **[Verbesserung]** **Updatesuche:** …
```

## Keep bug fixes short

Features and improvements get a real explanation. A `[Fehler behoben]` / `[Hotfix]` item is only one short line
saying what now works (e.g. "Kapitel-Pfeile bleiben am Anfang und Ende der Bibel stehen"), without describing the defect or its cause.

Since 1.6.9 the notes are written in English only (one `## New in <version>` section); the program shows them to all languages.

## Bugfix updates (fixes without a new release)

A fix can reach everybody between two releases, without the new features that already wait on main:

1. The pull request goes to `main` as usual and gets the label `bugfix`. A line `Bugfix: <what works now>` in its description is
   what users read; without one it is the title. Only for defects that the last release has, too.
2. After the merge the workflow **Bugfix update** puts the fix onto the branch `bugfixes`: the last full release plus its fixes (the pool).
   Its summary lists what is in the pool. Nothing is published yet.
3. **Actions → Bugfix update → Run workflow** tests, builds and publishes the pool as `<release>.<n>` (2.0.1.1, 2.0.1.2 …). Windows, Linux
   and macOS get it as a normal update, also copies that are installed already. The next full release has all of it, and the pool starts
   again from there by itself.

If a fix builds on something the release does not have, it is left out and the run after the merge fails with its number. Put it into the pool by
hand: branch off `bugfixes`, adapt the fix, and open a pull request against `bugfixes` whose commit message has the lines
`Bugfix-Note: <what works now>` and `Bugfix-PR: #<number of the original pull request>`. Or remove the label: it then comes with the next release.

To take a fix out again, revert its commit on `bugfixes` with a pull request.

Phones do not get it by themselves. Android: build the APK from the tag `v2.0.1.1` on the computer with the key and add it to that release as
`BibleStudy-Android-2.0.1.1.apk`. iPhone: run **iPhone app (IPA)** with that tag, then add the version to `docs/sidestore.json`.
