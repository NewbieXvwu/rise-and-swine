#!/usr/bin/env bash
# Runs the Unity checks for one pull request in the integration worktree and
# reports them on the PR head commit as the `local-unity-tests` status.
#
# Usage: tools/ci/local-unity-check.sh <pr-number> [integration-worktree]
#
# The integration worktree must already have a resident Editor (see
# AGENTS.md, "Unity"):
#   "$UNITY" -batchmode -projectPath <worktree> -logFile <log> -job-worker-count 0 &
# (-job-worker-count 0: some long-running Editor sessions gave other strict
# physics replay hashes with job worker threads; see tools/physics-replay.)
# The script checks out the PR head (detached), recompiles, runs the
# EditMode and PlayMode tests, plays from the splash screen to the main
# menu and into level 1-1, and posts success or failure with a short summary.
set -euo pipefail

pr="${1:?usage: $0 <pr-number> [integration-worktree]}"
project="${2:-$(cd "$(dirname "$0")/../.." && pwd)/../rise-and-swine-int}"
project="$(cd "$project" && pwd)"
results="$project/Logs/local-unity-check"
mkdir -p "$results"

head="$(gh pr view "$pr" --json headRefOid --jq .headRefOid)"
repo="$(gh repo view --json nameWithOwner --jq .nameWithOwner)"

status() {
    gh api -X POST "repos/$repo/statuses/$head" -f state="$1" -f context=local-unity-tests \
        -f description="$2" >/dev/null
}

fail() {
    status failure "$1"
    echo "FAILED: $1" >&2
    exit 1
}

status pending "Running Unity compile and tests on the maintainer's Mac"

git -C "$project" fetch --quiet origin "$head"
git -C "$project" checkout --quiet --detach "$head"

target=(--project-path "$project" --no-banner)
unity status --until-ready "${target[@]}" >/dev/null || fail "No Editor is running for the integration worktree"
unity command editor set_auto_tick --enabled true "${target[@]}" >/dev/null

# A batch-mode Editor does not notice Packages/manifest.json changes by
# itself, so resolve packages before compiling.
unity command script eval 'UnityEditor.PackageManager.Client.Resolve(); return "ok";' "${target[@]}" >/dev/null || true
sleep 5
unity status --until-ready "${target[@]}" >/dev/null

# Recompile and wait for the domain reload to finish.
unity recompile "$project" --no-banner >"$results/compile.txt" 2>&1 || true
unity status --until-ready "${target[@]}" >/dev/null
compile="$(unity command script recompile_status "${target[@]}" --format json)"
if [[ "$(jq -r '.failed' <<<"$compile")" == true ]]; then
    fail "Compile errors: $(jq -r '.errors[0] | if type == "object" then .message else . end // "see log"' <<<"$compile" | cut -c1-100)"
fi

summary="compiled"

# Tests (the test assemblies may not exist yet on older branches).
for mode in editor playmode; do
    if unity command test list --mode "$mode" "${target[@]}" --format json >"$results/$mode-list.json" 2>/dev/null &&
        grep -q '[A-Za-z]' "$results/$mode-list.json"; then
        # Play mode reloads the domain, which drops a synchronous request, so
        # start the run and poll its status. [Explicit] tests are left out.
        unity command test run --mode "$mode" --async-tests true "${target[@]}" >/dev/null
        state=""
        for _ in $(seq 1 720); do
            sleep 10
            state="$(unity command test status --detail failures "${target[@]}" --format json 2>/dev/null || true)"
            [[ "$(jq -r '.status // empty' <<<"$state" 2>/dev/null)" == completed ]] && break
        done
        printf '%s\n' "$state" >"$results/$mode.json"
        [[ "$(jq -r '.status // empty' <<<"$state")" == completed ]] || fail "$mode tests did not finish within 2 hours"
        failed="$(jq '.summary.failed' <<<"$state")"
        if [[ "$failed" != 0 ]]; then
            fail "$failed $mode test(s) failed: $(jq -r '.results[0].fullName' <<<"$state")"
        fi
        summary="$summary, $(jq '.summary.passed' <<<"$state") $mode tests passed"
    fi
done

# Smoke test: splash screen to main menu without console errors.
unity command script eval 'UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scene/Scenes/UI/SplashScreen.unity"); return "ok";' "${target[@]}" >/dev/null
cursor="$(unity command console status "${target[@]}" --format json | jq -r '.cursor')"
unity command editor.playmode start "${target[@]}" >/dev/null
scene=""
for _ in $(seq 1 30); do
    sleep 2
    scene="$(unity command script eval 'return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;' "${target[@]}" | tail -n 1)"
    [[ "$scene" == MainMenu ]] && break
done
sleep 5
[[ "$scene" == MainMenu ]] || { unity command editor.playmode stop "${target[@]}" >/dev/null; fail "Play mode did not reach the main menu (stuck in $scene)"; }

# Open level 1-1 from the main menu and wait for the construction screen.
unity command script eval 'Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel("Episode1LevelSelection", 0); return "ok";' "${target[@]}" >/dev/null
level=""
for _ in $(seq 1 30); do
    sleep 2
    level="$(unity command script eval 'var lm = UnityEngine.Object.FindAnyObjectByType<LevelManager>(); return lm != null ? lm.gameState.ToString() : "none";' "${target[@]}" | tail -n 1)"
    [[ "$level" == Building ]] && break
done
errors="$(unity command console get --since "$cursor" --level error "${target[@]}" --format json)"
unity command editor.playmode stop "${target[@]}" >/dev/null
count="$(jq '.entries | length' <<<"$errors")"
[[ "$level" == Building ]] || fail "Level 1-1 did not reach the construction screen (LevelManager: $level)"
if [[ "$count" -gt 0 ]]; then
    fail "$count console error(s) in Play mode: $(jq -r '.entries[0].message' <<<"$errors" | cut -c1-80)"
fi
summary="$summary, main menu and level 1-1 reached with no errors"

status success "$summary"
echo "$summary"
