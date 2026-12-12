# Sourced by local-unity-check.sh and its test: the TESTED line a passing
# check writes for the merge queue (R1) and the phases a pass covers (R2), in
# .agents/notes/proposed/process/2026-12-10-merge-queue-journal.md.
# Nothing here needs Unity or GitHub.
# shellcheck shell=bash disable=SC2034

# The phases a full local Unity check covers, in the order it runs them. A
# phase outside this list is optional: a check runs it only when the changed
# files select it. level-bake and level-parity were optional phases of older
# checks; they went with the binary level data, so nothing selects them now,
# but a record made then has no phases field and must not stand in for one
# that does (local-unity-check-worktree.sh, passed_tree_entry).
FULL_PHASES="editmode,playmode,strict-replay,smoke"

# What a record from before the phases field covers. Such a record was made
# by a run of the full check of its day, so it covers the phases that run
# then, and no optional phase that run may have left out.
LEGACY_PHASES="$FULL_PHASES"

# The phases a check of a change list needs, chosen before the same-tree
# shortcut is asked (R2): none when the changes cannot affect Unity, every
# full phase otherwise. Reads the changed paths on stdin, as affected.py
# does. LOCAL_UNITY_CHECK_FORCE runs a full check whatever the files say.
needed_phases() {
    local changes
    changes="$(cat)"
    if [[ "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 ]] &&
        [[ "$(python3 -I "$(dirname "${BASH_SOURCE[0]}")/affected.py" unity <<<"$changes" 2>/dev/null || true)" == no ]]; then
        echo none
    else
        echo "$FULL_PHASES"
    fi
}

# Appends the one TESTED line of a pass to $LOCAL_UNITY_CHECK_RESULT when the
# caller set it (the merge queue's per-take result file): the tree tested,
# the origin/main commit it was merged onto, the checks key under which it
# passed, the phases this pass covered, and the PRs and heads that entered
# the tree. Appending leaves one line per pass; the queue reads the last
# one. Only passes call this: a failure writes nothing.
#   write_tested <phases> <tree> <base> <key> [<pr>:<head> ...]
write_tested() {
    local file="${LOCAL_UNITY_CHECK_RESULT:-}" phases="$1" tree="$2" base="$3" key="$4" member members=""
    shift 4
    [[ -n "$file" ]] || return 0
    for member in "$@"; do
        members+="${members:+,}$member"
    done
    printf 'TESTED result=pass tree=%s base=%s key=%s phases=%s members=%s\n' \
        "$tree" "$base" "$key" "$phases" "$members" >>"$file"
}
