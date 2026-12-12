# Sourced by local-unity-check.sh and its test (test_local_unity_check.py):
# resets the integration worktree and merges pull request heads into it.
# Expects $project to name the worktree. Nothing here needs Unity or GitHub.
# The callers read merge_conflicts and merge_error.
# shellcheck shell=bash disable=SC2034,SC2154

# Untracked paths the reset keeps even when no ignore rule covers them: the
# Editor's import cache, temporary files, logs (the check writes its results
# under Logs/) and per-user settings, and the CLI's eval scripts.
worktree_keep=(Library Temp Logs UserSettings AgentScripts)

# Puts the worktree on a clean, detached origin/main, whatever the last run
# or the Editor left behind: a merge in progress, tracked files the Editor
# rewrote (under Assets/, ProjectSettings/ or Packages/), and untracked files
# such as the folder .meta files Unity writes for directories a checkout
# emptied. An untracked file in the way makes a merge refuse to run, which
# looks like a conflict from outside. Ignored files stay: git overwrites them
# without asking, and Library/ holds the import cache. Every tracked file is
# left exactly as origin/main has it, Disable Unity Audio included: callers
# turn that on again with worktree_silence once the merges are done. Returns
# 1, with git's message on stderr, when the worktree is not left on
# origin/main. With $1, the worktree is left on that commit instead (the
# second integration worktree's half of a check, local-unity-check.sh).
worktree_reset() {
    local keep=() path main target="${1:-origin/main}"
    for path in "${worktree_keep[@]}"; do
        keep+=(-e "/$path/")
    done
    # The Editor can rewrite a file the merge had already merged, and the
    # abort then refuses ("not uptodate"). The forced checkout below drops
    # the merge either way; a hard reset makes sure it does.
    if worktree_merging; then
        git -C "$project" merge --abort ||
            git -C "$project" reset --quiet --hard || return 1
    fi
    worktree_unhide || return 1
    # The target once (origin/main by default): a fetch without the Editor's
    # lock (the merge queue's local-unity-check.sh --shortcut-only, an agent's
    # own checkout) can move origin/main between the checkout and the
    # comparison below.
    main="$(git -C "$project" rev-parse --verify --quiet "$target^{commit}")" || return 1
    git -C "$project" checkout --quiet --force --detach "$main" || return 1
    git -C "$project" clean -q -f -d "${keep[@]}" || return 1
    if worktree_merging; then
        echo "worktree_reset: a merge is still in progress in $project" >&2
        return 1
    fi
    if [[ "$(git -C "$project" rev-parse HEAD)" != "$main" ]]; then
        echo "worktree_reset: $project is not on $target ($main)" >&2
        return 1
    fi
}

worktree_merging() {
    git -C "$project" rev-parse -q --verify MERGE_HEAD >/dev/null
}

