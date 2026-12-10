#!/usr/bin/env bash
# Runs the Unity checks for one pull request, or for a batch of pull requests,
# in the integration worktree and reports them on each PR head commit as the
# `local-unity-tests` status.
#
# Usage: tools/ci/local-unity-check.sh <pr-number> [<pr-number> ...] [integration-worktree]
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
# posts success with a short summary. When every file Unity reads that the
# merge changes is C# edited in place and every assembly compiles to main's
# IL, it leaves out the Play Mode tests, the physics replays and the full
# rebake and parity check, whose results cannot differ from main's ("Test
# selection" below). A failed batch posts nothing beyond
# those conflicts and exits 2 (3 when nothing merged), with the PRs to run
# alone on its last line. When the Editor exits under the check (a crash),
# that is no PR's result: nothing more is posted, the last line says
# "Unity Editor exited during <step> (see <log>)" and the script exits 4, for
# the caller to run the same check again.
#
# The merge queue (~/rs-logs/run-check.sh) runs main's copy of this script,
# not the PR's. A PR that changes this script, unity-test-run.sh,
# unity_test_plan.py, explicit-tests.eval or affected.py must be checked once
# with its own copy: from a worktree of the
# PR's branch, holding the queue's lock as run-check.sh does, run
#   tools/ci/local-unity-check.sh <pr> <integration-worktree>
# and record the result on the PR.
set -euo pipefail
# The IL proof's scratch folder: empty until this run makes one, so the exit
# handler never deletes a folder named by the environment (GPT-6.2-Astra's
# re-check of #502).
il_work=""

if ! python3 -I "$(dirname "$0")/editor_lock.py" --check 2>/dev/null; then
    exec python3 -I "$(dirname "$0")/editor_lock.py" -- "$0" "$@"
fi

usage() {
    echo "usage: $0 <pr-number> [<pr-number> ...] [integration-worktree]" >&2
    exit 2
}

prs=()
project=""
for arg in "$@"; do
    if [[ "$arg" =~ ^[1-9][0-9]*$ ]]; then
        prs+=("$arg")
    elif [[ -z "$project" ]]; then
        project="$arg"
    else
        usage
    fi
