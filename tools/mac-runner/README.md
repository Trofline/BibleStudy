# A Mac of your own for the checks

GitHub runs at most five Mac jobs at once, so the iPhone checks often wait in a queue. An own Mac can take them over.
Nothing changes until the repository variable `OWN_MAC` is set, and deleting it switches back to GitHub's Macs at once.

**This repository is public.** GitHub advises against own runners for public repositories, because a pull request can bring its own
workflow. These locks belong together:

1. GitHub: Settings → General → Features → Pull requests → **Collaborators only**.
2. GitHub: Settings → Actions → General → **Require approval for all external contributors**.
3. The Mac: a separate standard account (no administrator) that holds nothing private.
4. The Mac: `guard.sh` refuses every job that is not the owner's own work. A workflow made for it could still get around this script, so
   it is no replacement for 1 to 3.

## Setup (Intel Mac, macOS 15 or later, Xcode 26.6 at `/Applications/Xcode_26.6.app` and chosen as command line tools)

1. In your everyday account: run `prepare.sh` from this folder. It lays the runner and the lock into `/Users/Shared/mac-runner`.
2. Still there: `chmod 700 ~`, else the new account could read parts of your home folder. Turn off sleeping while on power (System
   Settings → Battery → Options).
3. Make a separate standard account and log in to it.
4. There, double-click `/Users/Shared/mac-runner/start.command` and paste the token of GitHub: Settings → Actions → Runners → New
   self-hosted runner. The token belongs in no chat and no file.
5. GitHub: Settings → Secrets and variables → Actions → Variables → `OWN_MAC` = `simulator iphone` (or only one of the two).

The account has to stay logged in (switching to another user is fine) and the Mac awake; otherwise jobs wait. If the Mac is away for
longer, delete `OWN_MAC`. To remove the runner: `./svc.sh uninstall` in `~/actions-runner`, then remove it on the GitHub page.
