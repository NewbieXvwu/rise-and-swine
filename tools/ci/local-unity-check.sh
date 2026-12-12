#!/usr/bin/env bash
# Runs the Unity checks for one pull request, or for a batch of pull requests,
# in the integration worktree and reports them on each PR head commit as the
# `local-unity-tests` status.
#
# Usage: tools/ci/local-unity-check.sh [--shortcut-only] <pr-number> [<pr-number> ...] [integration-worktree]
#
# --shortcut-only decides only what needs no Unity, without the integration
# Editor's lock and without touching the worktree's files: it posts the
# statuses of the shortcuts below (a PR that changes no file Unity reads, a
# merge with main whose files already passed) and exits 0 when nothing is
# left for Unity, or 10 with "needs Unity: <pr> ..." on its last line, the
# PRs to run this script on (under the lock) in the given order. The merge
# queue (~/rs-logs/run-check.sh) runs it first, so such PRs do not wait for
# the lock behind checks that need the Editor.
#
# The PRs are merged in the given order onto origin/main in the worktree
# (detached, never pushed) and the checks run once on the result, so what is
# tested is what merging puts on main. A PR that conflicts with main fails,
# with the conflicting files in its status, also in a batch, where it is
# then left out of the PRs to run alone. In a batch, a PR that only
# conflicts with an earlier member, or that git cannot merge for another
# reason, gets no status and must be run alone. Either way the worktree is
# returned to a clean, detached origin/main at the end.
#
# The integration worktree must already have a resident Editor (see
# AGENTS.md, "Unity"):
#   "$UNITY" -batchmode -projectPath <worktree> -logFile <log> &
# The script checks out the tree to test (detached), recompiles, stages the
# asset bundles built from that tree, runs the EditMode and PlayMode tests,
# plays from the splash screen to the main menu and into level 1-1, and
# posts success with a short summary. A failed batch posts nothing beyond
# those conflicts and exits 2 (3 when nothing merged), with the PRs to run
# alone on its last line. When the Editor exits under the check (a crash),
# that is no PR's result: nothing more is posted, the last line says
# "Unity Editor exited during <step> (see <log>)" and the script exits 4, for
# the caller to run the same check again.
#
# With LOCAL_UNITY_CHECK_PARTNER=<second integration worktree> (the merge
# queue sets ~/rise-and-swine-int2), the tests are split between the two
# Editors: this one runs the quick Edit Mode tests, the Play Mode tests and
# the smoke test; the other runs the slow physics replays (the plan's "last"
# phase, about 5 minutes). It runs this script with
# --part <commit> <worktree> under its own worktree's lock: it checks out
# the commit this run tested (the same tree, which both report), runs its
# half and writes the result to LOCAL_UNITY_CHECK_PART_RESULT, posting
# nothing. Statuses are posted once, here, when both halves passed on the
# same tree. When the second worktree is missing, busy for longer than
# LOCAL_UNITY_CHECK_PARTNER_WAIT seconds (default 120), or gives no result
# (its Editor could not be made idle or exited, or it tested another tree or
# build target), its half runs here, as without the variable.
#
# "main" in place of the PR numbers checks origin/main itself, with its
# status on main's head commit: the merge queue does that when a batch
# merged only some of its members, leaving main on a tree no check tested.
#
# The merge queue (~/rs-logs/run-check.sh) runs main's copy of this script,
# not the PR's. A PR that changes this script, local-unity-check-result.sh,
# unity-test-run.sh, reload_flake.py, unity_test_plan.py, explicit-tests.eval
# or affected.py must be checked once with its own copy: from a worktree of
# the PR's branch, holding the queue's lock as run-check.sh does, run
#   tools/ci/local-unity-check.sh <pr> <integration-worktree>
# and record the result on the PR.
set -euo pipefail

# As given, for running again under the lock below.
original_args=("$@")
shortcut_only=false
if [[ "${1:-}" == --shortcut-only ]]; then
    shortcut_only=true
    shift
fi
# The second worktree's half of another run's check (see above).
part=false
part_commit=""
if [[ "${1:-}" == --part && -n "${2:-}" ]]; then
    part=true
    part_commit="$2"
    shift 2
fi
part_result="${LOCAL_UNITY_CHECK_PART_RESULT:-/dev/null}"
# The exit code of --shortcut-only when some PR needs Unity.
NEEDS_UNITY=10

usage() {
    echo "usage: $0 [--shortcut-only] <pr-number> [<pr-number> ...] [integration-worktree]" >&2
    echo "       $0 [--shortcut-only] main [integration-worktree]" >&2
    echo "       $0 --part <commit> <integration-worktree>" >&2
    exit 2
}

