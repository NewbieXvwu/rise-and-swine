#!/usr/bin/env bash
# Unity on the GitHub-hosted Linux runners (.github/workflows/linux-unity.yml).
# Activation and return follow unity-macos.sh, with one difference: the
# license mode is written before activating, so the return step also runs
# after an activation that failed half-way.
set -euo pipefail

root="${UNITY_ROOT:-$RUNNER_TEMP/unity-editors}"
out="$PWD/ci-output"
license_log="$RUNNER_TEMP/unity-license.log"
license_mode_file="$RUNNER_TEMP/unity-license-mode"
unity_cli="$RUNNER_TEMP/unity-cli/bin/unity"
mkdir -p "$out"

project_version() { awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt; }
editor_for() { printf '%s/%s/Editor/Unity' "$root" "$1"; }
client_for() { printf '%s/%s/Editor/Data/Resources/Licensing/Client/Unity.Licensing.Client' "$root" "$1"; }

cli() { "$unity_cli" --no-banner --non-interactive "$@"; }

install_cli() {
    [[ -x "$unity_cli" ]] && return
    mkdir -p "${unity_cli%/bin/unity}"
    curl --fail --silent --show-error --location --retry 3 \
        https://public-cdn.cloud.unity3d.com/hub/prod/cli/install.sh -o "$RUNNER_TEMP/unity-cli-install.sh"
    UNITY_CLI_HOME="${unity_cli%/bin/unity}" bash "$RUNNER_TEMP/unity-cli-install.sh"
}

# Runs the Editor in batch mode on a project, streaming the log to the job
# output and keeping a copy in ci-output/<name>.log.
run_editor() {
    local editor="$1" project="$2" name="$3"
    shift 3
    echo "::group::Unity log ($name)"
    local status=0
    "$editor" -batchmode -nographics -projectPath "$project" -logFile - "$@" 2>&1 | tee "$out/$name.log" || status=$?
    echo "::endgroup::"
    return "$status"
}

# Runs one test selection and checks its NUnit result file. Fails when
# Unity exits with an error or the result file shows a failure.
run_tests() {
    local editor="$1" project="$2" name="$3" platform="$4" filter="$5"
    shift 5
    local results="$out/$name.xml" status=0
    local args=(-runTests -testPlatform "$platform" -testResults "$results")
    [[ -z "$filter" ]] || args+=(-testFilter "$filter")
    rm -f "$results"
    run_editor "$editor" "$project" "$name" "${args[@]}" "$@" || status=$?
    echo "Unity exited with $status."
    python3 -I .github/scripts/nunit-summary.py "$results" "$name" || status=1
    if [[ "$status" != 0 ]]; then
        echo "::error::$name failed (Unity exit code and results above)."
    fi
    return "$status"
}

