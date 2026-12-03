#!/usr/bin/env bash
# Runs the Unity checks for one pull request in the integration worktree and
# reports them on the PR head commit as the `local-unity-tests` status.
#
# Usage: tools/ci/local-unity-check.sh <pr-number> [integration-worktree]
#
# The integration worktree must already have a resident Editor (see
# AGENTS.md, "Unity"):
#   "$UNITY" -batchmode -projectPath <worktree> -logFile <log> &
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

# A pull request that changes no file Unity reads (notes, docs, workflows,
# most of tools/) cannot change what Unity compiles or tests: report success
# without checking it out. The rule and its exceptions are in affected.py.
# Set LOCAL_UNITY_CHECK_FORCE=1 to run anyway.
changed="$(gh pr diff "$pr" --name-only)" || changed=""
if [[ "${LOCAL_UNITY_CHECK_FORCE:-0}" != 1 ]]; then
    if [[ "$(python3 -I "$(dirname "$0")/affected.py" unity <<<"$changed")" == no ]]; then
        status success "Skipped: the PR changes no file Unity reads"
        echo "Skipped: the PR changes no file Unity reads"
        exit 0
    fi
fi

status pending "Running Unity compile and tests on the maintainer's Mac"

git -C "$project" fetch --quiet origin "$head"
git -C "$project" checkout --quiet --detach "$head"

target=(--project-path "$project" --no-banner)
unity status --until-ready "${target[@]}" >/dev/null || fail "No Editor is running for the integration worktree"
unity command editor set_auto_tick --enabled true "${target[@]}" >/dev/null
# Keep the maintainer's speakers silent without changing AudioSource state.
# The master mute is belt-and-braces; AudioOutput.SilentMode is enabled after
# the recompile below, once the checked-out PR has supplied that type. The
# Editor still opens the audio device at start-up, so enable Project Settings >
# Audio > Disable Unity Audio before launching it if pmset must be clean.
unity command script eval 'UnityEditor.EditorUtility.audioMasterMute = true; return "ok";' "${target[@]}" >/dev/null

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

# Older commits predate AudioOutput; do not fail on them.
if unity command script eval 'return System.Type.GetType("AudioOutput, Assembly-CSharp") != null;' "${target[@]}" 2>/dev/null | grep -q True; then
    unity command script eval 'AudioOutput.SilentMode = true; return "ok";' "${target[@]}" >/dev/null
fi

summary="compiled"

# Tests (the test assemblies may not exist yet on older branches).
# Runs one test request and waits for it; prints the final status JSON.
run_tests() {
    unity command test run "$@" --timeout 3600 --async-tests true "${target[@]}" >/dev/null
    local state=""
    for _ in $(seq 1 720); do
        sleep 10
        state="$(unity command test status --detail failures "${target[@]}" --format json 2>/dev/null || true)"
        [[ "$(jq -r '.status // empty' <<<"$state" 2>/dev/null)" == completed ]] && break
    done
    printf '%s\n' "$state"
}

for mode in editor playmode; do
    if unity command test list --mode "$mode" "${target[@]}" --format json >"$results/$mode-list.json" 2>/dev/null &&
        grep -q '[A-Za-z]' "$results/$mode-list.json"; then
        # Play mode reloads the domain, which drops a synchronous request, so
        # start each run and poll its status. [Explicit] tests are left out.
        # The physics replays are Edit Mode tests that enter Play mode themselves.
        # Each Play mode test assembly still runs in its own request, so its own
        # play session, so no assembly sees another's leftover state.
        if [[ "$mode" == playmode ]]; then
            assemblies="$(jq -rs 'map(select(.Explicit | not) | .Assembly) | unique | sort_by(if test("PhysicsReplay") then 0 else 1 end) | .[]' "$results/$mode-list.json")"
        else
            assemblies="*"
        fi
        passed=0
        : >"$results/$mode.json"
        # Read the list on fd 3: the unity commands inside the loop read stdin.
        while IFS= read -r assembly <&3; do
            if [[ "$assembly" == "*" ]]; then
                state="$(run_tests --mode "$mode")"
            else
                state="$(run_tests --mode "$mode" --filter-type Assembly --filter "$assembly")"
            fi
            printf '%s\n' "$state" >>"$results/$mode.json"
            [[ "$(jq -r '.status // empty' <<<"$state")" == completed ]] || fail "$mode tests ($assembly) did not finish within 2 hours"
            failed="$(jq '.summary.failed' <<<"$state")"
            if [[ "$failed" != 0 ]]; then
                fail "$failed $mode test(s) failed: $(jq -r '[.results[] | select(.status == "Failed")][0].fullName' <<<"$state")"
            fi
            passed=$((passed + $(jq '.summary.passed' <<<"$state")))
        done 3<<<"$assemblies"
        summary="$summary, $passed $mode tests passed"
    fi
done

# The full level rebake is [Explicit]: it takes about two minutes, and only a
# change to what the level baker reads can fail it. The PR's own affected.py
# decides, with the input list its baker wrote; older heads have neither.
bake="$(python3 -I "$project/tools/ci/affected.py" level-bake <<<"$changed" 2>/dev/null || true)"
if [[ "$bake" == yes ]]; then
    state="$(run_tests --mode editor --filter LevelBakeTests.RebakingEveryLevelChangesNoFile --include-explicit true)"
    printf '%s\n' "$state" >"$results/level-bake.json"
    [[ "$(jq -r '.status // empty' <<<"$state")" == completed ]] || fail "The full level rebake did not finish within 2 hours"
    [[ "$(jq '.summary.passed' <<<"$state")" == 1 ]] ||
        fail "Rebaking every level changed files: run LevelBaker.BakeAll() and commit what it writes"
    summary="$summary, every level rebaked to the same bytes"
fi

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
