#!/usr/bin/env bash
# Unity 7.0 evidence spike (.github/workflows/unity7-evidence.yml), on a macOS
# arm64 runner. The 7.0 steps work on a throwaway copy of the commit, so
# nothing 7.0 writes can reach the repository.
set -euo pipefail

out="${EVIDENCE_DIR:-$RUNNER_TEMP/evidence}"
mkdir -p "$out"

editor_of() {
    local version
    version="$(awk '/^m_EditorVersion:/ { print $2 }' "${UNITY_VERSION_FILE:-ProjectSettings/ProjectVersion.txt}")"
    printf '/Applications/Unity/Hub/Editor/%s/Unity.app/Contents/MacOS/Unity' "$version"
}

stat_filter() {
    printf '^(%s)_loader\\.prefab$' "$(paste -sd '|' tools/unity7-evidence/stat-levels.txt)"
}

case "${1:-}" in
    version7)
        # version7 [<version>]: the given 7.0 release, else the newest 7000.0
        # for macOS arm64, as a ProjectVersion.txt for unity-macos.sh.
        version="${2:-}"
        api='https://services.api.unity.com/unity/editor/release/v1/releases?platform=MAC_OS&architecture=ARM64&limit=1'
        if [[ -z "$version" ]]; then
            version="$(curl -fsSL "$api&version=7000.0&order=RELEASE_DATE_DESC" | jq -r '.results[0].version')"
        fi
        revision="$(curl -fsSL "$api&version=$version" | jq -r '.results[0].shortRevision')"
        [[ "$version" == 7000.0.* && "$revision" != null ]] || { echo "::error::No Unity 7.0 release found ($version)."; exit 1; }
        file="$RUNNER_TEMP/ProjectVersion-7.txt"
        printf 'm_EditorVersion: %s\nm_EditorVersionWithRevision: %s (%s)\n' "$version" "$version" "$revision" >"$file"
        cat "$file"
        echo "UNITY_VERSION_FILE=$file" >>"$GITHUB_ENV"
        echo "version=$version" >>"$GITHUB_OUTPUT"
        ;;
    copy)
        # copy <dir>: the commit, opened by 7.0 as its own version.
        copy="$2"
        rm -rf "$copy"
        mkdir -p "$copy"
        git archive HEAD | tar -x -C "$copy"
        cp "$UNITY_VERSION_FILE" "$copy/ProjectSettings/ProjectVersion.txt"
        ;;
    open)
        # open <project>: import and compile once, and keep the compile errors.
        status=0
        "$(editor_of)" -batchmode -quit -projectPath "$2" -buildTarget StandaloneOSX -logFile "$out/open.log" || status=$?
        grep -E 'error CS[0-9]+' "$out/open.log" | sort -u >"$out/compile-errors.txt" || true
        grep -E '^\[Physics::Module\]' "$out/open.log" | sort -u >"$out/physics-module.txt" || true
        echo "Opening $2 exited with $status; $(wc -l <"$out/compile-errors.txt") compile error lines."
        cat "$out/physics-module.txt"
        exit "$status"
        ;;
    statistical)
        # statistical <project> [<shard> <shards>]: records the statistical
        # layer on this shard's share of the sample levels
        # (tools/unity7-evidence/stat-levels.txt, every shards-th level), a
        # few levels per Editor run, and keeps each run's report at once, so a
        # timeout loses at most one chunk. It starts no chunk after
        # STAT_BUDGET_MIN minutes. STAT_SLOTS spaces the start clocks as for
        # that many seeds (a run with fewer seeds then replays the first seeds
        # of a 50-seed run at the same clocks).
        project="$2" shard="${3:-0}" shards="${4:-1}"
        chunk="${STAT_CHUNK:-3}" budget="${STAT_BUDGET_MIN:-0}"
        levels=()
        while IFS= read -r level; do levels+=("$level"); done \
            < <(awk -v s="$shard" -v n="$shards" 'NF && (NR - 1) % n == s' tools/unity7-evidence/stat-levels.txt)
        started=$SECONDS status=0
        for ((i = 0; i < ${#levels[@]}; i += chunk)); do
            if [[ "$budget" != 0 && $((SECONDS - started)) -ge $((budget * 60)) ]]; then
                echo "::warning::Statistical shard $shard stopped at its ${budget}-minute budget before ${levels[i]}."
                break
            fi
            names=("${levels[@]:i:chunk}")
            filter="^($(IFS='|'; echo "${names[*]}"))_loader\\.prefab$"
            tag="s${shard}-c$((i / chunk))"
            echo "Statistical $tag: ${names[*]}"
            rm -f "$project/Library/PhysicsReplay/osxeditor-arm64.statistical.json"
            PHYSICS_REPLAY_RECORD=1 PHYSICS_REPLAY_FILTER="$filter" PHYSICS_REPLAY_SEEDS="${STAT_SEEDS:-50}" \
                PHYSICS_REPLAY_SAMPLE_SLOTS="${STAT_SLOTS:-${STAT_SEEDS:-50}}" \
                "$(editor_of)" -batchmode -projectPath "$project" -buildTarget StandaloneOSX \
                -logFile "$out/statistical-$tag.log" -runTests -testPlatform EditMode \
                -assemblyNames RiseAndSwine.PhysicsReplayTests -testFilter '^PhysicsReplayTests\.Statistical$' \
                -testResults "$out/statistical-$tag.xml" || status=$?
            cp "$project/Library/PhysicsReplay/osxeditor-arm64.statistical.json" "$out/statistical-$tag.json" || status=1
            echo "  $tag done after $(((SECONDS - started) / 60)) min (status $status)"
        done
        exit "$status"
        ;;
    capture)
        # capture <project> <backend>: the screenshot capture player with this
        # backend, then the main menu and the first episode 1 levels with it.
        project="$2" backend="$3"
        status=0
        RS_CAPTURE_BACKEND="$backend" "$(editor_of)" -batchmode -quit -projectPath "$project" -buildTarget StandaloneOSX \
            -logFile "$out/capture-build.log" -executeMethod CaptureBuild.Build \
            -captureBuildPath "$RUNNER_TEMP/capture" || status=$?
        [[ "$status" == 0 ]] || { echo "::error::The $backend capture build failed ($status)."; exit "$status"; }
        # If the player is still running a minute before the timeout, sample
        # its threads: the first 7.0 CoreCLR capture stalled after start-up.
        timeout="${CAPTURE_TIMEOUT:-1800}"
        (
            sleep $((timeout - 60))
            pid="$(pgrep -f 'Rise and Swine Capture.app/Contents/MacOS' | head -n 1)" || exit 0
            sample "$pid" 10 -file "$out/capture-hang-sample.txt" >/dev/null 2>&1 || true
        ) &
        sampler=$!
        python3 -I tools/screenshots/capture.py --app "$RUNNER_TEMP/capture/Rise and Swine Capture.app" \
            --out "$out/capture" --sizes 1920x1080 --timeout "$timeout" --extra=-rs-capture-offscreen \
            --filter '^(ui/splash|ui/main_menu|ui/episode_selection|ui/level_selection/Episode1LevelSelection|level/Episode1LevelSelection/0[1-5](/run)?)$' ||
            status=$?
        kill "$sampler" 2>/dev/null || true
        grep -E '^\[Physics::Module\]|Initialize engine version|Scripting backend|CoreCLR|\.NET ' \
            "$out/capture/1920x1080/player.log" | sort -u | head -20 >"$out/capture-player-runtime.txt" || true
        exit "$status"
        ;;
    capture-diag)
        # capture-diag <project> <backend>: why the 7.0 CoreCLR capture player
        # never runs a frame on the runner (rounds 3 and 4: the player log
        # stops after the splash scene loads, and a sample shows the main
        # thread idle in the run loop with no player loop). One build, then
        # the same capture under several launches, each with its own output:
        #   plain            as the capture step, with the focus traced
        #   keep-background  runInBackground set again after every scene load
        #   batchmode        -batchmode, no window and no focus
        #   front            capture.py --front activates the window once
        # 45 s in, each records the frontmost app; a minute before its timeout
        # it samples the player if it still runs.
        project="$2" backend="$3"
        RS_CAPTURE_BACKEND="$backend" "$(editor_of)" -batchmode -quit -projectPath "$project" -buildTarget StandaloneOSX \
            -logFile "$out/capture-build.log" -executeMethod CaptureBuild.Build \
            -captureBuildPath "$RUNNER_TEMP/capture" || { echo "::error::The $backend capture build failed."; exit 1; }
        app="$RUNNER_TEMP/capture/Rise and Swine Capture.app"
        timeout="${CAPTURE_TIMEOUT:-300}"
        filter='^(ui/splash|ui/main_menu|ui/episode_selection|level/Episode1LevelSelection/01(/run)?)$'
        summary="$out/capture-diag.md"
        printf '| Launch | Exit | Images | Focus trace |\n| --- | --- | --- | --- |\n' >"$summary"
        for variant in plain keep-background batchmode front; do
            dir="$out/capture-$variant"
            extra='-rs-capture-offscreen -rs-capture-trace-focus'
            front=()
            case "$variant" in
                keep-background) extra+=' -rs-capture-keep-background' ;;
                batchmode) extra+=' -batchmode' ;;
                front) front=(--front) ;;
            esac
            pkill -f 'Rise and Swine Capture.app/Contents/MacOS' || true
            (
                sleep 45
                { lsappinfo front; lsappinfo info "$(lsappinfo front)"; lsappinfo list; } >"$out/capture-$variant-apps.txt" 2>&1 || true
                sleep $((timeout - 105))
                pid="$(pgrep -f 'Rise and Swine Capture.app/Contents/MacOS' | head -n 1)" || exit 0
                sample "$pid" 10 -file "$out/capture-$variant-sample.txt" >/dev/null 2>&1 || true
            ) &
            watcher=$!
            code=0
            python3 -I tools/screenshots/capture.py --app "$app" --out "$dir" --sizes 1920x1080 --timeout "$timeout" \
                "--extra=$extra" ${front[@]+"${front[@]}"} --filter "$filter" >"$out/capture-$variant.out" 2>&1 || code=$?
            kill "$watcher" 2>/dev/null || true
            images="$(find "$dir" -name '*.png' 2>/dev/null | wc -l | tr -d ' ')"
            trace="$(grep -h -o '\[capture\] focus: .*' "$dir"/1920x1080/player.log 2>/dev/null | head -n 4 | sed 's/^\[capture\] focus: //' | paste -sd ';' - || true)"
            echo "$variant: exit $code, $images images; $trace"
            printf '| %s | %s | %s | %s |\n' "$variant" "$code" "$images" "${trace:-none}" >>"$summary"
        done
        cat "$summary" | tee -a "${GITHUB_STEP_SUMMARY:-/dev/null}"
        ;;
    *)
        echo "Usage: $0 {version7 [version]|copy <dir>|open <project>|statistical <project> [shard shards]|capture <project> <backend>|capture-diag <project> <backend>}" >&2
        exit 2
        ;;
esac