# Test assemblies by where they run: "editor" (includePlatforms is Editor
# only, Edit Mode) or "player" (Play Mode), from their .asmdef files.
replay_assembly=RiseAndSwine.PhysicsReplayTests
test_assemblies() {
    # shellcheck disable=SC2016 # $kind is a jq variable.
    find Assets -name '*.asmdef' -print0 | xargs -0 jq -r --arg kind "$1" '
        select(((.optionalUnityReferences // []) | index("TestAssemblies")) or
            ((.references // []) | index("UnityEngine.TestRunner")))
        | select(((.includePlatforms // []) == ["Editor"]) == ($kind == "editor"))
        | .name' | sort
}

case "${1:-}" in
    prepare)
        # The Editor with the Android and Web modules is about 26 GB installed
        # and the project's Library more than 10 GB. Install the Editors on the
        # larger of the runner's disks, and free the root disk when it is short.
        # Strict physics replay hashes are compared per platform; the CPU is
        # logged in case they ever differ between runner machines.
        lscpu | grep -E '^(Model name|Architecture|Flags)' | cut -c1-200
        df -h / /mnt 2>/dev/null || df -h /
        install_parent="$RUNNER_TEMP"
        if [[ -d /mnt ]] && [[ "$(df --output=avail -k /mnt | tail -1)" -gt "$(df --output=avail -k "$RUNNER_TEMP" | tail -1)" ]]; then
            sudo mkdir -p /mnt/unity
            sudo chown "$(id -u):$(id -g)" /mnt/unity
            install_parent=/mnt/unity
        fi
        if [[ "$(df --output=avail -k "$PWD" | tail -1)" -lt $((45 * 1024 * 1024)) ]]; then
            echo "Removing preinstalled SDKs the Unity jobs do not use."
            sudo rm -rf /usr/local/lib/android /usr/share/dotnet /opt/ghc /usr/local/.ghcup \
                /opt/hostedtoolcache/CodeQL /usr/share/swift /usr/local/share/powershell
        fi
        echo "UNITY_ROOT=$install_parent/editors" >>"$GITHUB_ENV"
        # Libraries the Linux Editor and its licensing client load. xvfb is
        # only there for a graphics-backed run.
        sudo apt-get update -qq
        sudo apt-get install -y -qq --no-install-recommends \
            libglu1-mesa libasound2t64 libgtk-3-0t64 libnss3 libxss1 libxtst6 libgbm1 \
            libvulkan1 libnotify4 libcap2 cpio xvfb >/dev/null
        df -h / /mnt 2>/dev/null || df -h /
        ;;
    install)
        # install <version> [<changeset>] [<module>...]; the changeset may be "".
        version="$2" changeset="${3:-}"
        modules=("${@:4}")
        install_cli
        mkdir -p "$root"
        cli install-path --set "$root"
        args=(install "$version" --architecture x86_64 --accept-eula --yes)
        [[ -z "$changeset" ]] || args+=(--changeset "$changeset")
        [[ ${#modules[@]} -eq 0 ]] || args+=(--child-modules --module "${modules[@]}")
        cli "${args[@]}"
        [[ -x "$(editor_for "$version")" ]] || { echo "::error::Unity $version did not install to $root."; exit 1; }
        [[ -x "$(client_for "$version")" ]] || { echo "::error::Unity $version has no licensing client."; exit 1; }
        df -h / "$root"
        ;;
    newest-7)
        # Newest Unity 7.0 beta, else alpha, that the Unity CLI lists for Linux.
        install_cli
        version=""
        for stream in beta alpha; do
            version="$(cli releases --operating-system linux --stream "$stream" --limit 50 --json |
                jq -r '[.data.items[] | select(.version | startswith("7000.0."))][0].version // empty')"
            [[ -n "$version" ]] && break
        done
        [[ -n "$version" ]] || { echo "::error::The Unity CLI lists no 7.0 release for Linux."; exit 1; }
        echo "Newest Unity 7.0 for Linux: $version"
        echo "version=$version" >>"$GITHUB_OUTPUT"
        ;;
    activate)
        # activate <version>
        editor="$(editor_for "$2")" client="$(client_for "$2")"
        umask 077
        if [[ -n "${UNITY_EMAIL:-}" && -n "${UNITY_PASSWORD:-}" ]]; then
            if [[ -n "${UNITY_SERIAL:-}" ]]; then
                printf 'serial\n' >"$license_mode_file"
                if ! "$editor" -batchmode -nographics -quit -logFile - -serial "$UNITY_SERIAL" \
                    -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" >"$license_log" 2>&1; then
                    echo "::error::Unity rejected the serial activation."
                    exit 1
                fi
            else
                printf 'personal\n' >"$license_mode_file"
                # Keep credentials attached to their option names so a leading @
                # is treated as password text rather than a response-file prefix.
                if ! "$client" --activate-all --include-personal "--username=$UNITY_EMAIL" \
                    "--password=$UNITY_PASSWORD" >"$license_log" 2>&1 || \
                    grep -qiE 'No seat available|No license activation found for this computer' "$license_log"; then
                    if grep -qiE 'No seat available|No license activation found for this computer' "$license_log"; then
                        echo "::error::Unity did not assign a Personal license seat to this runner."
                    else
                        echo "::error::Unity rejected the account activation."
                    fi
                    exit 1
                fi
            fi
        elif [[ -n "${UNITY_LICENSE:-}" ]]; then
            printf 'file\n' >"$license_mode_file"
            license_file="$RUNNER_TEMP/Unity_lic.ulf"
            printf '%s' "$UNITY_LICENSE" >"$license_file"
            "$editor" -batchmode -nographics -quit -logFile - -manualLicenseFile "$license_file" \
                >"$license_log" 2>&1 || true
            if ! grep -q 'Next license update check is after' "$license_log"; then
                echo "::error::Unity rejected this runner's license file."
                exit 1
            fi
        else
            echo "::error::Configure UNITY_EMAIL and UNITY_PASSWORD, or provide a license file valid for this runner."
            exit 1
        fi
        echo "Unity activation completed."
        ;;
    return-license)
        # return-license <version>
        if [[ ! -f "$license_mode_file" ]]; then
            echo "No activation was attempted on this runner."
            exit 0
        fi
        editor="$(editor_for "$2")" client="$(client_for "$2")"
        mode="$(cat "$license_mode_file")"
        if [[ "$mode" == serial ]]; then
            "$editor" -batchmode -nographics -quit -logFile - -returnlicense \
                -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" >"$license_log" 2>&1 || true
        else
            "$client" --return-ulf >"$license_log" 2>&1 || true
            if [[ "$mode" == personal ]] && grep -qi 'Ulf license file not found' "$license_log"; then
                if "$client" --deactivate-all "--username=$UNITY_EMAIL" \
                    "--password=$UNITY_PASSWORD" >"$license_log" 2>&1; then
                    echo "Unity account license return completed."
                    exit 0
                fi
            fi
        fi
        if grep -qiE 'Successfully returned|License has been returned' "$license_log"; then
            echo "Unity license return completed."
        else
            # The licensing server enforces the seat limit, so a seat this
            # runner kept makes later activations fail; say so loudly here.
            tail -n 20 "$license_log" || true
            echo "::error::Unity did not confirm that this runner returned its license. Return the seat manually at id.unity.com."
            exit 1
        fi
        ;;
    stage-bundles)
        # The first Editor start on a fresh Library also imports the project.
        run_editor "$(editor_for "$(project_version)")" "$PWD" stage-bundles \
            -buildTarget StandaloneLinux64 -quit -executeMethod LinuxPlayerBuild.StageAssetBundles
        ;;
    editmode)
        # Every Edit Mode test assembly except the physics replays, which have
        # their own step. A -testFilter cannot leave them out: its regex
        # selects a test when any ancestor (assembly, fixture) matches.
        assemblies="$(test_assemblies editor | grep -vx "$replay_assembly" | paste -sd ';' -)"
        [[ -n "$assemblies" ]] || { echo "::error::No Edit Mode test assemblies besides the physics replays."; exit 1; }
        echo "Edit Mode test assemblies: $assemblies"
        run_tests "$(editor_for "$(project_version)")" "$PWD" EditMode EditMode "" \
            -assemblyNames "$assemblies" -buildTarget StandaloneLinux64
        ;;
    playmode)
        # One Editor run, so one Play session, per Play Mode test assembly, as
        # in tools/ci/local-unity-check.sh: no assembly sees another's
        # leftover state.
        status=0
        # The list is read on fd 3 so the Editor cannot consume it from stdin.
        while IFS= read -r assembly <&3; do
            run_tests "$(editor_for "$(project_version)")" "$PWD" "PlayMode-$assembly" PlayMode "" \
                -assemblyNames "$assembly" -buildTarget StandaloneLinux64 || status=1
        done 3< <(test_assemblies player)
        exit "$status"
        ;;
    physics-replay)
        # The strict replay (an Edit Mode test that enters Play mode itself)
        # compares against tools/physics-replay/baselines/<report>, where the
        # report is named linuxeditor-x64.<cpu>.strict.json after the Editor's
        # platform, process architecture and CPU (PhysicsReplay.cs). It fails
        # on a difference or a baseline from another Unity version. With no
        # baseline for this runner's CPU, the test only records the report, and
        # this step requires it to match one of the Linux baselines exactly
        # (tools/physics-replay/match_baseline.py): so far CPUs of the same
        # vendor have given identical hashes. A report that matches none fails
        # the step and is uploaded as a candidate. The run's own report is kept
        # for re-recording the baseline either way.
        status=0
        run_tests "$(editor_for "$(project_version)")" "$PWD" PhysicsReplayStrict EditMode '^PhysicsReplayTests\.Strict$' \
            -assemblyNames "$replay_assembly" -buildTarget StandaloneLinux64 || status=$?
        mkdir -p "$out/physics-replay"
        cp Library/PhysicsReplay/*.json "$out/physics-replay/" 2>/dev/null || true
        shopt -s nullglob
        for report in Library/PhysicsReplay/*.strict.json; do
            name="${report##*/}"
            if [[ "$status" != 0 && -f "tools/physics-replay/baselines/$name" ]]; then
                echo "::error title=Strict physics replay::$name differs from tools/physics-replay/baselines/$name; investigate the regression above or, after an intentional physics change, re-record the baseline from the uploaded physics-replay-linuxeditor-x64 artifact (tools/physics-replay/README.md)."
                echo "**Strict physics replay: failed** against \`tools/physics-replay/baselines/$name\`. If an intentional physics change caused this shift, re-record from the \`physics-replay-linuxeditor-x64\` artifact (tools/physics-replay/README.md)." >>"$GITHUB_STEP_SUMMARY"
                continue
            fi
            [[ "$status" == 0 && ! -f "tools/physics-replay/baselines/$name" ]] || continue
            cpu="${name#linuxeditor-x64.}"
            cpu="${cpu%.strict.json}"
            match_status=0
            result="$(python3 -I -B tools/physics-replay/match_baseline.py "$report")" || match_status=$?
            echo "$result"
            if [[ "$match_status" == 0 ]]; then
                matched="$(sed -n 's/^Matches //p' <<<"$result" | paste -sd ' ' -)"
                echo "::notice title=Strict physics replay::No baseline for this runner's CPU ($cpu); its report matches $matched exactly."
                echo "**Strict physics replay**: no baseline for this runner's CPU (\`$cpu\`); its report matches \`$matched\` exactly." >>"$GITHUB_STEP_SUMMARY"
            else
                status=1
                echo "::error title=Strict physics replay::No baseline for this runner's CPU ($cpu), and its report matches no Linux baseline (differences above). Uploaded it as physics-replay-candidate-$cpu."
                {
                    echo "**Strict physics replay: failed.** No baseline for this runner's CPU (\`$cpu\`), and its report matches no Linux baseline. It is the \`physics-replay-candidate-$cpu\` artifact (tools/physics-replay/README.md)."
                    echo '```'
                    head -20 <<<"$result"
                    echo '```'
                } >>"$GITHUB_STEP_SUMMARY"
                echo "candidate=$cpu" >>"$GITHUB_OUTPUT"
            fi
        done
        exit "$status"
        ;;
    level-parity)
        # Every level loaded from its binary data and from its baked prefab
        # (PhysicsReplayTests.BakedLevelsMatchBytes, [Explicit]: a filter that
        # names it runs it). The binary runs are also compared with this
        # CPU's strict baseline when there is one. The table and the files of
        # every pair that differed are kept.
        status=0
        run_tests "$(editor_for "$(project_version)")" "$PWD" LevelParity EditMode '^PhysicsReplayTests\.BakedLevelsMatchBytes$' \
            -assemblyNames "$replay_assembly" -buildTarget StandaloneLinux64 || status=$?
        python3 -I -c 'import sys, xml.etree.ElementTree as ET; sys.exit(0 if any(c.get("name") == "BakedLevelsMatchBytes" and c.get("result") == "Passed" for c in ET.parse(sys.argv[1]).getroot().iter("test-case")) else 1)' \
            "$out/LevelParity.xml" || { echo "::error::PhysicsReplayTests.BakedLevelsMatchBytes did not pass (an Explicit test the filter did not run counts as not passed)."; status=1; }
        mkdir -p "$out/level-parity"
        cp Library/PhysicsReplay/level-source-check.md "$out/level-parity/" 2>/dev/null || true
        cp -R Library/PhysicsReplay/level-source-traces "$out/level-parity/" 2>/dev/null || true
        [[ ! -f "$out/level-parity/level-source-check.md" ]] || cat "$out/level-parity/level-source-check.md" >>"$GITHUB_STEP_SUMMARY"
        exit "$status"
        ;;
    build)
        # build linux|windows|android|web
        case "$2" in
            linux) target=StandaloneLinux64 method=LinuxPlayerBuild.Build ;;
            windows) target=StandaloneWindows64 method=WindowsPlayerBuild.Build ;;
            android) target=Android method=AndroidPlayerBuild.Build ;;
            web) target=WebGL method=WebPlayerBuild.Build ;;
            *) echo "Unknown build target: $2" >&2; exit 2 ;;
        esac
        run_editor "$(editor_for "$(project_version)")" "$PWD" "build-$2" \
            -buildTarget "$target" -quit -executeMethod "$method"
        ;;
    package)
        # package linux|windows|android|web: checks the player and puts one
        # archive per platform in dist/. Linux keeps its executable bits in a
        # tarball. IL2CPP's *_DoNotShip / *_ButDontShipItWithYourGame folders
        # hold debug data and stay out.
        mkdir -p dist
        case "$2" in
            linux)
                file Builds/Linux/RiseAndSwine.x86_64 | grep -q 'ELF 64-bit.*x86-64' ||
                    { echo "::error::Builds/Linux/RiseAndSwine.x86_64 is not an x86-64 executable."; exit 1; }
                tar -C Builds/Linux --exclude='*DoNotShip*' --exclude='*DontShip*' \
                    -czf dist/rise-and-swine-linux-x64.tar.gz .
                ;;
            windows)
                file "Builds/Windows/Rise and Swine.exe" | grep -q 'PE32+.*x86-64' ||
                    { echo "::error::Builds/Windows/Rise and Swine.exe is not an x64 Windows executable."; exit 1; }
                (cd Builds/Windows && zip -qr -X ../../dist/rise-and-swine-windows-x64.zip . -x '*DoNotShip*' '*DontShip*')
                ;;
            android)
                apk=Builds/Android/rise-and-swine.apk
                [[ -f "$apk" ]] || { echo "::error::No APK at $apk."; exit 1; }
                unzip -l "$apk" | grep -q 'lib/arm64-v8a/libil2cpp.so' ||
                    { echo "::error::The APK has no arm64 IL2CPP library."; exit 1; }
                cp "$apk" dist/rise-and-swine-android-arm64.apk
                ;;
            web)
                [[ -f Builds/Web/index.html ]] || { echo "::error::No index.html in Builds/Web."; exit 1; }
                (cd Builds/Web && zip -qr -X ../../dist/rise-and-swine-web.zip .)
                ;;
            linux-simhost)
                # The existing Linux player already contains SimHostBootstrap;
                # -rs-sim-port switches it into the lockstep host. Package the
                # player with the stdlib controller, guides, slot supervisor
                # and a Debian 13 Xvfb (the sandbox has none).
                command -v zstd >/dev/null || { echo "::error::zstd is needed for the sandbox archive."; exit 1; }
                [[ -f Builds/Linux/RiseAndSwine.x86_64 ]] ||
                    { echo "::error::Builds/Linux/RiseAndSwine.x86_64 is missing."; exit 1; }
                stage="$RUNNER_TEMP/rise-and-swine-linux-simhost-build"
                package="$stage/rise-and-swine-linux-simhost"
                rm -rf "$stage"
                mkdir -p "$package/tools/physics-replay"
                mkdir -p "$package/player"
                tar -C Builds/Linux --exclude='*DoNotShip*' --exclude='*DontShip*' -cf - . | tar -C "$package/player" -xf -
                bash .github/scripts/simhost-xvfb.sh "$package/xvfb"
                cp -a tools/physics-replay/sim "$package/tools/physics-replay/sim"
                cp -a tools/physics-replay/guides "$package/tools/physics-replay/guides"
                cp -a tools/physics-replay/sandbox "$package/tools/physics-replay/sandbox"
                cp tools/physics-replay/README.md "$package/tools/physics-replay/README.md"
                cp tools/physics-replay/sandbox/README.md "$package/README.md"
                # guide_header.py and coverage read the levels from this index;
                # the loader prefabs are only a fallback in a source checkout.
                python3 -I -B tools/physics-replay/sim/level_index.py --root "$PWD" \
                    --output "$package/tools/physics-replay/level_index.json"
                find "$package" -name __pycache__ -type d -prune -exec rm -rf {} +
                if [[ -n "$(find "$package" -name '*DoNotShip*' -o -name '*DontShip*')" ]]; then
                    echo "::error::The SimHost package contains IL2CPP's do-not-ship folders."
                    exit 1
                fi
                tar --zstd -cf dist/rise-and-swine-linux-simhost.tar.zst -C "$stage" rise-and-swine-linux-simhost
                # The README assumes one top-level directory; reject anything else.
                if tar --zstd -tf dist/rise-and-swine-linux-simhost.tar.zst | grep -qv '^rise-and-swine-linux-simhost/'; then
                    echo "::error::The SimHost archive has no single top-level directory."
                    rm -f dist/rise-and-swine-linux-simhost.tar.zst
                    exit 1
                fi
                size=$(stat -c%s dist/rise-and-swine-linux-simhost.tar.zst)
                if (( size > 512 * 1024 * 1024 )); then
                    echo "::error::The SimHost sandbox archive is $size bytes, over the 512 MB sandbox limit."
                    rm -f dist/rise-and-swine-linux-simhost.tar.zst
                    exit 1
                fi
                echo "SimHost sandbox archive: $size bytes"
                ;;
            *) echo "Unknown build target: $2" >&2; exit 2 ;;
        esac
        ls -l dist
        ;;
    canary)
        # canary <version>: opens a copy of the commit with Unity 7.0, compiles
        # it, stages the Linux asset bundles and runs the EditMode tests. The
        # copy is thrown away with the runner, so nothing 7.0 writes can reach
        # the repository.
        version="$2"
        copy="$RUNNER_TEMP/unity7-canary"
        rm -rf "$copy"
        mkdir -p "$copy"
        git archive HEAD | tar -x -C "$copy"
        editor="$(editor_for "$version")"
        status=0
        # The same Linux bundles as the 6.7 job's stage-bundles step, built by
        # 7.0 in the copy: the tests that start the game in Play mode load the
        # startup bundles from StreamingAssets.
        run_editor "$editor" "$copy" canary-open \
            -buildTarget StandaloneLinux64 -quit -executeMethod LinuxPlayerBuild.StageAssetBundles || status=$?
        echo "Opening the project with Unity $version and staging its Linux asset bundles exited with $status."
        grep -E 'error CS[0-9]+' "$out/canary-open.log" | sort -u | head -50 >"$out/canary-compile-errors.txt" || true
        if [[ -s "$out/canary-compile-errors.txt" ]]; then
            {
                echo "**Unity $version**: compile errors"
                echo '```'
                head -20 "$out/canary-compile-errors.txt"
                echo '```'
            } >>"$GITHUB_STEP_SUMMARY"
            exit 1
        fi
        # The strict replay has no 7.0 baseline (strict baselines are per Unity
        # version), so the canary runs the other Edit Mode assemblies, as the
        # 6.7 job's Edit Mode step does.
        assemblies="$(test_assemblies editor | grep -vx "$replay_assembly" | paste -sd ';' -)"
        run_tests "$editor" "$copy" canary-EditMode EditMode "" \
            -assemblyNames "$assemblies" -buildTarget StandaloneLinux64 || status=$?
        echo "**Unity $version**: opened (exit $status); EditMode results above." >>"$GITHUB_STEP_SUMMARY"
        exit "$status"
        ;;
    *)
        echo "Usage: $0 {prepare|install|newest-7|activate|return-license|stage-bundles|editmode|playmode|physics-replay|level-parity|build|package|canary}" >&2
        exit 2
        ;;
esac
