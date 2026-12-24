#!/usr/bin/env bash
# The pool of bug fixes: the branch "bugfixes" is the last full release plus the fixes merged since, without the features of main.
# .github/workflows/bugfixes.yml runs this; how the pool is used is described in release-notes/README.md ("Bugfix updates").
#
#   tools/bugfixes.sh collect    puts every merged pull request with the label "bugfix" that is not in the pool yet onto the local branch
#                                "bugfixes" (one commit each). After a new full release the pool starts again from that release.
#                                Exit code 3: a fix does not fit onto the release by itself (it is left out and named).
#   tools/bugfixes.sh next       the number of the next bugfix update (2.0.1.1, 2.0.1.2 …); nothing when the pool holds nothing new
#   tools/bugfixes.sh notes <version>   the release notes of the fixes that are new since the last bugfix update
#
# Needs git with full history and tags, gh (GH_TOKEN) and jq. It pushes and publishes nothing.
set -euo pipefail
REPO="${GITHUB_REPOSITORY:-Trofline/BibleStudy}"
LABEL=bugfix
POOL=bugfixes

base_tag() {   # the last full release (quick, beta and bugfix releases are pre-releases, "latest" leaves them out)
  local tag; tag=$(gh api "repos/$REPO/releases/latest" --jq .tag_name)
  [[ $tag =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "unexpected tag of the last release: $tag" >&2; exit 1; }
  echo "$tag"
}

last_fix_tag() {   # v2.0.1.3; the release itself while it has no bugfix update
  local last; last=$(git tag -l "$1.*" | grep -E "^${1//./\\.}\.[0-9]+$" | sort -V | tail -1 || true)
  echo "${last:-$1}"
}

one_line() { tr -d '\r' | tr '\n' ' ' | sed -E 's/[[:space:]]+/ /g; s/^ //; s/ $//'; }

new_commits() {   # oldest first, without the commits that only carry a version number
  git log --reverse --no-merges --invert-grep --grep='^Bugfix update [0-9.]*$' --format=%H "$(last_fix_tag "$1")..$POOL"
}

collect() {
  local base since prs failed=0; base=$(base_tag)
  if git merge-base --is-ancestor "$base" "$POOL" 2>/dev/null; then git checkout -q "$POOL"
  else echo "The pool starts from $base"; git checkout -q -B "$POOL" "$base"; fi

  # a pull request merged after the release was also changed after it, so "since" loses none
  since=$(TZ=UTC git log -1 --date=format-local:%Y-%m-%dT%H:%M:%SZ --format=%cd "$base")
  prs=$(gh api "repos/$REPO/issues?labels=$LABEL&state=closed&since=$since&per_page=100" --jq '.[] | select(.pull_request.merged_at != null) | .number')
  local -A pr_of=(); local n sha
  for n in $prs; do
    sha=$(gh api "repos/$REPO/pulls/$n" --jq 'select(.base.ref == "main") | .merge_commit_sha')
    [[ -z $sha ]] || pr_of[$sha]=$n
  done

  # in the order in which they came into main
  for sha in $(git rev-list --first-parent --reverse "$base..origin/main"); do
    n=${pr_of[$sha]:-}
    [[ -n $n ]] || continue
    if git log --format=%B "$base..$POOL" | grep -qxF "Bugfix-PR: #$n"; then continue; fi
    pick "$sha" "$n" || failed=1
  done
  [[ $failed == 0 ]] || return 3
}

pick() {
  local sha=$1 n=$2 title note parent=()
  title=$(gh api "repos/$REPO/pulls/$n" --jq .title | one_line)
  # the line "Bugfix: …" of the description is what users read, otherwise the title
  note=$(gh api "repos/$REPO/pulls/$n" --jq '.body // ""' | tr -d '\r' | sed -nE 's/^[*_]*Bugfix:[*_]*[[:space:]]*(.+)$/\1/p' | head -1 | one_line)
  if git rev-parse -q --verify "$sha^2" >/dev/null; then parent=(-m 1); fi
  if ! git cherry-pick --no-commit "${parent[@]}" "$sha" >/dev/null 2>&1; then
    # these are taken from the release anyway (below); a conflict anywhere else is one for a person
    if [[ -z $(git diff --name-only --diff-filter=U) ]] || git diff --name-only --diff-filter=U | grep -qvE '^((\.github|docs|release-notes)/|README[^/]*$)'; then
      echo "::error::#$n ($title) does not fit onto the release by itself: $(git diff --name-only --diff-filter=U | one_line)"
      git reset -q --hard; git clean -fdq
      return 1
    fi
  fi
  # no part of the program; and GitHub lets a workflow change no workflows
  git reset -q; rm -rf .github docs release-notes; git checkout -q HEAD -- .github docs release-notes README.md README.de.md
  git add -A
  if git diff --cached --quiet; then echo "#$n changes nothing in the program: skipped"; return 0; fi
  git commit -q --author="$(git log -1 --format='%an <%ae>' "$sha")" -m "$title (#$n)" -m "Bugfix-Note: ${note:-$title}
Bugfix-PR: #$n
Bugfix-Of: $sha"
  echo "#$n is in the pool: ${note:-$title}"
}

next() {
  local base last; base=$(base_tag); last=$(last_fix_tag "$base")
  [[ -n $(new_commits "$base") ]] || return 0
  if [[ $last == "$base" ]]; then echo "${base#v}.1"; else last=${last#v}; echo "${last%.*}.$((${last##*.} + 1))"; fi
}

notes() {
  local base c note; base=$(base_tag)
  printf '## New in %s\n**Kind of update:** Bug fix\n\n' "$1"
  for c in $(new_commits "$base"); do
    note=$(git log -1 --format=%B "$c" | sed -nE 's/^Bugfix-Note: (.+)$/\1/p' | head -1)
    [[ -n $note ]] || note=$(git log -1 --format=%s "$c" | sed -E 's/ \(#[0-9]+\)$//')   # a fix put in by hand
    printf -- '- **[Bug fix]** %s\n' "$note"
  done
}

case "${1:-}" in
  collect) collect ;;
  next) next ;;
  notes) notes "${2:?the version is missing}" ;;
  *) sed -n '2,13p' "$0"; exit 2 ;;
esac
