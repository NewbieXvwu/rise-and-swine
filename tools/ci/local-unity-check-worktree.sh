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
# without asking, and Library/ holds the import cache. Local edits hidden with
# skip-worktree (Disable Unity Audio in ProjectSettings/AudioManager.asset)
# are carried onto origin/main's version of the file. Returns 1, with git's
# message on stderr, when the worktree is not left on origin/main.
worktree_reset() {
    local keep=() path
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
    local saved
    saved="$(mktemp -d "${TMPDIR:-/tmp}/rs-local-check-XXXXXX")" || return 1
    local status=0
    worktree_save_local_edits "$saved" &&
        git -C "$project" checkout --quiet --force --detach origin/main || status=1
    worktree_restore_local_edits "$saved" || status=1
    rm -rf "$saved"
    [[ "$status" == 0 ]] || return 1
    git -C "$project" clean -q -f -d "${keep[@]}" || return 1
    if worktree_merging; then
        echo "worktree_reset: a merge is still in progress in $project" >&2
        return 1
    fi
    if [[ "$(git -C "$project" rev-parse HEAD)" != "$(git -C "$project" rev-parse origin/main)" ]]; then
        echo "worktree_reset: $project is not on origin/main" >&2
        return 1
    fi
}

worktree_merging() {
    git -C "$project" rev-parse -q --verify MERGE_HEAD >/dev/null
}

# A file hidden with skip-worktree keeps its local edit through a checkout
# only while the commit being checked out has the same version of it; when
# origin/main changes the file, even a forced checkout refuses. So the flag
# comes off for the checkout: each such file's local copy and the version it
# was edited from are saved in $1, numbered, with its path in a list.
worktree_save_local_edits() {
    local dir="$1" entry tag path n=0
    : >"$dir/paths"
    while IFS= read -r -d '' entry; do
        tag="${entry%% *}"
        path="${entry#* }"
        [[ "$tag" == S && -f "$project/$path" ]] || continue
        n=$((n + 1))
        cp "$project/$path" "$dir/$n.local" || return 1
        git -C "$project" cat-file blob ":$path" >"$dir/$n.base" || return 1
        printf '%s\0' "$path" >>"$dir/paths"
        git -C "$project" update-index --no-skip-worktree -- "$path" || return 1
    done < <(git -C "$project" ls-files -v -z)
}

# Puts the saved local edits back and hides them again. When the checkout
# brought a new version of the file, the local edit is merged into it with
# a three-way file merge (git merge-file), keeping the local side of any
# line both changed, so Disable Unity Audio stays on whatever else main
# changes in the file. When the checkout failed, the file is still the local
# copy and only the flag is restored.
worktree_restore_local_edits() {
    local dir="$1" path n=0 status=0
    while IFS= read -r -d '' path; do
        n=$((n + 1))
        if [[ -f "$project/$path" ]] && ! cmp -s "$dir/$n.base" "$project/$path" &&
            ! cmp -s "$dir/$n.local" "$project/$path"; then
            cp "$project/$path" "$dir/$n.new"
            if git merge-file --ours -p "$dir/$n.local" "$dir/$n.base" "$dir/$n.new" >"$dir/$n.merged"; then
                cp "$dir/$n.merged" "$project/$path"
            else
                echo "worktree_reset: could not carry the local edit of $path onto origin/main" >&2
                status=1
            fi
        elif [[ -f "$project/$path" ]]; then
            cp "$dir/$n.local" "$project/$path"
        else
            echo "worktree_reset: $path, which had a local edit, is gone from origin/main" >&2
            continue
        fi
        git -C "$project" update-index --skip-worktree -- "$path" || status=1
    done <"$dir/paths"
    return "$status"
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

# Merges $1 into HEAD with a throwaway identity. Returns 0 when it merged.
# Otherwise the worktree is put back on the commit it was on and the return
# value says why: 1 for a content conflict (merge_conflicts lists the files),
# 2 for anything else, with git's message in merge_error (an untracked file
# in the way, a lock left by a killed git, a missing commit).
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
        git -C "$project" reset --quiet --hard "$before"
    if [[ -n "$unmerged" ]]; then
        merge_conflicts="$unmerged"
        return 1
    fi
    merge_error="$(first_lines "$output")"
    return 2
}