# The audio setting used to be a local edit hidden with skip-worktree, which
# blocks even a forced checkout once origin/main changes the file, and a
# merge of a PR that changes it. Clearing the flag is a no-op once done, so
# every reset does it.
worktree_unhide() {
    local entry hidden=()
    while IFS= read -r -d '' entry; do
        case "${entry%% *}" in
            S | s) hidden+=("${entry#* }") ;;
        esac
    done < <(git -C "$project" ls-files -v -z)
    [[ ${#hidden[@]} -eq 0 ]] ||
        git -C "$project" update-index --no-skip-worktree -- "${hidden[@]}"
}

# Turns Disable Unity Audio on in the checkout (unity_audio.py), so the
# Editor opens no audio device. Run it after the last merge and before
# anything makes the Editor read the checkout: a merge must see the file as
# git has it, and the Editor must never see it with audio on. Afterwards the
# file shows as modified; the next reset discards that.
worktree_silence() {
    python3 -I "$(dirname "${BASH_SOURCE[0]}")/unity_audio.py" disable "$project"
}

# The files that conflict when $2 is merged into $1, comma-separated, in
# merge_conflicts. Merges in memory with the same strategy as `git merge`
# and leaves the worktree alone. Returns 0 when the merge is clean, 1 when
# it conflicts, 2 when git cannot merge the two at all (merge_error says why).
merge_conflicts_with() {
    local output status=0
    merge_conflicts=""
    merge_error=""
    output="$(git -C "$project" merge-tree --write-tree --name-only --no-messages "$1" "$2" 2>&1)" || status=$?
    # A conflict prints the merged tree's id first and the conflicted files
    # after it. merge-tree also exits with 1 when it cannot merge at all
    # ("not something we can merge"), with only that message.
    if [[ "$status" == 1 && "$(head -n 1 <<<"$output")" =~ ^[0-9a-f]{40}([0-9a-f]{24})?$ ]]; then
        merge_conflicts="$(comma_list "$(sed 1d <<<"$output")")"
        return 1
    elif [[ "$status" != 0 ]]; then
        merge_error="$(first_lines "$output")"
        printf '%s\n' "$output" >&2
        return 2
    fi
}

# Up to three non-empty lines of git's output on one line, for a status
# description; the full output goes to the caller's log.
first_lines() {
    { grep -v '^[[:space:]]*$' <<<"$1" || true; } | head -n 3 | tr '\t\n' '  ' | tr -s ' ' | sed 's/ $//'
}

# A comma-separated list of the lines in $1.
comma_list() {
    { grep -v '^$' <<<"$1" || true; } | paste -s -d , - | sed 's/,/, /g'
}

# The status description of one PR of a batch that passed: "passed in batch
# with" the other PRs ($1, " #12 #34"), then the check's summary ($2) when
# that fits GitHub's 140 characters. When it does not, the note that a
# request ran twice ($3, reload_retry_note) goes first instead, so it is
# never cut off.
batch_description() {
    local description="passed in batch${1:+ with$1}" full
    full="$description: $2"
    if [[ ${#full} -le 140 ]]; then
        description="$full"
    elif [[ -n "$3" ]]; then
        description="$3; $description"
    fi
    if [[ ${#description} -gt 140 ]]; then
        description="${description:0:137}..."
    fi
    echo "$description"
}

# Merges $1 into HEAD with a throwaway identity. Returns 0 when it merged.
# Otherwise the worktree is put back on the commit it was on and the return
# value says why: 1 for a content conflict (merge_conflicts lists the files),
# 2 for anything else, with git's message in merge_error (an untracked file
# in the way, a lock left by a killed git, a missing commit). 3 means the
# failed merge could not be undone: the worktree still holds part of it, so
# nothing may be built or reported from it.
merge_head() {
    local sha="$1" before output status=0 unmerged
    before="$(git -C "$project" rev-parse HEAD)" || return 2
    merge_conflicts_with HEAD "$sha" || return $?
    output="$(git -C "$project" -c user.name="local-unity-check" \
        -c user.email="local-unity-check@localhost" \
        -c commit.gpgsign=false \
        merge --no-ff --no-edit "$sha" 2>&1)" || status=$?
    [[ "$status" == 0 ]] && return 0
    printf '%s\n' "$output" >&2
    unmerged="$(comma_list "$(git -C "$project" diff --name-only --diff-filter=U)")"
    git -C "$project" merge --abort >/dev/null 2>&1 ||
        git -C "$project" reset --quiet --hard "$before" || true
    if git -C "$project" rev-parse -q --verify MERGE_HEAD >/dev/null ||
        [[ "$(git -C "$project" rev-parse HEAD 2>/dev/null)" != "$before" ]] ||
        [[ -n "$(git -C "$project" status --porcelain --untracked-files=no 2>&1)" ]]; then
        merge_error="could not undo the failed merge of $sha: $(first_lines "$output")"
        return 3
    fi
    if [[ -n "$unmerged" ]]; then
        merge_conflicts="$unmerged"
        return 1
    fi
    merge_error="$(first_lines "$output")"
    return 2
}

# The tree git makes of merging $2 into $1, printed when the merge is clean;
# returns 1 otherwise. The same merge as merge_head, made in memory.
clean_merge_tree() {
    local output
    output="$(git -C "$project" merge-tree --write-tree --no-messages "$1" "$2" 2>/dev/null)" || return 1
    head -n 1 <<<"$output"
}

# The trees that passed a check, in $passed_trees, one per line:
#   <tree> <checks key> <unix time> phases=<comma list> <what passed>
# Only trees a check ran end to end are recorded: a single PR's merge with
# main, or a batch's whole merge. A check's result depends on the files of
# the tree it tested (the Unity version is one of them) and on what the
# checks key covers (checks_key). A head whose merge with the
# current origin/main is one of these trees under the same key would be
# tested on exactly the same files, so its check posts the earlier result
# instead of running Unity again: a branch that passed and then merged main,
# when main has not moved since (catch-up.sh).
#
# The phases field says what that run covered (R2): a record stands in for a
# check only when it covers every phase this one needs, so a tree recorded
# by a run that left out an optional phase cannot shortcut a run that needs
# it. A record from before the field was added has no phases= token; it is
# read as covering LEGACY_PHASES, which has no optional phase in it.
# The file lives in the worktree's Logs/, which the reset keeps, and holds
# the newest PASSED_TREES_KEEP entries.
PASSED_TREES_KEEP="${PASSED_TREES_KEEP:-500}"

# The Unity Editor that has the worktree open, as it is: the version and
# build number in its app's Info.plist and a hash of its executable, found
# through the process (its command line ends the folder with a space; the
# asset import workers are left out). It may be any install, not one under
# the Hub's version-named folders (RS_UNITY_EDITOR), so the path says
# nothing. Fails when no such Editor runs.
editor_identity() {
    local pid exe app version
    pid="$(ps -A -ww -o pid=,command= | awk -v open="-projectPath $project " '
        !found && index($0, open) && $2 !~ /(^|\/)(awk|grep)$/ && $0 !~ /AssetImportWorker/ { print $1; found = 1 }')"
    [[ -n "$pid" ]] || return 1
    # macOS gives the executable's path as the command name; Linux (the
    # tests on GitHub's runners) only through /proc.
    if [[ -e "/proc/$pid/exe" ]]; then
        exe="$(readlink "/proc/$pid/exe")"
    else
        exe="$(ps -p "$pid" -o comm=)"
    fi
    [[ -f "$exe" ]] || return 1
    app="${exe%%.app/*}.app"
    version=""
    if [[ -f "$app/Contents/Info.plist" ]]; then
        version="$(python3 -I -c 'import plistlib, sys
with open(sys.argv[1], "rb") as f:
    info = plistlib.load(f)
print(info.get("CFBundleVersion", ""), info.get("UnityBuildNumber", ""))' "$app/Contents/Info.plist" 2>/dev/null || true)"
    fi
    printf '%s %s\n' "$version" "$(shasum -a 256 <"$exe" | cut -c1-64)"
}

# The checks key: what a check's result depends on besides the tree it
# tests. The check scripts in folder $1, the Unity Editor that runs it
# (editor_identity; started from the worktree's ProjectVersion.txt when it
# started, not from the tree under test; when none runs, a key that matches
# no other, so nothing is reused), its build target (refresh_build_target), the macOS version (the strict replay hashes are platform-sensitive), and the
# maintainer's save baseline outside the repository (RS_SAVE_BASELINE, default
# ~/rs-save-baseline), which a test reads when it is there. A tree that
# passed under another key has not passed this one.
checks_key() {
    local scripts="$1" save="${RS_SAVE_BASELINE:-$HOME/rs-save-baseline}" file
    {
        (cd "$scripts" && cat local-unity-check.sh local-unity-check-worktree.sh local-unity-check-result.sh \
            unity-test-run.sh reload_flake.py unity_test_plan.py explicit-tests.eval compiled-scripts.eval \
            staged_bundles.py affected.py editor_reset.py unity_audio.py)
        echo "macOS $(sw_vers -productVersion 2>/dev/null || true)"
        echo "Editor $(editor_identity || echo "unknown $(date +%s) $$ $RANDOM")"
        echo "target ${build_target_answer:-unknown}"
        if [[ -d "$save" ]]; then
            echo "save baseline"
            (cd "$save" && find . -type f -print0 | LC_ALL=C sort -z |
                while IFS= read -r -d '' file; do printf '%s %s\n' "$file" "$(shasum -a 256 <"$file")"; done)
        else
            echo "no save baseline"
        fi
    } | shasum -a 256 | cut -c1-16
}

# The build target of the Editor that has the worktree open (another target
# compiles other code, so the checks key names it). refresh_build_target
# asks the live Editor, in at most $1 seconds (default 30), sets
# build_target_answer, which checks_key reads, and keeps the answer in
# Logs/local-unity-check/build-target. "unknown" when the Editor does not
# answer, which matches no record (a check records with the target it read
# after its reset). --shortcut-only must not send the Editor anything (it
# runs without the lock, while another check may use it): it takes the
# target the last check under the lock read (read_build_target), so a
# target switched by hand since then is seen by the next check that holds
# the lock, not by the shortcuts before it.
build_target_answer=""
refresh_build_target() {
    local seconds="${1:-30}"
    build_target_answer="$(perl -e 'alarm shift; exec @ARGV' $((seconds + 10)) unity command script eval \
        'return UnityEditor.EditorUserBuildSettings.activeBuildTarget.ToString();' \
        --project-path "$project" --no-banner --timeout "$seconds" 2>/dev/null | tail -n 1 | tr -dc 'A-Za-z0-9')" || build_target_answer=""
    if [[ -n "$build_target_answer" ]]; then
        mkdir -p "$project/Logs/local-unity-check"
        printf '%s\n' "$build_target_answer" >"$project/Logs/local-unity-check/build-target" || true
    else
        build_target_answer="unknown"
    fi
}
read_build_target() {
    build_target_answer="$(tr -dc 'A-Za-z0-9' <"$project/Logs/local-unity-check/build-target" 2>/dev/null)" || build_target_answer=""
    [[ -n "$build_target_answer" ]] || build_target_answer="unknown"
}

# Whether the phases $1 need are among the phases $2 covered. Both are
# comma lists; a needed "none" is covered by anything, a recorded "none"
# covers nothing (and so does an empty record).
covers_phases() {
    local required="$1" recorded="$2" phase
    local -a wanted
    [[ -n "$required" ]] || return 1
    [[ "$required" != none ]] || return 0
    [[ -n "$recorded" ]] || return 1
    [[ ",$recorded," == *",none,"* ]] && return 1
    IFS=, read -ra wanted <<<"$required"
    for phase in "${wanted[@]}"; do
        [[ ",$recorded," == *",$phase,"* ]] || return 1
    done
}

# The newest record of tree $1 under checks key $2, into $passed_phases and
# $passed_text. Returns 1 when there is none, or when that record was made by
# a run that did not cover every phase $3 needs now (a later pass with fewer
# phases is no pass for a check that needs one of them). The tree, key, time
# and phases are the first four fields; an old record has no phases= field,
# and its fourth field is the description.
passed_tree_entry() {
    local line field4 rest
    passed_phases=""
    passed_text=""
    [[ -f "$passed_trees" ]] || return 1
    line="$(awk -v tree="$1" -v key="$2" '
        $1 == tree && $2 == key { found = $0 }
        END { if (found == "") exit 1; print found }' "$passed_trees")" || return 1
    read -r field4 rest <<<"${line#* * * }"
    if [[ "$field4" == phases=* ]]; then
        passed_phases="${field4#phases=}"
        passed_text="$rest"
    else
        passed_phases="$LEGACY_PHASES"
        passed_text="$field4${rest:+ $rest}"
    fi
    covers_phases "$3" "$passed_phases"
}

# Prints what passed on tree $1 under checks key $2, when it covers the
# phases $3 (the newest such entry).
passed_tree() {
    passed_tree_entry "$1" "$2" "$3" || return 1
    printf '%s\n' "$passed_text"
}

# Prints the phases recorded for tree $1 under checks key $2, when that
# record covers the phases $3.
passed_tree_phases() {
    passed_tree_entry "$1" "$2" "$3" || return 1
    printf '%s\n' "$passed_phases"
}

# Records that tree $1 passed under checks key $2, covering phases $3
# ("none" for a pass that ran no phase); $4 says what passed.
record_passed_tree() {
    append_record "$passed_trees" "$1 $2 $(date +%s) phases=$3 $4"
}

# Appends line $2 to record $1 and keeps its newest PASSED_TREES_KEEP lines,
# under a flock on the file and in place: a trim that replaced the file
# could drop a line another check had just appended.
append_record() {
    python3 -I -c '
import fcntl, sys
path, line, keep = sys.argv[1], sys.argv[2], int(sys.argv[3])
with open(path, "a+", encoding="utf-8") as f:
    fcntl.flock(f, fcntl.LOCK_EX)
    f.write(line + "\n")
    f.flush()
    f.seek(0)
    lines = f.read().splitlines(True)
    if len(lines) > keep:
        f.seek(0)
        f.truncate()
        f.writelines(lines[-keep:])
' "$1" "$2" "$PASSED_TREES_KEEP"
}

# The record of the tree head $1 would be tested on, its merge with main $4
# (default origin/main), when it covers the phases $3 under checks key $2.
# Sets passed_tree_sha, passed_phases and passed_text; returns 1 when that
# tree did not pass, or its pass did not cover every phase needed now.
head_passed_entry() {
    local tree
    passed_tree_sha=""
    tree="$(clean_merge_tree "${4:-origin/main}" "$1")" || return 1
    passed_tree_sha="$tree"
    passed_tree_entry "$tree" "$2" "$3"
}

# Prints what passed on the tree head $1 would be tested on, when it covers
# the phases $3 under checks key $2; returns 1 otherwise.
head_passed() {
    head_passed_entry "$@" || return 1
    printf '%s\n' "$passed_text"
}

# The commit of merging the commits $2... into $1 as a batch, one merge
# commit per member in the given order (the merge local-unity-check.sh makes
# in its worktree, made in memory); prints its id. A throwaway identity like
# merge_head's, so a checkout without one in its config can still answer the
# shortcuts. Returns 1 when a member does not merge cleanly, in which case
# the check must run to report the conflict.
batch_merge_commit() {
    local commit="$1" sha tree
    shift
    for sha in "$@"; do
        tree="$(git -C "$project" merge-tree --write-tree --no-messages "$commit" "$sha" 2>/dev/null)" || return 1
        commit="$(git -C "$project" -c user.name="local-unity-check" \
            -c user.email="local-unity-check@localhost" -c commit.gpgsign=false \
            commit-tree "$tree" -p "$commit" -p "$sha" -m "local-unity-check batch merge")" || return 1
    done
    printf '%s\n' "$commit"
}

# The tree of that batch merge, as above, or 1 when it does not merge.
batch_merge_tree() {
    local commit
    commit="$(batch_merge_commit "$@")" || return 1
    git -C "$project" rev-parse "$commit^{tree}"
}

# The record of the tree the batch $4... would be tested on, merged onto base
# $1, when it covers the phases $3 under checks key $2. Sets batch_tree,
# passed_phases and passed_text; returns 1 when the batch tree has no such
# record (or does not merge cleanly).
batch_passed_entry() {
    local base="$1" key="$2" phases="$3"
    shift 3
    batch_tree=""
    batch_tree="$(batch_merge_tree "$base" "$@")" || { batch_tree=""; return 1; }
    passed_tree_entry "$batch_tree" "$key" "$phases"
}
