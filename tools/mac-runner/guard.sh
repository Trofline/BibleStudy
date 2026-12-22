#!/bin/bash
# Runs on the Mac before every job of its GitHub runner (ACTIONS_RUNNER_HOOK_JOB_STARTED). The repository is public, so a pull request
# from a fork could bring its own workflow and ask for this Mac. Anything but the owner's own work is refused here, before its first
# step. This is the second lock: the first one is on GitHub (pull requests from collaborators only, see README.md).
set -eu
REPO="Trofline/BibleStudy"
refuse() { echo "::error::This Mac does not take this job: $1"; exit 1; }
get() { /usr/bin/jq -r "$1 // \"\"" "$GITHUB_EVENT_PATH"; }

[ -r "${GITHUB_EVENT_PATH:-}" ] || refuse "no event to check"
[ "$(get .repository.full_name)" = "$REPO" ] || refuse "another repository"
case "${GITHUB_EVENT_NAME:-}" in
  push|workflow_dispatch) ;;
  pull_request)
    [ "$(get .pull_request.head.repo.full_name)" = "$REPO" ] || refuse "a pull request from a fork"
    [ "$(get .pull_request.user.login)" = "${REPO%%/*}" ] || refuse "a pull request by someone else"
    ;;
  *) refuse "event '${GITHUB_EVENT_NAME:-}'" ;;
esac
echo "Checked: the owner's own work, the job may run."