done
[[ ${#prs[@]} -gt 0 ]] || usage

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
results="$project/Logs/local-unity-check"
mkdir -p "$results"

# worktree_reset, merge_head, merge_conflicts_with, worktree_silence and
# the trees that passed (head_passed, record_passed_tree).
# shellcheck source=tools/ci/local-unity-check-worktree.sh
source "$(dirname "$0")/local-unity-check-worktree.sh"
passed_trees="$results/passed-trees.txt"
passed_level_inputs="$results/passed-level-inputs.txt"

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

# gh and git fetch run interruptibly too (read_output): they can stall on
# the network, and a signal must not wait for them (GPT's review of #352).
read_output gh repo view --json nameWithOwner --jq .nameWithOwner
repo="$command_output"

heads=()
changes=()
for pr in "${prs[@]}"; do
    read_output gh pr view "$pr" --json headRefOid --jq .headRefOid
    head="$command_output"
    heads+=("$head")
    # Diff locally: GitHub refuses to list the files of a pull request that
    # changes more than 300. An empty list means "run everything" in
    # affected.py, which is the safe answer when the diff cannot be read.
    if ! interruptibly git -C "$project" fetch -q origin main "refs/pull/$pr/head" ||
        ! changed="$(git -C "$project" diff --name-only "origin/main...$head")"; then
        changed=""
    fi
    changes+=("$changed")
done

status() {
    still_locked || return 0
    # GitHub rejects a description longer than 140 characters.
    local description="$3"
    if [[ ${#description} -gt 140 ]]; then
        description="${description:0:137}..."
    fi
    interruptibly gh api -X POST "repos/$repo/statuses/$1" -f state="$2" -f context=local-unity-tests \
        -f description="$description" >/dev/null
}

# What the check is doing, for the message when the Editor exits under it.
step="the check"

# Ends the check when the Editor exited under it: nothing is posted, the
# exit handler prints the message last, and the exit code says so.
editor_exited() {
    exit_message="$(editor_exited_message "$step")"
    exit "$EDITOR_EXITED"
}

retry=""
fail() {
    # Whatever failed, an Editor that has exited explains it: the PR's
    # result is not known (a dead Editor answers every request with an error,
    # or with the last run's status).
    if declare -p target >/dev/null 2>&1 && editor_gone; then
        editor_exited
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

# A pull request that changes no file Unity reads (notes, docs, workflows,
# most of tools/) cannot change what Unity compiles or tests: report success
# without checking it out. The rule and its exceptions are in affected.py.
# Set LOCAL_UNITY_CHECK_FORCE=1 to run anyway.
batch_prs=()
batch_heads=()
batch_changes=()
for i in "${!prs[@]}"; do
    pr="${prs[$i]}"
    if [[ "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 ]] &&
        [[ "$(python3 -I "$(dirname "$0")/affected.py" unity <<<"${changes[$i]}")" == no ]]; then
        status "${heads[$i]}" success "Skipped: the PR changes no file Unity reads"
        if [[ "$batch" == true ]]; then
            echo "#$pr skipped: the PR changes no file Unity reads"
        else
            echo "Skipped: the PR changes no file Unity reads"
        fi
        continue
    fi
    # Its merge with main has the same files as a tree that passed: the
    # result cannot differ. Alone, it is not run again. In a batch it is
    # still merged, so the later members are tested on top of it as the
    # merge queue will merge them; only its own status comes from the
    # record, so a failure of the batch does not send it back to be run.
    if [[ "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 ]] && passed="$(head_passed "${heads[$i]}" "$(checks_key "$(dirname "$0")")")"; then
        status "${heads[$i]}" success "Same files as a check that passed: $passed"
        if [[ "$batch" == false ]]; then
            echo "Skipped: same files as a check that passed: $passed"
            continue
        fi
        echo "#$pr: same files as a check that passed ($passed); merged into the batch all the same"
    fi
    batch_prs+=("$pr")
    batch_heads+=("${heads[$i]}")
    batch_changes+=("${changes[$i]}")
    retry+="#$pr "
done
retry="${retry% }"

if [[ ${#batch_prs[@]} -eq 0 ]]; then
    exit 0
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
    # The IL proof's scratch folder, only the one this run made (mktemp),
    # when the check ended during the proof (its own cleanup does not run
    # when it is killed). It is this run's alone, so the lock is not needed.
    [[ -z "${il_work:-}" ]] || rm -rf "$il_work"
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
    worktree_reset || true
    worktree_silence || true
}

# The message the check ends with, printed after everything the exit
# handler says, so it is the last line (run-check.sh reports the last line).
exit_message=""
on_exit() {
    local status=$?
    second_signal_exits
    # A unity call or a sleep the signal cut short.
    end_descendants TERM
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
check_changes=()

# The checkout and merges below write the worktree.
still_locked || exit 1
if [[ "$batch" == false ]]; then
    head="${batch_heads[0]}"
    check_prs=("${batch_prs[0]}")
    check_heads=("${batch_heads[0]}")
    check_changes=("${batch_changes[0]}")
    status "$head" pending "Running Unity compile and tests on the maintainer's Mac"
    # Test what merging would put on main, not the head alone: a PR that is
    # green on its own can still break main together with what merged since
    # it branched (two PRs that each pass and fail together).
    interruptibly git -C "$project" fetch --quiet origin main "$head" || fail "could not fetch #${check_prs[0]} or origin/main"
    worktree_reset || fail "could not reset the integration worktree to origin/main"
    base_commit="$(git -C "$project" rev-parse HEAD)"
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
    # origin/main. A throwaway identity keeps the maintainer's config out of
    # it. Nothing is pushed and no branch is created.
    interruptibly git -C "$project" fetch --quiet origin main || fail "could not fetch origin/main"
    for i in "${!batch_prs[@]}"; do
        if ! interruptibly git -C "$project" fetch --quiet origin "${batch_heads[$i]}"; then
            fail "could not fetch #${batch_prs[$i]}"
        fi
    done

    # From the reset to worktree_silence only local git commands run, so the
    # Editor has no reason to read the checkout while its audio is on.
    worktree_reset || fail "could not reset the integration worktree to origin/main"
    base_commit="$(git -C "$project" rev-parse HEAD)"

    merged_prs=()
    merged_heads=()
    merged_changes=()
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
            merged_changes+=("${batch_changes[$i]}")
        elif [[ "$merged" == 1 ]]; then
            batch_conflicts="$merge_conflicts"
            alone=0
            merge_conflicts_with origin/main "$sha" || alone=$?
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
    # posted now and it is not run alone. If the post fails, a solo run
    # posts it.
    for i in "${!main_conflict_prs[@]}"; do
        pr="${main_conflict_prs[$i]}"
        if status "${main_conflict_heads[$i]}" failure "Conflicts with main, merge main into the branch: ${main_conflict_files[$i]}"; then
            echo "#$pr conflicts with main in ${main_conflict_files[$i]}: merge main into the branch" >&2
            retry=" $retry "
            retry="${retry/ #$pr / }"
            retry="${retry# }"
            retry="${retry% }"
        else
            echo "#$pr conflicts with main in ${main_conflict_files[$i]}; its status could not be posted, run alone" >&2
        fi
    done

    if [[ ${#merged_prs[@]} -eq 0 ]]; then
        echo "BATCH EMPTY, run alone: $retry" >&2
        exit 3
    fi

    check_prs=("${merged_prs[@]}")
    check_heads=("${merged_heads[@]}")
    check_changes=("${merged_changes[@]}")
    # Only the whole merge is tested, not each member's part of it.
    tested_tree="$(git -C "$project" rev-parse 'HEAD^{tree}')"
    merged_label=""
    for pr in "${merged_prs[@]}"; do
        merged_label+="#$pr "
    done
    echo "Running Unity checks on a merge of origin/main and ${merged_label% }"
fi

# Test selection. The tests of what runs in the Editor (the Play Mode tests,
# the PhysicsReplay replays, the full rebake and parity check) are left out
# only when the IL proof shows that what they run and read is main's: every
# file Unity reads that the tested tree changes is C# edited in place, and
# every first-party assembly compiles to the same IL as main's (affected.py
# runtime-tests; the test selection note says why that is enough and why
# narrower rules were not taken). The Edit Mode tests (the names-are-data
# guards among them) and the smoke test always run. The proof compiles both
# trees outside Unity, so it runs in the background while the Editor
# compiles; its answer is read before the Edit Mode tests are planned. A
# whole batch is one tree, so its selection covers every member at once.
# Two more conditions are checked once the Editor has compiled: it compiled
# with the options the proof used (same-compile-config), and main's Unity
# inputs passed the runtime tests in full under this checks key. The proof's
# scratch folder is this run's own (mktemp), so nothing a killed run left
# running can write into the next run's. LOCAL_UNITY_CHECK_FORCE=1 makes no
# proof: every test runs.
il_work=""
proof_pid=""
proof_started=$SECONDS
same_runtime=no
: >"$results/il-proof.answer"
: >"$results/il-proof.why"
if [[ "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 ]] && il_work="$(mktemp -d "${TMPDIR:-/tmp}/rs-il-proof.XXXXXX")"; then
    python3 -I "$(dirname "$0")/affected.py" runtime-tests "$project" "$base_commit" "$(git -C "$project" rev-parse HEAD)" \
        "$il_work" --log "$results/il-proof.txt" >"$results/il-proof.answer" 2>"$results/il-proof.why" </dev/null &
    proof_pid=$!
fi

target=(--project-path "$project" --no-banner)
# The CLI gives an eval 30 s, which an Editor still importing a large checkout
# (a level rebake, a reserialization) can exceed before it runs the first line.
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
step="the recompile"
unity_within 1800 recompile "$project" --no-banner >"$results/compile.txt" 2>&1 || true
editor_ready "the recompile"
unity_read 120 command script recompile_status "${target[@]}" --format json || fail "Could not read the compile result"
compile="$unity_output"
if [[ "$(jq -r '.failed' <<<"$compile")" == true ]]; then
    # The details go to the caller's log: the files under $results are
    # overwritten by the next run.
    jq '.errors' <<<"$compile" >&2
    fail "Compile errors: $(jq -r '.errors[0] | if type == "object" then .message else . end // "see log"' <<<"$compile" | cut -c1-100)"
fi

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
# What this Editor asks of the compiler, now that it has compiled the tree
# under test; part of the key of a full pass (see the IL proof below).
compile_config="$(python3 -I "$(dirname "$0")/affected.py" compile-config-key "$project" 2>/dev/null || true)"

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

# The full level rebake is [Explicit]: it takes minutes, and only a change to
# what the level baker reads can fail it. Run it once for the whole tree when
# any member needs it. The tree's own affected.py decides, with the input list
# its baker wrote; a tree from before the level baker has no level-bake check,
# and the error then means "not needed". The full baked level parity check
# (also [Explicit], about 20 minutes) runs when the bakes can change or the
# check itself changed (affected.py level-parity, which a tree from before it
# also does not know).
bake=no
parity=no
for i in "${!check_prs[@]}"; do
    if [[ "$(python3 -I "$project/tools/ci/affected.py" level-bake <<<"${check_changes[$i]}" 2>/dev/null || true)" == yes ]]; then
        bake=yes
    fi
    if [[ "$(python3 -I "$project/tools/ci/affected.py" level-parity <<<"${check_changes[$i]}" 2>/dev/null || true)" == yes ]]; then
        parity=yes
    fi
done
# A rebake or parity check that passed on the same Unity inputs, under the
# same checks key, is not run again (record_passed_level_inputs explains
# why that is safe). With the parity check left out, the replays it covers
# run in the Edit Mode tests, as for any check that does not need it. The
# tree's own affected.py computes the key; a tree without the command
# gives none and runs both as chosen. LOCAL_UNITY_CHECK_FORCE=1 reuses no
# earlier pass: it runs the phases chosen above, and does not add one that
# the PR's files do not select.
level_key="$(python3 -I "$project/tools/ci/affected.py" unity-inputs-key "$project" 2>/dev/null || true)"
checks="$(checks_key "$(dirname "$0")")"
bake_reused="" parity_reused=""
if [[ "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 && -n "$level_key" ]]; then
    if [[ "$bake" == yes ]] && bake_reused="$(passed_level_inputs "$level_key" "$checks" bake)"; then
        bake=no
        echo "Full level rebake: not run, the same Unity inputs passed it in $bake_reused"
    fi
    if [[ "$parity" == yes ]] && parity_reused="$(passed_level_inputs "$level_key" "$checks" parity)"; then
        parity=no
        echo "Full baked level parity check: not run, the same Unity inputs passed it in $parity_reused"
    fi
fi

# The IL proof's answer (see "Test selection" above). Anything but a clear
# "no" runs every test.
if [[ -n "$proof_pid" ]]; then
    step="waiting for the IL proof"
    waited=$SECONDS
    proof_status=0
    wait "$proof_pid" || proof_status=$?
    proof_pid=""
    rm -rf "$il_work"
    il_work=""
    echo "Timing: IL proof answered $((SECONDS - proof_started)) s after it started, $((SECONDS - waited)) s of that waited for"
    why="$( (tail -n 1 "$results/il-proof.why" 2>/dev/null || true) | sed 's/^runtime-tests: [a-z]* (//; s/)$//')"
    answer="$(cat "$results/il-proof.answer" 2>/dev/null || true)"
    if [[ "$proof_status" != 0 || "$answer" != no ]]; then
        echo "Test selection: every test (${why:-the IL proof gave no answer, exit $proof_status})"
    else
        # The proof holds for the compiler options it used, which must be
        # the ones this Editor just compiled with (another build target or
        # other defines compile other #if branches).
        config_why="$( (python3 -I "$(dirname "$0")/affected.py" same-compile-config "$project" "$base_commit" 2>&1 >"$results/il-proof.config") || true)"
        # The skipped tests run what they ran on main: that is only a pass
        # if main's Unity inputs passed them in full, under these scripts,
        # this Editor, this macOS and save baseline (the checks key).
        # The record carries this Editor's compiler configuration
        # (compile_config_key, set after the recompile): a pass made with
        # other defines is not one for this configuration.
        main_key="$(python3 -I "$(dirname "$0")/affected.py" unity-inputs-key "$project" "$base_commit" 2>/dev/null || true)"
        main_passed=""
        [[ -z "$main_key" || -z "$compile_config" ]] ||
            main_passed="$(passed_level_inputs "$main_key" "$checks-config-$compile_config" runtime || true)"
        if [[ "$(cat "$results/il-proof.config" 2>/dev/null || true)" != yes ]]; then
            echo "Test selection: every test (the IL is main's, but ${config_why#same-compile-config: no })"
        elif [[ -z "$main_passed" ]]; then
            echo "Test selection: every test (the IL is main's, but main's Unity inputs have no full pass under these checks and this compiler configuration: $why)"
        else
            same_runtime=yes
            # The full rebake and parity check this tree selects are left
            # out only when main's full pass ran them too: a full pass
            # whose PRs did not select them says nothing about them.
            skipped="Play Mode tests, PhysicsReplay replays"
            if [[ "$bake" == yes ]]; then
                if passed_level_inputs "$main_key" "$checks-config-$compile_config" bake >/dev/null; then
                    bake=no
                    skipped="$skipped, full rebake"
                fi
            else
                skipped="$skipped, full rebake (not selected)"
            fi
            if [[ "$parity" == yes ]]; then
                if passed_level_inputs "$main_key" "$checks-config-$compile_config" parity >/dev/null; then
                    parity=no
                    skipped="$skipped, parity check"
                fi
            else
                skipped="$skipped, parity check (not selected)"
            fi
            echo "Test selection: not run: $skipped; $why; main's Unity inputs passed in full in $main_passed"
        fi
    fi
else
    selected="Edit Mode, Play Mode, PhysicsReplay replays"
    [[ "$bake" == no ]] || selected="$selected, full rebake"
    [[ "$parity" == no ]] || selected="$selected, parity check"
    echo "Test selection: $selected (LOCAL_UNITY_CHECK_FORCE=1 or no scratch folder for the IL proof: no IL proof; a full rebake or parity check the files do not select is not added)"
fi

# Tests (the test assemblies may not exist yet on older branches), through
# unity-test-run.sh, sourced above: a request that never started must not
# read as the previous run's result. The quickest go first, so a failure
# ends the check within minutes: the quick Edit Mode tests, the Play Mode
# tests, the full rebake, then the slow Play mode physics replays (Edit Mode
# tests that enter Play mode themselves), and the full parity check last.
# unity_test_plan.py splits the Edit Mode tests by category, and leaves out the
# replays the parity check asserts again when it runs.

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
    [[ "$(jq -r '.status // empty' <<<"$state")" == completed ]] || fail "$mode tests ($label) did not finish: $(jq -r '.status // "no status"' <<<"$state")"
    if why="$(group_ran_nothing "$state")"; then
        fail "$mode tests ($label) did not run: $why"
    fi
    failed="$(jq '.summary.failed' <<<"$state")"
    if [[ "$failed" != 0 ]]; then
        jq '[.results[] | select(.status == "Failed")]' <<<"$state" >&2
        fail "$failed $mode test(s) failed: $(jq -r '[.results[] | select(.status == "Failed")][0].fullName' <<<"$state")"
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
[[ "$parity" == no ]] || plan_args+=(--parity)
[[ "$same_runtime" == no ]] || plan_args+=(--same-runtime)
editor_plan="$(python3 -I "$(dirname "$0")/unity_test_plan.py" "${plan_args[@]}")" ||
    fail "Could not plan the Edit Mode tests"
editor_skipped="$(grep -c '^skip' <<<"$editor_plan" || true)"
: >"$results/editor.json"

# Runs the Edit Mode requests of one phase of the plan ("first" or "last").
run_editor_phase() {
    local kind phase type filter
    while IFS=$'\t' read -r kind phase type filter <&3; do
        [[ "$kind" == run && "$phase" == "$1" ]] || continue
        if [[ "$type" == - ]]; then
            run_group editor "all"
        else
            run_group editor "$filter" --filter-type "$type" --filter "$filter"
        fi
        editor_passed=$((editor_passed + group_passed))
    done 3<<<"$editor_plan"
}

run_editor_phase first

playmode_passed=0
# The Play Mode tests, unless the IL proof left them out (same_runtime).
if [[ "$same_runtime" == no ]]; then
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
    # listed test that is not [Explicit] ran once, and nothing else did. Before
    # this, a Play Mode request that ran fewer tests than listed went unnoticed.
    if ! why="$(python3 -I "$(dirname "$0")/unity_test_plan.py" --verify "$results/playmode-tests.json" "$results/playmode.json")"; then
        fail "The Play Mode requests did not run the listed tests: ${why:-see the log}"
    fi
fi

if [[ "$bake" == yes ]]; then
    started=$SECONDS
    step="the full level rebake"
    run_named_test LevelBakeTests.RebakingEveryLevelChangesNoFile
    state="$test_state"
    printf '%s\n' "$state" >"$results/level-bake.json"
    if ! why="$(named_test_passed "$state" LevelBakeTests.RebakingEveryLevelChangesNoFile)"; then
        jq '[.results[]? | select(.status == "Failed")]' <<<"$state" >&2
        fail "The full level rebake failed ($why): if files changed, run LevelBaker.BakeAll() and commit what it writes"
    fi
    echo "Timing: full level rebake $((SECONDS - started)) s"
fi

run_editor_phase last
# What ran is checked against the plan, not inferred from the filters.
if ! why="$(python3 -I "$(dirname "$0")/unity_test_plan.py" --verify "${plan_args[@]}" "$results/editor.json")"; then
    fail "The Edit Mode requests did not run the planned tests: ${why:-see the log}"
fi

if [[ "$parity" == yes ]]; then
    started=$SECONDS
    step="the baked level parity check"
    run_named_test PhysicsReplayTests.BakedLevelsMatchBytes
    state="$test_state"
    printf '%s\n' "$state" >"$results/level-parity.json"
    if ! why="$(named_test_passed "$state" PhysicsReplayTests.BakedLevelsMatchBytes)"; then
        jq '[.results[]? | select(.status == "Failed")]' <<<"$state" >&2
        fail "The baked level parity check failed ($why): see Library/PhysicsReplay/level-source-check.md"
    fi
    echo "Timing: full baked level parity check $((SECONDS - started)) s"
fi
if [[ "$save_dir_set" == true ]]; then
    step="clearing the maintainer's save"
    clear_save_baseline || fail "Could not clear RS_SAVE_DIR in the Editor"
fi

if [[ "$same_runtime" == yes ]]; then
    # Its status says so first: GitHub cuts a description at 140 characters.
    summary="IL same as main: no Play Mode tests or replays, $summary, $editor_passed editor tests passed"
elif [[ "$editor_skipped" -gt 0 ]]; then
    summary="$summary, $editor_passed editor tests passed ($editor_skipped left to the parity check)"
else
    summary="$summary, $editor_passed editor tests passed"
fi
[[ "$same_runtime" == yes ]] || summary="$summary, $playmode_passed playmode tests passed"
[[ "$bake" == no ]] || summary="$summary, every level rebaked to the same bytes"
[[ -z "$bake_reused" ]] || summary="$summary, the same Unity inputs rebaked as in $bake_reused"
[[ "$parity" == no ]] || summary="$summary, every baked level loads as its binary data"
[[ -z "$parity_reused" ]] || summary="$summary, level parity as in $parity_reused"
[[ "$save_dir_set" == false ]] || summary="$summary (with the maintainer's save)"

# Smoke test: splash screen to main menu without console errors. Each wait
# polls 30 times, 2 s apart (a minute; the menu takes seconds), and gives up
# after SMOKE_WAIT_SECONDS however long the polls take, or at once when the
# Editor has exited.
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
count="$(jq '.entries | length' <<<"$errors")"
[[ "$level" == Building ]] || fail "Level 1-1 did not reach the construction screen (LevelManager: $level)"
if [[ "$count" -gt 0 ]]; then
    jq '.entries' <<<"$errors" >&2
    fail "$count console error(s) in Play mode: $(jq -r '.entries[0].message' <<<"$errors" | cut -c1-80)"
fi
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
# A tree that passed without its runtime tests says so in the record, and so
# in the status of a head found to have the same files later. Its result is
# the tree's all the same: the proof showed that those tests run exactly
# what they ran on main (the test selection note).
# A pass without the runtime tests is recorded under its own key, which no
# lookup asks for: it never stands in for a full pass, neither for the same
# tree (head_passed) nor as main's full pass for the next proof.
pass_key="$(checks_key "$(dirname "$0")")"
if [[ "$same_runtime" == yes ]]; then
    tested="$tested (runtime tests left out: IL same as main)"
    pass_key="$pass_key-without-runtime-tests"
fi
record_passed_tree "$tested_tree" "$pass_key" "$tested" ||
    echo "Could not record the tree that passed in $passed_trees" >&2
level_checks=""
[[ "$bake" == no ]] || level_checks="bake"
[[ "$parity" == no ]] || level_checks="${level_checks:+$level_checks,}parity"
record_passed_level_inputs "$level_key" "$checks" "$level_checks" "$tested" ||
    echo "Could not record the level inputs that passed in $passed_level_inputs" >&2
# A full pass of the runtime tests, keyed by this script's own Unity inputs
# key of the tree and by the checks key with the compiler configuration:
# what a later proof on top of this tree asks for, with the rebake and
# parity check when they ran in it.
if [[ "$same_runtime" == no && -n "$compile_config" ]]; then
    runtime_key="$(python3 -I "$(dirname "$0")/affected.py" unity-inputs-key "$project" 2>/dev/null || true)"
    record_passed_level_inputs "$runtime_key" "$checks-config-$compile_config" "runtime${level_checks:+,$level_checks}" "$tested" ||
        echo "Could not record the runtime pass in $passed_level_inputs" >&2
fi

if [[ "$batch" == true ]]; then
    for i in "${!check_prs[@]}"; do
        others=""
        for j in "${!check_prs[@]}"; do
            if [[ "$i" != "$j" ]]; then
                others+=" #${check_prs[$j]}"
            fi
        done
        description="passed in batch"
        if [[ -n "$others" ]]; then
            description="passed in batch with${others}"
        fi
        full="$description: $summary"
        if [[ ${#full} -le 140 ]]; then
            description="$full"
        fi
        if [[ ${#description} -gt 140 ]]; then
            description="${description:0:137}..."
        fi
        status "${check_heads[$i]}" success "$description"
    done
    echo "$summary"
    echo "PASSED batch: ${merged_label% }"
else
    status "$head" success "$summary"
    echo "$summary"
fi