prs=()
project=""
for arg in "$@"; do
    if [[ "$arg" =~ ^[1-9][0-9]*$ || ( "$arg" == main && ${#prs[@]} -eq 0 && "$part" == false ) ]]; then
        prs+=("$arg")
    elif [[ -z "$project" ]]; then
        project="$arg"
    else
        usage
    fi
done
[[ ${#prs[@]} -gt 0 || "$part" == true ]] || usage
[[ "$part" == false || ${#prs[@]} -eq 0 ]] || usage
[[ ${#prs[@]} -le 1 || ! " ${prs[*]} " == *" main "* ]] || usage

if [[ ${#prs[@]} -eq 1 ]]; then
    batch=false
else
    batch=true
fi

# Default: the git worktree named rise-and-swine-int, found the way
# compile-check.py finds it, so the script also works from an agent's own
# worktree, whose sibling folder is not the integration one.
if [[ -z "${project:-}" ]]; then
    project="$(git -C "$(dirname "$0")" worktree list --porcelain | awk '$1 == "worktree" && $2 ~ /\/rise-and-swine-int$/ { print $2; exit }')"
    [[ -n "$project" ]] || { echo "no git worktree named rise-and-swine-int; pass the integration worktree as the last argument" >&2; exit 2; }
fi
# Its real path, symlinks resolved (the merge queue reaches the worktree
# through /private/tmp/rise-and-swine-int), the one editor_reset.py resolves
# and starts the Editor on: every unity CLI call names the path the Editor
# has open.
project="$(cd "$project" && pwd -P)"

# The lock of this worktree's Editor (each integration worktree has its own).
if [[ "$shortcut_only" == false ]] && ! python3 -I "$(dirname "$0")/editor_lock.py" --worktree "$project" --check 2>/dev/null; then
    exec python3 -I "$(dirname "$0")/editor_lock.py" --worktree "$project" -- "$0" "${original_args[@]}"
fi
results="$project/Logs/local-unity-check"
mkdir -p "$results"

# The TESTED result line and the phases a pass covers (the merge queue
# journal note, R1 and R2).
# shellcheck source=tools/ci/local-unity-check-result.sh
source "$(dirname "$0")/local-unity-check-result.sh"

# worktree_reset, merge_head, merge_conflicts_with, worktree_silence and
# the trees that passed (head_passed, record_passed_tree).
# shellcheck source=tools/ci/local-unity-check-worktree.sh
source "$(dirname "$0")/local-unity-check-worktree.sh"
passed_trees="$results/passed-trees.txt"

# Test requests (run_tests, run_named_test, named_test_passed) and
# stop_editor_work.
# shellcheck source=tools/ci/unity-test-run.sh
source "$(dirname "$0")/unity-test-run.sh"

# Succeeds while this check still holds the integration Editor's lock. Every
# status post and every write to the worktree is made only then: an old
# check that outlived its lock (its wrapper was killed and the lock passed
# on, see editor_lock.py) must not report on, or change, what the next
# holder is doing.
still_locked() {
    holds_editor_lock && return 0
    echo "This check no longer holds the integration Editor's lock: nothing is posted and the worktree is left to its holder" >&2
    return 1
}

# A timeout (run-check.sh's alarm, passed on by editor_lock.py) or a kill
# ends the script through its exit handler, which first tries to stop the
# Editor's test run and Play mode, then puts the worktree back, all under
# the lock. A second signal ends the handler at once (second_signal_exits).
# Bash runs a trap only once the foreground command it waits for returns, so
# every command that can take long (each unity call, the Editor reset, the
# sleeps between polls) runs in the background while this shell `wait`s
# (interruptibly, unity_within, unity_read, nap), which a signal ends at once;
# none of them runs in a $(...), which would keep the signal waiting. The
# exit handler ends what such a command leaves running, and nothing the
# check started outlives it (end_descendants).
trap 'exit 142' ALRM
trap 'exit 143' TERM
trap 'exit 130' INT
trap 'exit 129' HUP
# Until the full exit handler is set (on_exit, below): a git or gh call, or
# the Editor reset, that a signal cut short must not run on once the check
# has exited and the lock is the next holder's.
trap 'end_descendants KILL; end_unity_reads' EXIT

# The second worktree's half ends itself, through its exit handler, when the
# check that started it is gone (killed outright: that check's exit handler,
# which signals it, never ran) or when it has not reached its tests within
# LOCAL_UNITY_CHECK_PART_SETUP_SECONDS; either way the other run is no longer
# waiting for its result, and it would hold this worktree's lock for nothing
# (GPT-6.2-sol's review of #509). The parent is named by its PID and start
# time, so a new process with a reused PID is not taken for it.
part_setup_done="$results/part-setup.done"
if [[ "$part" == true && -n "${LOCAL_UNITY_CHECK_PARENT:-}" ]]; then
    rm -f "$part_setup_done"
    (
        parent_pid="${LOCAL_UNITY_CHECK_PARENT%%|*}"
        parent_start="${LOCAL_UNITY_CHECK_PARENT#*|}"
        setup_seconds="${LOCAL_UNITY_CHECK_PART_SETUP_SECONDS:-2400}"
        started=$SECONDS
        while true; do
            if [[ "$(ps -o lstart= -p "$parent_pid" 2>/dev/null)" != "$parent_start" ]]; then
                echo "The check that started this half is gone: stopping" >&2
                break
            fi
            if [[ ! -f "$part_setup_done" && $((SECONDS - started)) -ge "$setup_seconds" ]]; then
                echo "This half did not reach its tests within $setup_seconds s: stopping" >&2
                break
            fi
            sleep "${LOCAL_UNITY_CHECK_WATCH_SECONDS:-5}"
        done
        kill -TERM $$
    ) </dev/null &
fi

# gh and git fetch run interruptibly too (read_output): they can stall on
# the network, and a signal must not wait for them (GPT's review of #352).
repo=""
if [[ "$part" == false ]]; then
    read_output gh repo view --json nameWithOwner --jq .nameWithOwner
    repo="$command_output"
fi

status() {
    # Without the lock, only the shortcuts post, and they do not depend on
    # the Editor or the worktree. A check that has lost its lock has no
    # result to report: it must not treat the missing post as success and go
    # on to write a TESTED line (P2 of #597's review). Fail as the lost lock
    # does everywhere else; the exit handler leaves the worktree to its
    # holder.
    [[ "$shortcut_only" == true ]] || still_locked || exit 1
    # GitHub rejects a description longer than 140 characters.
    local description="$3"
    if [[ ${#description} -gt 140 ]]; then
        description="${description:0:137}..."
    fi
    interruptibly gh api -X POST "repos/$repo/statuses/$1" -f state="$2" -f context=local-unity-tests \
        -f description="$description" >/dev/null
}

# Writes the TESTED line the merge queue reads. Only a check that still holds
# the Editor's lock may write one: a check whose lock passed on has no result
# for the queue (P2 of #597's review), and a lost lock must abort before the
# line is journaled. The shortcuts may write it without a lock (they need no
# Editor).
write_pass() {
    [[ "$shortcut_only" == true ]] || still_locked || exit 1
    write_tested "$@" ||
        { echo "Could not write the TESTED result to $LOCAL_UNITY_CHECK_RESULT" >&2; exit 1; }
}

# The Editor's build target is part of the checks key (checks_key): for the
# shortcuts below, asked here under the lock, or taken from the last check's
# answer without it (--shortcut-only sends the Editor nothing); asked again
# after the reset, before anything is recorded.
if [[ "$shortcut_only" == true ]]; then
    read_build_target
elif [[ "$part" == false ]]; then
    refresh_build_target 10
fi

heads=()
changes=()
# 1 when origin/main and the head were fetched for that PR: only then is
# "its merge with main already passed" asked, never of a stale origin/main.
fetched=()
# The origin/main commit this whole run is about: what every merge is made
# onto, what the passed-tree records are asked for, and what the TESTED line
# names as `base`. Read once, so a main that moves during the run cannot make
# the tree, the key and the base in that line describe different commits; the
# merge queue compares the base with the main it read before the take.
base_commit=""
main_read=1
if [[ "$part" == false ]]; then
    if interruptibly git -C "$project" fetch -q origin main; then
        base_commit="$(git -C "$project" rev-parse origin/main)"
    elif [[ "$shortcut_only" == true ]]; then
        # Nothing can be answered from a stale origin/main: every PR waits
        # for the lock, where the check fetches it again.
        main_read=0
        echo "could not fetch origin/main: every PR needs Unity" >&2
    elif [[ "$batch" == true ]]; then
        # What a batch's own main fetch did before the base was pinned: the
        # failure is no PR's test result, and the caller runs the members
        # alone. Not exit 1: the queue treats that as a failure of the batch.
        for pr in ${prs[@]+"${prs[@]}"}; do
            retry+="#$pr "
        done
        retry="${retry% }"
        echo "FAILED: could not fetch origin/main" >&2
        echo "BATCH FAILED, run alone: $retry" >&2
        exit 2
    elif [[ "${prs[0]:-}" == main ]]; then
        # main's own check has no head to report on when its fetch fails.
        echo "could not fetch origin/main" >&2
        exit 1
    else
        # A single PR's failure, on the head it would have checked (whose
        # ref is read here because the loop below does not run).
        read_output gh pr view "${prs[0]}" --json headRefOid --jq .headRefOid
        status "$command_output" failure "could not fetch origin/main"
        echo "FAILED: could not fetch origin/main" >&2
        exit 1
    fi
fi
for pr in ${prs[@]+"${prs[@]}"}; do
    if [[ "$main_read" == 0 ]]; then
        # No main to merge onto: the shortcut cannot answer anything.
        heads+=("")
        fetched+=(0)
        changes+=("")
        continue
    fi
    if [[ "$pr" == main ]]; then
        # origin/main itself, as read above: its "merge with main" is main's
        # own tree.
        heads+=("$base_commit")
        fetched+=(1)
        changes+=("")
        continue
    fi
    read_output gh pr view "$pr" --json headRefOid --jq .headRefOid
    head="$command_output"
    heads+=("$head")
    # Diff locally: GitHub refuses to list the files of a pull request that
    # changes more than 300. An empty list means "run everything" in
    # affected.py, which is the safe answer when the diff cannot be read.
    if ! interruptibly git -C "$project" fetch -q origin "refs/pull/$pr/head"; then
        changed=""
        fetched+=(0)
    else
        fetched+=(1)
        # What merging the PR changes on main: main against the merged tree,
        # renames as both their ends (a file main moved into Assets/ and the
        # PR edits changes Assets/, though the PR's own diff shows only the
        # old path; GPT-6.2-Astra's review of #504). A PR that does not merge
        # cleanly shows its own diff; it fails as a conflict anyway.
        if merged_tree="$(clean_merge_tree "$base_commit" "$head")"; then
            changed="$(git -C "$project" diff --name-only --no-renames "$base_commit" "$merged_tree")" || changed=""
        else
            changed="$(git -C "$project" diff --name-only --no-renames "$base_commit...$head")" || changed=""
        fi
    fi
    changes+=("$changed")
done

# What the check is doing, for the message when the Editor exits under it.
step="the check"

# Ends the check when the Editor exited under it: nothing is posted, the
# exit handler prints the message last, and the exit code says so.
editor_exited() {
    exit_message="$(editor_exited_message "$step")"
    exit "$EDITOR_EXITED"
}

retry=""
# Set right before fail() when tests ran and failed, as opposed to the check
# around them (the second worktree's half tells them apart, join_partner).
test_failure=false
fail() {
    # Whatever failed, an Editor that has exited explains it: the PR's
    # result is not known (a dead Editor answers every request with an error,
    # or with the last run's status).
    if declare -p target >/dev/null 2>&1 && editor_gone; then
        editor_exited
    fi
    if [[ "$part" == true ]]; then
        # The other run decides what it means: a test that failed (and only
        # that: not a request the Editor refused, a wrong build target, a
        # stale compile) fails the check there; anything else, and it runs
        # this half itself.
        # With the tree, target and Editor it failed on, which the other run
        # compares before it takes a test failure as the PRs'.
        printf 'failure\t%s\t%s\t%s\t%s\t%s\n' "$1" "$([[ "$test_failure" == true ]] && echo tests || echo setup)" \
            "${tested_tree:-}" "${build_target_answer:-unknown}" "$(editor_identity || echo unknown)" >"$part_result"
        echo "FAILED: $1" >&2
        exit 1
    fi
    if [[ "$batch" == true ]]; then
        # Nothing is posted for a failed batch: the merged tree belongs to no
        # single PR, and a failure there does not say which head is bad.
        echo "FAILED: $1" >&2
        echo "BATCH FAILED, run alone: $retry" >&2
        exit 2
    fi
    status "$head" failure "$1"
    echo "FAILED: $1" >&2
    exit 1
}

# Fails the check on what a test request returned. One that ran twice
# (with_one_reload_retry in unity-test-run.sh) says so first, where the 140
# characters of a status description keep it.
test_failed() {
    fail "$(retried_failure "$1")"
}

# A pull request that changes no file Unity reads (notes, docs, workflows,
# most of tools/) cannot change what Unity compiles or tests: report success
# without checking it out. The rule and its exceptions are in affected.py.
# Set LOCAL_UNITY_CHECK_FORCE=1 to run anyway.
batch_prs=()
batch_heads=()
# The members whose files did not pass already, and those whose merge with
# main did (batch_prs holds both).
unity_prs=()
passed_prs=()
# The phases each member needs, chosen from its changes before any same-tree
# shortcut is asked (R2), and the phases the whole invocation needs: a batch
# that needs Unity runs every phase. A member that changes no file Unity
# reads needs none, but in such a batch it is still merged into the tested
# tree, because its own merge with main can change no file Unity reads and
# still do so on the batch (GPT-6.2-sol's review of #509: one member edits
# docs/x, another moves docs/x into Assets/, so the batch has the edited
# Assets/x; or the other way round), and only the whole merge shows that.
needed=()
batch_phases=none
for i in ${prs[@]+"${!prs[@]}"}; do
    needed[$i]="$(needed_phases <<<"${changes[$i]}")"
    [[ "${needed[$i]}" == none ]] || batch_phases="$FULL_PHASES"
done
# The key every record lookup below uses; the tree a full run records is
# keyed again after its reset, when it has read the Editor's build target.
check_key="$(checks_key "$(dirname "$0")")"
# Set when the members' merge is not clean: the check must run to report it,
# and no shortcut may stand in for that run.
batch_tree_failed=false

# The phases a docs shortcut's accepted tree needs, from the files between
# the pinned base $1 and that tree $2 (needed_phases). The members' own
# diffs are not enough: main can rename a docs file into Assets/ and another
# member's edit of the old path follows the rename into the merged tree
# (P0 of #597's review). An unreadable diff means every phase, as in
# affected.py.
tree_needed_phases() {
    local changes
    if ! changes="$(git -C "$project" diff --name-only --no-renames "$1" "$2")"; then
        echo "Could not list the files between $1 and $2: running the full check" >&2
        echo "$FULL_PHASES"
        return
    fi
    # A tree equal to the base changes no file: an empty list here is a fact,
    # not the missing list affected.py refuses to trust.
    [[ -n "$changes" ]] || { echo none; return; }
    needed_phases <<<"$changes"
}

# Every member changes no file Unity reads: one pass, covering no phase,
# names the tree its merge makes. The merge is made in memory, so the
# shortcut still needs no Editor and no lock (--shortcut-only). The tree it
# would accept is classified against the pinned base before anything is
# posted: whichever docs shortcut this is, a Unity file in that tree sends
# the batch to the full path instead.
if [[ ${#prs[@]} -gt 0 && "$batch_phases" == none ]]; then
    if batch_tree="$(batch_merge_tree "$base_commit" ${heads[@]+"${heads[@]}"})"; then
        if [[ "$(tree_needed_phases "$base_commit" "$batch_tree")" == none ]]; then
            # The statuses first: the queue takes the TESTED line only with a
            # passing exit code, so a gh failure must not leave one behind.
            for i in ${prs[@]+"${!prs[@]}"}; do
                status "${heads[$i]}" success "Skipped: the PR changes no file Unity reads"
                if [[ "$batch" == true ]]; then
                    echo "#${prs[$i]} skipped: the PR changes no file Unity reads"
                else
                    echo "Skipped: the PR changes no file Unity reads"
                fi
            done
            members=()
            for i in ${prs[@]+"${!prs[@]}"}; do
                members+=("${prs[$i]}:${heads[$i]}")
            done
            write_pass none "$batch_tree" "$base_commit" "$check_key" ${members[@]+"${members[@]}"}
            exit 0
        fi
        echo "The merged tree changes files Unity reads: running the check instead of skipping it" >&2
        batch_phases="$FULL_PHASES"
    elif [[ "$batch" == false ]]; then
        # A lone PR: its merge with main is the whole batch. Report the
        # conflict or other merge failure on its head as a run does, and
        # still start no Unity.
        conflict=0
        merge_conflicts_with "$base_commit" "${heads[0]}" || conflict=$?
        case "$conflict" in
            1)
                status "${heads[0]}" failure "Conflicts with main, merge main into the branch: $merge_conflicts"
                echo "FAILED: Conflicts with main, merge main into the branch: $merge_conflicts" >&2
                exit 1
                ;;
            2)
                status "${heads[0]}" failure "Could not merge onto main (not a conflict): $merge_error"
                echo "FAILED: Could not merge onto main (not a conflict): $merge_error" >&2
                exit 1
                ;;
        esac
        # The in-memory batch failed for a reason merge_conflicts_with does
        # not name (no commit-tree identity, say): run the check, as before.
        echo "The PR's merge could not be made in memory: running the check instead of skipping it" >&2
        batch_phases="$FULL_PHASES"
        batch_tree_failed=true
    else
        # The members do not merge cleanly with main or with each other (one
        # edits what another deletes). Merge the prefix in memory to find each
        # member that cannot enter the tree, and continue with the ones that
        # can; the accepted tree is classified before the docs shortcut is
        # taken, so a dropped conflict does not make it docs-only.
        docs_commit="$base_commit"
        docs_merged_prs=()
        docs_merged_heads=()
        docs_main_prs=()
        docs_main_heads=()
        docs_main_files=()
        docs_batch_notes=()
        docs_retry=""
        docs_merge_failed=false
        for i in ${prs[@]+"${!prs[@]}"}; do
            pr="${prs[$i]}"
            sha="${heads[$i]}"
            conflict=0
            merge_conflicts_with "$docs_commit" "$sha" || conflict=$?
            if [[ "$conflict" == 0 ]]; then
                if docs_commit="$(batch_merge_commit "$docs_commit" "$sha")"; then
                    docs_merged_prs+=("$pr")
                    docs_merged_heads+=("$sha")
                else
                    docs_merge_failed=true
                    break
                fi
            elif [[ "$conflict" == 1 ]]; then
                # The next merge_conflicts_with reads the PR against main
                # alone and overwrites the files of the batch conflict.
                batch_files="$merge_conflicts"
                alone=0
                merge_conflicts_with "$base_commit" "$sha" || alone=$?
                if [[ "$alone" == 1 ]]; then
                    docs_main_prs+=("$pr")
                    docs_main_heads+=("$sha")
                    docs_main_files+=("$merge_conflicts")
                else
                    # Said only if this stays the docs shortcut: the full path
                    # below merges and reports the members itself.
                    docs_batch_notes+=("#$pr conflicts with the batch in $batch_files, run alone")
                    docs_retry+="#$pr "
                fi
            else
                # Not a conflict: the tree is not known, so no shortcut can
                # stand in for the check that would report it.
                docs_merge_failed=true
                break
            fi
        done
        if [[ "$docs_merge_failed" == true ]]; then
            echo "The members do not merge cleanly in memory: running the check instead of skipping it" >&2
            batch_phases="$FULL_PHASES"
            batch_tree_failed=true
        else
            # The accepted members' tree, classified before any status is
            # posted: the members' own diffs can all be docs-only while the
            # merge of them follows a rename main made into Assets/ (P0 of
            # #597's review). A Unity file, or a diff that cannot be read,
            # sends the batch to the full path below.
            batch_tree="$(git -C "$project" rev-parse "$docs_commit^{tree}")"
            if [[ "$(tree_needed_phases "$base_commit" "$batch_tree")" != none ]]; then
                echo "The merged tree changes files Unity reads: running the check instead of skipping it" >&2
                batch_phases="$FULL_PHASES"
            else
                for note in ${docs_batch_notes[@]+"${docs_batch_notes[@]}"}; do
                    echo "$note" >&2
                done
                # A conflict with main alone is that PR's failure, as in a
                # batch run. A status that cannot be posted fails the check:
                # the TESTED line must not certify a tree whose members could
                # not all be reported (P3 of #597's review).
                for i in "${!docs_main_prs[@]}"; do
                    pr="${docs_main_prs[$i]}"
                    if status "${docs_main_heads[$i]}" failure "Conflicts with main, merge main into the branch: ${docs_main_files[$i]}"; then
                        echo "#$pr conflicts with main in ${docs_main_files[$i]}: merge main into the branch" >&2
                    else
                        echo "#$pr conflicts with main in ${docs_main_files[$i]}; its status could not be posted: nothing is posted and the check fails" >&2
                        exit 1
                    fi
                done
                if [[ ${#docs_merged_prs[@]} -eq 0 ]]; then
                    docs_retry="${docs_retry% }"
                    echo "BATCH EMPTY, run alone: $docs_retry" >&2
                    exit 3
                fi
                for i in "${!docs_merged_prs[@]}"; do
                    status "${docs_merged_heads[$i]}" success "Skipped: the PR changes no file Unity reads"
                    echo "#${docs_merged_prs[$i]} skipped: the PR changes no file Unity reads"
                done
                members=()
                for i in "${!docs_merged_prs[@]}"; do
                    members+=("${docs_merged_prs[$i]}:${docs_merged_heads[$i]}")
                done
                write_pass none "$batch_tree" "$base_commit" "$check_key" ${members[@]+"${members[@]}"}
                exit 0
            fi
        fi
    fi
fi

# The whole merge has the same files as a tree that passed under this key,
# and its record covers every phase this run needs: the result cannot
# differ, so no Unity runs. A batch's tree is looked up too: after a push is
# refused and its members go back to the queue, the same batch must not run
# again (R2). This also answers --shortcut-only, without the lock.
# Never for main itself (DeepSeek's review of #509): it selects every phase
# (its change list is empty), and a record of the same tree may come from a
# check that selected fewer (a PR alone that later merged).
if [[ ${#prs[@]} -gt 0 && "${prs[0]}" != main && "$batch_phases" != none &&
    "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 && "$batch_tree_failed" == false ]] &&
    batch_passed_entry "$base_commit" "$check_key" "$batch_phases" ${heads[@]+"${heads[@]}"}; then
    for i in ${prs[@]+"${!prs[@]}"}; do
        status "${heads[$i]}" success "Same files as a check that passed: $passed_text"
        if [[ "$batch" == false ]]; then
            echo "Skipped: same files as a check that passed: $passed_text"
        else
            echo "#${prs[$i]}: same files as a check that passed ($passed_text); not run again"
        fi
    done
    members=()
    for i in ${prs[@]+"${!prs[@]}"}; do
        members+=("${prs[$i]}:${heads[$i]}")
    done
    write_pass "$passed_phases" "$batch_tree" "$base_commit" "$check_key" ${members[@]+"${members[@]}"}
    exit 0
fi

# The per-member shortcuts. When any member needs Unity, every member is
# merged into the tested tree: a member whose own merge with main passed is
# still merged, so the later members are tested on top of it as the merge
# queue will merge them; only its own status comes from the record, so a
# failure of the batch does not send it back to be run. Never for main
# itself (DeepSeek's review of #509): it selects every phase (its change
# list is empty), and a record of the same tree may come from a check that
# selected fewer (a PR alone that later merged).
passed_trees_for=()
passed_phases_for=()
for i in ${prs[@]+"${!prs[@]}"}; do
    pr="${prs[$i]}"
    if [[ "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 && "${fetched[$i]}" == 1 && "$pr" != main && "$batch_tree_failed" == false ]] &&
        head_passed_entry "${heads[$i]}" "$check_key" "${needed[$i]}" "$base_commit"; then
        status "${heads[$i]}" success "Same files as a check that passed: $passed_text"
        if [[ "$batch" == false ]]; then
            echo "Skipped: same files as a check that passed: $passed_text"
        else
            echo "#$pr: same files as a check that passed ($passed_text); merged into the batch all the same"
        fi
        passed_prs+=("$pr")
        passed_trees_for+=("$passed_tree_sha")
        passed_phases_for+=("$passed_phases")
    else
        unity_prs+=("$pr")
    fi
    batch_prs+=("$pr")
    batch_heads+=("${heads[$i]}")
    retry+="#$pr "
done
retry="${retry% }"

# One member whose merge with main passed, and no other that Unity reads:
# that merge is the whole test, and it passed. Two such members were never
# tested together, so they still run.
if [[ ${#unity_prs[@]} -eq 0 && ${#passed_prs[@]} -eq 1 ]]; then
    write_pass "${passed_phases_for[0]}" "${passed_trees_for[0]}" "$base_commit" "$check_key" \
        "${batch_prs[0]}:${batch_heads[0]}"
    echo "PASSED batch: #${passed_prs[0]}"
    exit 0
fi
if [[ ${#batch_prs[@]} -eq 0 && "$part" == false ]]; then
    exit 0
fi
if [[ "$shortcut_only" == true ]]; then
    echo "needs Unity: ${batch_prs[*]}"
    exit "$NEEDS_UNITY"
fi

# Whatever the last lock holder left in the Editor (a test it did not
# cancel, Play mode, an Editor that hangs) must not overlap with this check:
# before anything touches the Editor or its worktree, make it idle, or
# replace it with a fresh one. Not before: a check of PRs that change no
# file Unity reads has ended above, whatever state the Editor is in. The
# reset may start a fresh Editor on the worktree as a killed run left it,
# possibly between its reset and its silence: silence it first. An Editor
# that has reloaded its domain 100 times (a check makes about 125) is
# replaced as well: each reload takes longer than the last in an old Editor
# (editor_reset.py).
still_locked || exit 1
worktree_silence || true
# The reset runs interruptibly: a signal must not wait for it (it may start
# an Editor and wait up to 15 minutes), and the exit trap set above ends it
# with the check. An Editor it starts is not below it (editor_reset.py).
# Its last line in the restart log says why it failed (DeepSeek's review of
# #354: a missing Editor executable read like any other failure).
restart_log="${RS_EDITOR_RESTART_LOG:-$HOME/rs-logs/editor-restarts.log}"
interruptibly python3 -I "$(dirname "$0")/editor_reset.py" --fresh-after-reloads "${LOCAL_UNITY_CHECK_FRESH_AFTER_RELOADS:-100}" "$project" ||
    fail "The integration Editor could not be made idle: $( (tail -n 1 "$restart_log" 2>/dev/null || true) | cut -d ' ' -f 3- | cut -c1-90)"

# The worktree is shared and must be handed back ready for the next run,
# with Unity's audio off for the resident Editor. Unity writes files during a
# check, and a killed batch may leave a merge in progress. A run killed with
# SIGKILL gets no EXIT trap; the next run resets the worktree before it
# merges anything and silences it before the Editor reads it.
cleanup() {
    # Not the next holder's Editor or worktree; checked again after the
    # wait for the Editor, right before the worktree is written.
    still_locked || return
    # Only once the script has used the Editor (target is set then); best
    # effort and bounded, the next check resets the Editor before it uses
    # it. Run in the background, so a second signal ends it at once.
    if declare -p target >/dev/null 2>&1; then
        start_unity_reads
        run_interruptibly stop_editor_work || true
        run_interruptibly clear_save_baseline 20 || true
    fi
    still_locked || return
    # Said, not swallowed (GPT-6.2-sol's review of #509): a worktree left on
    # this check's merge (an index.lock, say) makes the next check's reset
    # fail, which for the second worktree means its half runs in the first.
    if ! worktree_reset; then
        echo "Could not put $project back on origin/main; the next check resets it again first" >&2
        printf '%s could not put %s back on origin/main after a check\n' "$(date '+%F %T')" "$project" >>"${RS_EDITOR_RESTART_LOG:-$HOME/rs-logs/editor-restarts.log}" || true
    fi
    worktree_silence || true
}

# The message the check ends with, printed after everything the exit
# handler says, so it is the last line (run-check.sh reports the last line).
exit_message=""
on_exit() {
    local status=$?
    second_signal_exits
    # The second worktree's half gets one signal (its editor_lock.py passes
    # it on and keeps its lock until that run has put its worktree back) and
    # is waited for, before anything below may end it outright; then a unity
    # call or a sleep the signal cut short here.
    if [[ -n "${partner_pid:-}" ]]; then
        kill -TERM "$partner_pid" 2>/dev/null || true
    fi
    end_descendants TERM
    if [[ -n "${partner_pid:-}" ]]; then
        for _ in $(seq 1 300); do kill -0 "$partner_pid" 2>/dev/null || break; sleep 0.5; done
    fi
    spared_descendant=""
    # A command that failed outside fail() (set -e) because the Editor had
    # exited: the same infrastructure failure. A signal stays a signal.
    case "$status" in
        0 | 1 | 2 | 3 | "$EDITOR_EXITED" | 129 | 130 | 142 | 143) ;;
        *)
            if declare -p target >/dev/null 2>&1 && editor_gone; then
                exit_message="$(editor_exited_message "$step")"
                status="$EDITOR_EXITED"
            fi
            ;;
    esac
    cleanup || true
    # The second worktree's half when its Editor exited: no result, for the
    # other run to run this half itself.
    if [[ "$part" == true && "$status" == "$EDITOR_EXITED" ]]; then
        printf 'exited\t%s\n' "$exit_message" >"$part_result"
    fi
    # Nothing of the check may run once the lock is given back.
    end_descendants KILL
    end_unity_reads
    [[ -z "$exit_message" ]] || printf '%s\n' "$exit_message"
    exit "$status"
}
trap on_exit EXIT

# Unsets RS_SAVE_DIR in the resident Editor and deletes the scratch copy of
# the maintainer's save (see the test runs below). The eval is short: on the
# way out the Editor may be busy, and the next check clears it again first.
# $1: how long the eval may take (default 60 s).
clear_save_baseline() {
    local status=0 seconds="${1:-60}"
    if ! editor_gone; then
        unity_within "$seconds" command script eval 'System.Environment.SetEnvironmentVariable("RS_SAVE_DIR", null); return "ok";' \
            "${target[@]}" --timeout "$seconds" >/dev/null 2>&1 || status=1
    fi
    rm -rf "$results/rs-save-baseline"
    return "$status"
}

# What this run reports: one head, or the merge members' heads.
check_prs=()
check_heads=()

# The checkout and merges below write the worktree.
still_locked || exit 1
if [[ "$part" == true ]]; then
    # The other run's merge, a commit in the repository both worktrees share.
    worktree_reset "$part_commit" || fail "could not put the worktree on $part_commit"
    tested_tree="$(git -C "$project" rev-parse 'HEAD^{tree}')"
    worktree_silence || fail "could not turn on Disable Unity Audio in the integration worktree"
elif [[ "$batch" == false ]]; then
    head="${batch_heads[0]}"
    check_prs=("${batch_prs[0]}")
    check_heads=("${batch_heads[0]}")
    status "$head" pending "Running Unity compile and tests on the maintainer's Mac"
    # Test what merging would put on main, not the head alone: a PR that is
    # green on its own can still break main together with what merged since
    # it branched (two PRs that each pass and fail together). The base is the
    # origin/main read once above, not the ref as it is now.
    if [[ "${check_prs[0]}" == main ]]; then
        # main as it was read above, whose commit gets the status, even if
        # origin/main moved since (GPT-6.2-sol's review of #509).
        worktree_reset "$head" || fail "could not reset the integration worktree to $head"
    else
        interruptibly git -C "$project" fetch -q origin "$head" || fail "could not fetch #${check_prs[0]}"
        worktree_reset "$base_commit" || fail "could not reset the integration worktree to origin/main"
    fi
    merged=0
    merge_head "$head" || merged=$?
    case "$merged" in
        0) ;;
        1) fail "Conflicts with main, merge main into the branch: $merge_conflicts" ;;
        *) fail "Could not merge onto main (not a conflict): $merge_error" ;;
    esac
    tested_tree="$(git -C "$project" rev-parse 'HEAD^{tree}')"
    worktree_silence || fail "could not turn on Disable Unity Audio in the integration worktree"
else
    # A temporary merge commit per PR, in the given order, on a detached
    # origin/main as it was read once above. A throwaway identity keeps the
    # maintainer's config out of it. Nothing is pushed and no branch is
    # created.
    for i in "${!batch_prs[@]}"; do
        if ! interruptibly git -C "$project" fetch -q origin "${batch_heads[$i]}"; then
            fail "could not fetch #${batch_prs[$i]}"
        fi
    done

    # From the reset to worktree_silence only local git commands run, so the
    # Editor has no reason to read the checkout while its audio is on.
    worktree_reset "$base_commit" || fail "could not reset the integration worktree to origin/main"

    merged_prs=()
    merged_heads=()
    main_conflict_prs=()
    main_conflict_heads=()
    main_conflict_files=()
    for i in "${!batch_prs[@]}"; do
        pr="${batch_prs[$i]}"
        sha="${batch_heads[$i]}"
        # A failed merge is dropped and what already merged is kept.
        merged=0
        merge_head "$sha" || merged=$?
        if [[ "$merged" == 0 ]]; then
            merged_prs+=("$pr")
            merged_heads+=("$sha")
        elif [[ "$merged" == 1 ]]; then
            batch_conflicts="$merge_conflicts"
            alone=0
            merge_conflicts_with "$base_commit" "$sha" || alone=$?
            if [[ "$alone" == 1 ]]; then
                # Reported once the worktree is silenced, below.
                main_conflict_prs+=("$pr")
                main_conflict_heads+=("$sha")
                main_conflict_files+=("$merge_conflicts")
            else
                # It may be fine against main alone; the caller decides by
                # running it.
                echo "#$pr conflicts with the batch in $batch_conflicts, run alone" >&2
            fi
        elif [[ "$merged" == 2 ]]; then
            echo "#$pr could not be merged (not a conflict): $merge_error; run alone" >&2
        else
            # The worktree still holds part of #$pr: testing it would credit
            # the PRs merged before it with a tree that is not theirs.
            fail "$merge_error"
        fi
    done

    worktree_silence || fail "could not turn on Disable Unity Audio in the integration worktree"

    # A conflict with main alone belongs to that PR, whatever else is in the
    # batch, and a solo run could only fail the same way: its failure is
    # posted now and it is not run alone. A status that cannot be posted
    # fails the check: the TESTED line must not certify the remaining members
    # while one could not be reported (P3 of #597's review).
    for i in "${!main_conflict_prs[@]}"; do
        pr="${main_conflict_prs[$i]}"
        if status "${main_conflict_heads[$i]}" failure "Conflicts with main, merge main into the branch: ${main_conflict_files[$i]}"; then
            echo "#$pr conflicts with main in ${main_conflict_files[$i]}: merge main into the branch" >&2
            retry=" $retry "
            retry="${retry/ #$pr / }"
            retry="${retry# }"
            retry="${retry% }"
        else
            echo "#$pr conflicts with main in ${main_conflict_files[$i]}; its status could not be posted: nothing is posted and the check fails" >&2
            exit 1
        fi
    done

    if [[ ${#merged_prs[@]} -eq 0 ]]; then
        echo "BATCH EMPTY, run alone: $retry" >&2
        exit 3
    fi

    check_prs=("${merged_prs[@]}")
    check_heads=("${merged_heads[@]}")
    # Only the whole merge is tested, not each member's part of it.
    tested_tree="$(git -C "$project" rev-parse 'HEAD^{tree}')"
    merged_label=""
    for pr in "${merged_prs[@]}"; do
        merged_label+="#$pr "
    done
    echo "Running Unity checks on a merge of origin/main and ${merged_label% }"
fi

# The Editor is idle now (reset above): its build target, for every key from
# here on.
refresh_build_target 60

# The second integration worktree's half (see the top of the script): the
# slow physics replays run there at the same time as the rest here.
partner=""
partner_pid=""
# Per run: a half left over from an earlier, killed run cannot write into
# this run's result.
partner_result="$results/partner-$$.result"
rm -f "$results"/partner-*.result "$results"/partner-*.result.editor.json
start_partner() {
    local candidate="${LOCAL_UNITY_CHECK_PARTNER:-}" log commit
    [[ -n "$candidate" && "$part" == false ]] || return 0
    if [[ ! -d "$candidate" ]]; then
        echo "No second integration worktree at $candidate: every test runs here"
        return 0
    fi
    candidate="$(cd "$candidate" && pwd -P)"
    [[ "$candidate" != "$project" ]] || return 0
    partner="$candidate"
    commit="$(git -C "$project" rev-parse HEAD)"
    # Its own Editor log (editor_reset.py's default for that worktree), not
    # this one's.
    log="$(env -u RS_EDITOR_LOG python3 -I -c 'import sys; sys.path.insert(0, sys.argv[1]); import editor_reset; print(editor_reset.editor_log(sys.argv[2]))' \
        "$(dirname "$0")" "$partner")"
    rm -f "$partner_result" "$partner_result.editor.json"
    # In a process group of its own, so a signal to this check's group does
    # not reach it as well: the exit handler sends it exactly one.
    RS_EDITOR_LOG="$log" LOCAL_UNITY_CHECK_PART_RESULT="$partner_result" \
        LOCAL_UNITY_CHECK_PARENT="$$|$(ps -o lstart= -p $$)" \
        LOCAL_UNITY_CHECK_PART_TARGET="$build_target_answer" \
        perl -e 'setpgrp(0, 0); exec @ARGV' \
        python3 -I "$(dirname "$0")/editor_lock.py" --worktree "$partner" --wait "${LOCAL_UNITY_CHECK_PARTNER_WAIT:-120}" \
        -- "$0" --part "$commit" "$partner" >"$results/partner.log" 2>&1 &
    partner_pid=$!
    spared_descendant=$partner_pid
    echo "Second integration worktree $partner: the slow physics replays run there"
}
start_partner

target=(--project-path "$project" --no-banner)
# The CLI gives an eval 30 s, which an Editor still importing a large checkout
# (a reserialization) can exceed before it runs the first line.
# $2 shortens it for the polls below.
editor_eval() {
    local seconds="${2:-300}"
    unity_within $((seconds + 60)) command script eval "$1" "${target[@]}" --timeout "$seconds"
}
# editor_eval with its answer in unity_output (unity_read). $3 replaces the
# minute of slack the call gets beyond the eval's own timeout: a poll with a
# deadline passes 0, so it never runs past it.
editor_read() {
    local seconds="${2:-300}" slack="${3:-60}"
    unity_read $((seconds + slack)) command script eval "$1" "${target[@]}" --timeout "$seconds"
}
# How long the Editor is left to settle after the package resolve and after
# reaching the main menu (its tests shorten it).
SETTLE_SECONDS="${SETTLE_SECONDS:-5}"
# Waits for the Editor to be ready after step $1 (an import, a recompile, a
# domain reload). The CLI's default 300 s has been enough on every check so
# far; twice that before a live Editor that is still not ready fails the
# check. The CLI waits for an Editor to appear, also once it has exited, so
# it is asked for READY_SLICE_SECONDS at a time and the Editor is looked for
# in between: a dead one ends the wait at once, through fail().
EDITOR_READY_SECONDS="${EDITOR_READY_SECONDS:-600}"
READY_SLICE_SECONDS="${READY_SLICE_SECONDS:-30}"
editor_ready() {
    local deadline=$((SECONDS + EDITOR_READY_SECONDS)) slice
    step="$1"
    while :; do
        # No ask starts once the time is up, and a "ready" that comes back
        # after it is not taken (GPT's review of #352).
        [[ "$SECONDS" -lt "$deadline" ]] || fail "The Editor was not ready after $1 within $EDITOR_READY_SECONDS s"
        slice="$(seconds_before "$READY_SLICE_SECONDS" "$deadline")"
        if unity_within "$slice" status --until-ready --timeout "$slice" "${target[@]}" >/dev/null 2>&1 &&
            [[ "$SECONDS" -le "$deadline" ]]; then
            return 0
        fi
        ! editor_gone || editor_exited
        # An answer that ends the CLI's wait early (a dialog) is asked again
        # a second later, not in a busy loop.
        nap_before 1 "$deadline"
    done
}
editor_ready "the start of the check"
unity_within 120 command editor set_auto_tick --enabled true "${target[@]}" >/dev/null
# Keep the maintainer's speakers silent without changing AudioSource state.
# The master mute is belt-and-braces; AudioOutput.SilentMode is enabled after
# the recompile below, once the checked-out PR has supplied that type. The
# Editor opens the audio device at start-up unless Project Settings > Audio >
# Disable Unity Audio is on; worktree_silence turned it on in the checkout
# above and the EXIT trap does so again, so an Editor started in the
# worktree between runs starts silent.
editor_eval 'UnityEditor.EditorUtility.audioMasterMute = true; return "ok";' >/dev/null

# A batch-mode Editor does not notice Packages/manifest.json changes by
# itself, so resolve packages before compiling.
step="the package resolve"
editor_eval 'UnityEditor.PackageManager.Client.Resolve(); return "ok";' >/dev/null || true
nap "$SETTLE_SECONDS"
editor_ready "the package resolve"

# Recompile and wait for the domain reload to finish. The CLI polls the
# compile itself; a recompile of the whole project takes minutes at most.
# The tests must run on what the Editor built from this checkout, never on
# the last compile's assemblies (GPT-6.2-sol's review of #509: an Editor
# that refused the recompile still answered with the earlier compile's
# success). Neither the CLI's exit code nor file times say so (12-10, the
# parallel test groups note): the CLI loses the Editor when the
# domain reload that follows a compile takes its descriptor away, and exits
# 12 ("no Pipeline instance") after a compile that ran; and Unity leaves an
# assembly as it was when its sources come back to the content it was built
# from (a checkout, or a merge that conflicted and was reset), so a source
# can be newer than its assembly that is up to date. What Unity itself
# reports is used instead: Pipeline's status file of the compile, cleared
# first so that an earlier compile's answer cannot stand in for this one
# (its errors), and then a recompile request of its own that answers
# "up_to_date": Unity refreshed the checkout, found nothing to compile, and
# has no compile error standing. Pipeline's answer does not look at imports;
# the ready wait before each request (editor_ready) is what rules them out.
step="the recompile"
rm -f "$project/Temp/pipeline_recompile_status.json"
recompiled=0
unity_within 1800 recompile "$project" --no-banner >"$results/compile.txt" 2>&1 || recompiled=$?
echo "exit $recompiled" >>"$results/compile.txt"
settled=""
for _ in 1 2 3; do
    editor_ready "the recompile"
    unity_read 120 command script recompile_status "${target[@]}" --format json || fail "Could not read the compile result"
    compile="$unity_output"
    if [[ "$(jq -r '.failed' <<<"$compile")" == true ]]; then
        # The details go to the caller's log: the files under $results are
        # overwritten by the next run.
        jq '.errors' <<<"$compile" >&2
        fail "Compile errors: $(jq -r '.errors[0] | if type == "object" then .message else . end // "see log"' <<<"$compile" | cut -c1-100)"
    fi
    # "compiling" (it found more to compile; a domain reload follows) and a
    # request the Editor did not answer are asked again once it is ready;
    # "failed" leaves the errors in the status read above.
    unity_read 300 command script recompile "${target[@]}" --format json || true
    settled="$( (jq -r '.status // empty' <<<"$unity_output" 2>/dev/null || true) | tail -n 1)"
    [[ "$settled" != up_to_date ]] || break
done
[[ "$settled" == up_to_date ]] ||
    fail "The Editor did not confirm a compile of this checkout (it answered ${settled:-nothing}; the recompile said: $(first_lines "$(tail -n 3 "$results/compile.txt")"))"
# And the scripts it compiled are exactly this tree's (compiled-scripts.eval).
step="reading what the Editor compiled"
editor_read "$(<"$(dirname "$0")/compiled-scripts.eval")" ||
    fail "Could not ask the Editor what it compiled: $(first_lines "$unity_output")"
compiled="$(tail -n 1 <<<"$unity_output")"
expected_scripts="scripts $(git -C "$project" ls-tree -r --name-only "$tested_tree" -- Assets |
    { grep '\.cs$' || true; } | LC_ALL=C sort | shasum -a 256 | cut -c1-64)"
[[ "$compiled" == "$expected_scripts" ]] ||
    fail "The Editor's assemblies are not built from this checkout's scripts (${compiled:0:80})"

# Older commits predate AudioOutput; do not fail on them.
if editor_read 'return System.Type.GetType("RiseAndSwine.Audio.AudioOutput, Assembly-CSharp") != null;' && grep -q True <<<"$unity_output"; then
    editor_eval 'RiseAndSwine.Audio.AudioOutput.SilentMode = true; return "ok";' >/dev/null
fi

# Play mode loads the bundles staged in Assets/StreamingAssets/AssetBundles,
# which git ignores, so they stay from whatever tree built them. A bundle
# binds its scripts by assembly, namespace and class name, so they must be
# built from this tree's scripts and assets: the Editor computes the key of
# both, and staged_bundles.py keeps the staged set for its key, copies it
# back from the cache of earlier keys, or empties the folder for a rebuild.
# Nothing is restored on exit: a killed run skips the trap, and the next run
# checks the key anyway.
bundles_tool="$(dirname "$0")/staged_bundles.py"
step="staging the asset bundles"
if ! editor_read 'return RiseAndSwine.LocalCheck.LocalCheckBundles.Key();'; then
    printf '%s\n' "$unity_output" >&2
    fail "Could not compute the asset bundle key in the Editor"
fi
bundle_key="$(tail -n 1 <<<"$unity_output")"
bundles="$(python3 -I "$bundles_tool" prepare "$project" "$bundle_key")" ||
    fail "Could not prepare the staged asset bundles"
case "$bundles" in
    current) echo "Staged asset bundles: current for key ${bundle_key:0:12}" ;;
    restored)
        echo "Staged asset bundles: restored from the cache for key ${bundle_key:0:12}"
        editor_eval 'UnityEditor.AssetDatabase.Refresh(); return "ok";' >/dev/null
        ;;
    build)
        echo "Staged asset bundles: building for key ${bundle_key:0:12}"
        # A full build of every bundle took 17 s on a Linux CI runner.
        unity_within 1900 command script eval 'return RiseAndSwine.LocalCheck.LocalCheckBundles.Rebuild();' "${target[@]}" --timeout 1800 >&2 ||
            fail "Could not build the asset bundles"
        python3 -I "$bundles_tool" record "$project" "$bundle_key" ||
            fail "Could not record the staged asset bundles"
        ;;
    *) fail "Unexpected answer from staged_bundles.py: $bundles" ;;
esac
editor_ready "staging the asset bundles"

summary="compiled"

# The save operation trace on the maintainer's own save (PartSampleTests;
# the resource IDs and save DTOs notes): ~/rs-save-baseline holds a frozen
# copy of the save in save/ and the old code's trace in expected.txt, and is
# never committed. The test reads a scratch copy, named by RS_SAVE_DIR in the
# Editor's environment for the test runs only; without the folder it skips.
# The variable lives in the resident Editor's process and the copy under
# Logs/, which worktree_reset keeps, so both are cleared before anything is
# set (a run killed with SIGKILL skips its trap) and again on every exit
# (clear_save_baseline, called by cleanup).
step="setting up the maintainer's save"
save_baseline="$HOME/rs-save-baseline"
save_copy="$results/rs-save-baseline"
save_dir_set=false
clear_save_baseline || fail "Could not clear RS_SAVE_DIR in the Editor"
if [[ -d "$save_baseline" ]]; then
    save_dir_set=true
    cp -R "$save_baseline" "$save_copy"
    editor_eval "System.Environment.SetEnvironmentVariable(\"RS_SAVE_DIR\", \"$save_copy\"); return \"ok\";" >/dev/null ||
        fail "Could not point RS_SAVE_DIR at the copy of $save_baseline"
fi

# Tests (the test assemblies may not exist yet on older branches), through
# unity-test-run.sh, sourced above: a request that never started must not
# read as the previous run's result. The quickest go first, so a failure
# ends the check within minutes: the quick Edit Mode tests, the Play Mode
# tests, then the slow Play mode physics replays (Edit Mode tests that enter
# Play mode themselves). unity_test_plan.py splits the Edit Mode tests by
# category.

# Runs one test request; fails the check unless it completed with no failed
# test. Sets group_passed; appends the status to $results/<mode>.json and
# says how long it took and which tests took longest.
run_group() {
    local mode="$1" label="$2" state failed started=$SECONDS
    shift 2
    step="the $mode tests ($label)"
    run_tests --mode "$mode" "$@"
    state="$test_state"
    printf '%s\n' "$state" >>"$results/$mode.json"
    [[ "$(jq -r '.status // empty' <<<"$state")" == completed ]] || test_failed "$mode tests ($label) did not finish: $(jq -r '.status // "no status"' <<<"$state")"
    if why="$(group_ran_nothing "$state")"; then
        test_failed "$mode tests ($label) did not run: $why"
    fi
    failed="$(jq '.summary.failed' <<<"$state")"
    if [[ "$failed" != 0 ]]; then
        jq '[.results[] | select(.status == "Failed")]' <<<"$state" >&2
        test_failure=true
        test_failed "$failed $mode test(s) failed: $(jq -r '[.results[] | select(.status == "Failed")][0].fullName' <<<"$state")"
    fi
    group_passed="$(jq '.summary.passed' <<<"$state")"
    echo "Timing: $mode tests ($label) $((SECONDS - started)) s; longest: $(jq -r '[.results[]? | select(.duration != null)] | sort_by(-.duration) | .[:3] | map("\(.fullName) \(.duration | floor) s") | join(", ")' <<<"$state" 2>/dev/null || true)"
}

# The exact full names of the tests a test run leaves out as [Explicit], one
# per line, in $results/explicit.txt. `test list` marks a test [Explicit]
# only from its own run state, but a run also leaves out the tests whose
# method or fixture class has it (Pipeline's PipelineTestRunner.IsExplicit);
# the lists are resolved with these names (unity_test_plan.py --resolve)
# before anything is planned or checked. The Editor builds NUnit's test tree
# and names them (tools/ci/explicit-tests.eval, which says how); an answer
# that is missing or incomplete fails the check, and the tests it could not
# read are warnings in the log, still expected to run.
explicit_tests() {
    step="looking for [Explicit] tests"
    editor_read "$(<"$(dirname "$0")/explicit-tests.eval")" ||
        fail "Could not ask the Editor for the [Explicit] tests: $(first_lines "$unity_output")"
    python3 -I "$(dirname "$0")/unity_test_plan.py" --explicit-answer <<<"$unity_output" >"$results/explicit.txt" ||
        fail "The Editor's answer about [Explicit] tests is missing or incomplete: $(first_lines "$unity_output")"
}

# Lists the tests of mode $1 into $results/$1-list.json, one JSON object
# per test, and resolves which are [Explicit] into $results/$1-tests.json,
# which everything after uses. Fails the check unless the Editor listed at
# least one test: a list that failed or came back empty would otherwise skip
# every test of that mode and still post success (GPT's review of #352).
# Every tree that can be checked now has both test modes.
list_tests() {
    local list="$results/$1-list.json"
    step="listing the $1 tests"
    if ! unity_within 300 command test list --mode "$1" "${target[@]}" --format json >"$list" 2>"$list.err"; then
        cat "$list.err" >&2
        fail "Could not list the $1 tests: $(first_lines "$(cat "$list" "$list.err")")"
    fi
    jq -se 'length > 0 and all(type == "object" and (.FullName | type) == "string")' "$list" >/dev/null 2>&1 ||
        fail "The Editor listed no $1 tests: $(first_lines "$(cat "$list")")"
    python3 -I "$(dirname "$0")/unity_test_plan.py" --resolve "$list" "$results/explicit.txt" \
        >"$results/$1-tests.json" 2>"$results/$1-tests.err" || {
        cat "$results/$1-tests.err" >&2
        fail "Could not tell which $1 tests are [Explicit]: $(first_lines "$(sed 's/^unity_test_plan: //' "$results/$1-tests.err")")"
    }
}

editor_passed=0
explicit_tests
list_tests editor
plan_args=("$results/editor-tests.json")
editor_plan="$(python3 -I "$(dirname "$0")/unity_test_plan.py" "${plan_args[@]}")" ||
    fail "Could not plan the Edit Mode tests"
: >"$results/editor.json"

# The phases this run covers, for the TESTED line and the passed-tree record
# (R1 and R2). A phase counts once one of its requests ran: a tree without a
# physics replay test has no strict replay to cover, and its record must say
# so. A passed shortcut reports the phases of the record that stood in for
# the run instead (local-unity-check-result.sh).
phase_editmode=0
phase_playmode=0
phase_strict=0
phase_smoke=0

# The comma list of those phases, "none" when no phase ran.
run_phases() {
    local phases=""
    [[ "$phase_editmode" == 0 ]] || phases+="${phases:+,}editmode"
    [[ "$phase_playmode" == 0 ]] || phases+="${phases:+,}playmode"
    [[ "$phase_strict" == 0 ]] || phases+="${phases:+,}strict-replay"
    [[ "$phase_smoke" == 0 ]] || phases+="${phases:+,}smoke"
    echo "${phases:-none}"
}

# Runs the Edit Mode requests of one phase of the plan ("first" or "last").
run_editor_phase() {
    local kind phase type filter ran=0
    while IFS=$'\t' read -r kind phase type filter <&3; do
        [[ "$kind" == run && "$phase" == "$1" ]] || continue
        ran=1
        if [[ "$type" == - ]]; then
            run_group editor "all"
        else
            run_group editor "$filter" --filter-type "$type" --filter "$filter"
        fi
        editor_passed=$((editor_passed + group_passed))
    done 3<<<"$editor_plan"
    if [[ "$ran" == 1 ]]; then
        if [[ "$1" == first ]]; then phase_editmode=1; else phase_strict=1; fi
    fi
}

# The second half: the slow physics replays (the plan's "last" phase, about
# 5 minutes). The second worktree runs it when there is one; otherwise, or
# when it gave no result, it runs here.
run_second_half() {
    run_editor_phase last
}

# What ran is checked against the plan, not inferred from the filters: the
# Edit Mode results of both halves together, and every planned test must have
# Passed in whichever half ran it (#506). Without the maintainer's save, its
# trace test ends Skipped (Assert.Ignore), as the save section above says.
verify_editor_plan() {
    local verify_args=()
    [[ "$save_dir_set" == true ]] ||
        verify_args=(--allow-not-passed RiseAndSwine.Tests.Samples.PartSampleTests.MaintainerSaveOperationTraceMatches)
    if ! why="$(python3 -I "$(dirname "$0")/unity_test_plan.py" --verify "${plan_args[@]}" "$results/editor.json" ${verify_args[@]+"${verify_args[@]}"})"; then
        fail "The Edit Mode requests did not run and pass the planned tests: ${why:-see the log}"
    fi
}

# Waits for the second worktree's half and takes its result: returns 0 when
# it passed on the tree tested here, with the same build target (its Edit
# Mode results join this run's); fails the check when one of its tests
# failed; returns 1 when it gave no usable result, for its half to run here.
join_partner() {
    local code=0 kind first second third fourth fifth sixth seventh why mine
    step="the second worktree's half"
    wait "$partner_pid" || code=$?
    partner_pid=""
    spared_descendant=""
    kind="" first="" second="" third="" fourth="" fifth="" sixth="" seventh=""
    [[ ! -s "$partner_result" ]] || IFS=$'\t' read -r kind first second third fourth fifth sixth seventh <"$partner_result"
    mine="$(editor_identity || echo unknown)"
    case "$kind" in
        passed)
            # An unknown target is no match, even on both sides.
            if [[ "$first" != "$tested_tree" || "$third" != "$build_target_answer" || "$third" == unknown ]]; then
                echo "The second worktree tested tree $first with target $third, not $tested_tree with $build_target_answer: its half runs here"
                return 1
            fi
            # The same Unity Editor (version and executable, editor_identity;
            # DeepSeek's review of #509).
            if [[ -z "$fourth" || "$fourth" == unknown || "$fourth" != "$mine" ]]; then
                echo "The second worktree ran another Editor ($fourth): its half runs here"
                return 1
            fi
            # Its results as it copied them under its lock: the worktree's own
            # file may belong to its next holder by now.
            cat "$partner_result.editor.json" >>"$results/editor.json" || return 1
            editor_passed=$((editor_passed + second))
            [[ "$seventh" != 1 ]] || phase_strict=1
            echo "Second worktree: $second editor tests passed"
            # Its requests that ran twice count in this check's summary; a
            # retry that did not pass the second time failed its half.
            if [[ "$fifth" =~ ^[1-9][0-9]*$ ]]; then
                reload_retries=$((reload_retries + fifth))
                reload_retried="${reload_retried:+$reload_retried, }${sixth:-unknown test}"
                echo "Second worktree: $fifth request(s) retried once after Unity's pipeline reload error: ${sixth:-unknown test}"
            fi
            grep '^Timing: ' "$results/partner.log" | sed 's/^Timing: /Timing (second worktree): /' || true
            return 0
            ;;
        failure)
            # A test that failed there fails the check; a step before its
            # tests (its Editor, its checkout) says nothing about the PRs.
            # Only a test that failed on this tree, build target and Editor is
            # the PRs' failure; anything else, and that half runs here.
            if [[ "$second" == tests && "$third" == "$tested_tree" && "$fourth" == "$build_target_answer" &&
                "$fourth" != unknown && "$fifth" == "$mine" && "$fifth" != unknown ]]; then
                fail "$first (in the second worktree)"
            fi
            why="$first"
            ;;
        exited) why="$first" ;;
        *) why="exit $code: $(first_lines "$(tail -n 3 "$results/partner.log" 2>/dev/null)")" ;;
    esac
    echo "The second worktree gave no result ($why): its half runs here"
    return 1
}

# Smoke test: splash screen to main menu without console errors. Each wait
# polls 30 times, 2 s apart (a minute; the menu takes seconds), and gives up
# after SMOKE_WAIT_SECONDS however long the polls take, or at once when the
# Editor has exited.
smoke_test() {
    SMOKE_WAIT_SECONDS="${SMOKE_WAIT_SECONDS:-300}"
    step="the Play mode smoke test"
    editor_eval 'UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scene/Scenes/UI/SplashScreen.unity"); return "ok";' >/dev/null
    unity_read 120 command console status "${target[@]}" --format json || fail "Could not read the console cursor"
    cursor="$(jq -r '.cursor' <<<"$unity_output")"
    unity_within 120 command editor.playmode start "${target[@]}" >/dev/null
    scene=""
    deadline=$((SECONDS + SMOKE_WAIT_SECONDS))
    for _ in $(seq 1 30); do
        nap_before 2 "$deadline"
        # No poll starts once the time is up, and an answer that comes back after
        # it is not taken (GPT's review of #352).
        [[ "$SECONDS" -lt "$deadline" ]] || break
        editor_read 'return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;' "$(seconds_before 30 "$deadline")" 0 || true
        if [[ "$SECONDS" -gt "$deadline" ]]; then
            scene="no answer within $SMOKE_WAIT_SECONDS s"
            break
        fi
        scene="$(tail -n 1 <<<"$unity_output")"
        [[ "$scene" == MainMenu ]] && break
        ! editor_gone || editor_exited
    done
    nap "$SETTLE_SECONDS"
    [[ "$scene" == MainMenu ]] || { unity_within 120 command editor.playmode stop "${target[@]}" >/dev/null || true; fail "Play mode did not reach the main menu (stuck in $scene)"; }

    # Open level 1-1 from the main menu and wait for the construction screen.
    editor_eval 'RiseAndSwine.Core.Singleton<RiseAndSwine.Core.GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0); return "ok";' >/dev/null
    level=""
    deadline=$((SECONDS + SMOKE_WAIT_SECONDS))
    for _ in $(seq 1 30); do
        nap_before 2 "$deadline"
        [[ "$SECONDS" -lt "$deadline" ]] || break
        editor_read 'var lm = UnityEngine.Object.FindAnyObjectByType<RiseAndSwine.Levels.LevelManager>(); return lm != null ? lm.gameState.ToString() : "none";' "$(seconds_before 30 "$deadline")" 0 || true
        if [[ "$SECONDS" -gt "$deadline" ]]; then
            level="no answer within $SMOKE_WAIT_SECONDS s"
            break
        fi
        level="$(tail -n 1 <<<"$unity_output")"
        [[ "$level" == Building ]] && break
        ! editor_gone || editor_exited
    done
    unity_read 120 command console get --since "$cursor" --level error "${target[@]}" --format json || fail "Could not read the console"
    errors="$unity_output"
    unity_within 120 command editor.playmode stop "${target[@]}" >/dev/null
    # Leave no game scene open: pressing Play in the Editor would boot the game
    # from it, on the everyday save. The test runs do not depend on this (the
    # test framework enters Play mode from a new empty scene of its own, which
    # holds its test controller), but whoever uses the Editor next might.
    editor_eval 'UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single); return "ok";' >/dev/null ||
        fail "Could not close the smoke test's scene"
    count="$(jq '.entries | length' <<<"$errors")"
    [[ "$level" == Building ]] || fail "Level 1-1 did not reach the construction screen (LevelManager: $level)"
    if [[ "$count" -gt 0 ]]; then
        jq '.entries' <<<"$errors" >&2
        fail "$count console error(s) in Play mode: $(jq -r '.entries[0].message' <<<"$errors" | cut -c1-80)"
    fi
}

# The first half: the quick Edit Mode tests (the plan's "first" phase) and
# the Play Mode tests, here; not in the second worktree's half.
playmode_passed=0
if [[ "$part" == false ]]; then
    run_editor_phase first

    playmode_passed=0
    list_tests playmode
    # Play mode reloads the domain, which drops a synchronous request, so
    # start each run and poll its status. [Explicit] tests are left out.
    # Each Play mode test assembly runs in its own request, so its own play
    # session, so no assembly sees another's leftover state.
    assemblies="$(jq -rs 'map(select(.Explicit | not) | .Assembly) | unique | sort_by(if test("PhysicsReplay") then 0 else 1 end) | .[]' "$results/playmode-tests.json")"
    [[ -n "$assemblies" ]] || fail "The Editor listed no Play Mode test that is not [Explicit]"
    : >"$results/playmode.json"
    # Read the list on fd 3: the unity commands inside the loop read stdin.
    while IFS= read -r assembly <&3; do
        run_group playmode "$assembly" --filter-type Assembly --filter "$assembly"
        playmode_passed=$((playmode_passed + group_passed))
    done 3<<<"$assemblies"
    # What ran is checked against the list, as for the Edit Mode tests: every
    # listed test that is not [Explicit] ran once and Passed, and nothing else
    # ran. Before this, a Play Mode request that ran fewer tests than listed, or
    # whose tests all came back Skipped, went unnoticed.
    if ! why="$(python3 -I "$(dirname "$0")/unity_test_plan.py" --verify "$results/playmode-tests.json" "$results/playmode.json")"; then
        fail "The Play Mode requests did not run and pass the listed tests: ${why:-see the log}"
    fi
    phase_playmode=1
fi

if [[ "$part" == true ]]; then
    # Its tests only on the build target the other run tested with: a wrong
    # one is no result, not a test failure.
    refresh_build_target 60
    [[ "$build_target_answer" != unknown && "$build_target_answer" == "${LOCAL_UNITY_CHECK_PART_TARGET:-}" ]] ||
        fail "the second worktree's Editor has build target $build_target_answer, not ${LOCAL_UNITY_CHECK_PART_TARGET:-unknown}"
    # The tests have their own time limits; the setup's ends here.
    touch "$part_setup_done"
    run_second_half
    if [[ "$save_dir_set" == true ]]; then
        step="clearing the maintainer's save"
        clear_save_baseline || fail "Could not clear RS_SAVE_DIR in the Editor"
    fi
    still_locked || exit 1
    refresh_build_target 60
    # Copied while this run still holds the worktree's lock.
    cp "$results/editor.json" "$part_result.editor.json"
    # With the requests it ran twice (with_one_reload_retry), which the other
    # run's summary names as its own, and the phases its half covered (it
    # never writes a TESTED line itself).
    printf 'passed\t%s\t%s\t%s\t%s\t%s\t%s\t%s\n' "$tested_tree" "$editor_passed" "$build_target_answer" \
        "$(editor_identity || echo unknown)" "$reload_retries" "$reload_retried" "$phase_strict" >"$part_result"
    echo "Second worktree's half passed: $editor_passed editor tests"
    exit 0
fi
if [[ -z "$partner" ]]; then
    run_second_half
    verify_editor_plan
    smoke_test
    phase_smoke=1
else
    # The smoke test while the second worktree runs its half.
    smoke_test
    phase_smoke=1
    join_partner || run_second_half
    verify_editor_plan
fi
if [[ "$save_dir_set" == true ]]; then
    step="clearing the maintainer's save"
    clear_save_baseline || fail "Could not clear RS_SAVE_DIR in the Editor"
fi

summary="$summary, $editor_passed editor tests passed"
summary="$summary, $playmode_passed playmode tests passed"
# The planned tests that did not pass and were allowed not to (verified
# above: ALLOWED_NOT_PASSED in unity_test_plan.py, the save trace without the
# maintainer's save), named so a pass does not read as every test passing.
not_passed="$(jq -rs '[.[].results[]? | select(.status != "Passed") | "\(.fullName) (\(.status))"] | unique | "\(length)\t\(join(", "))"' \
    "$results/editor.json" "$results/playmode.json" 2>/dev/null || true)"
if [[ -n "$not_passed" && "${not_passed%%$'\t'*}" != 0 ]]; then
    summary="$summary, ${not_passed%%$'\t'*} allowed not to pass: ${not_passed#*$'\t'}"
fi
[[ "$save_dir_set" == false ]] || summary="$summary (with the maintainer's save)"
summary="$summary, main menu and level 1-1 reached with no errors"

# A check whose lock passed on (its wrapper was killed while it ran) has
# shared the Editor with the next holder: its result cannot be trusted.
still_locked || exit 1

# Recorded before the statuses are posted: a post that fails is then made
# by the next check of the same head, in seconds. Only the tree that ran:
# a batch's whole merge, not each member's part of it.
if [[ "$batch" == true ]]; then
    tested="batch ${merged_label% } on $(date '+%m-%d %H:%M')"
else
    tested="#${check_prs[0]} alone on $(date '+%m-%d %H:%M')"
fi
# The phases this run covered (R2) and the key the tree passed under.
pass_phases="$(run_phases)"
# Not recorded when the Editor's build target is unknown: such a key would
# match another check whose target was unknown too. The TESTED line is
# written either way: the queue needs the tree and the base, not the key.
refresh_build_target 60
pass_key="$(checks_key "$(dirname "$0")")"
tested_members=()
if [[ "${check_prs[0]:-}" != main ]]; then
    for i in "${!check_prs[@]}"; do
        tested_members+=("${check_prs[$i]}:${check_heads[$i]}")
    done
fi
if [[ "$build_target_answer" == unknown ]]; then
    echo "The Editor's build target is unknown: the trees that passed are not recorded" >&2
else
    record_passed_tree "$tested_tree" "$pass_key" "$pass_phases" "$tested" ||
        echo "Could not record the tree that passed in $passed_trees" >&2
fi
# A request that ran twice (with_one_reload_retry in unity-test-run.sh) is
# said first, where the 140 characters of a status description keep it; its
# tests are named last.
retry_note="$(reload_retry_note)"
[[ -z "$retry_note" ]] || summary="$retry_note; $summary, retried: $reload_retried"

# The statuses first. The one line the merge queue merges on (R1) is written
# only after every one of them is posted: the queue takes the line with a
# passing exit code, so a gh failure must not leave a pass line behind.
if [[ "$batch" == true ]]; then
    for i in "${!check_prs[@]}"; do
        others=""
        for j in "${!check_prs[@]}"; do
            if [[ "$i" != "$j" ]]; then
                others+=" #${check_prs[$j]}"
            fi
        done
        status "${check_heads[$i]}" success "$(batch_description "$others" "$summary" "$retry_note")"
    done
else
    status "$head" success "$summary"
fi
write_pass "$pass_phases" "$tested_tree" "$base_commit" "$pass_key" ${tested_members[@]+"${tested_members[@]}"}

if [[ "$batch" == true ]]; then
    echo "$summary"
    echo "PASSED batch: ${merged_label% }"
else
    echo "$summary"
fi
