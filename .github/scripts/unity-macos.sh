#!/usr/bin/env bash
set -euo pipefail

version_file="${UNITY_VERSION_FILE:-ProjectSettings/ProjectVersion.txt}"
version="$(awk '/^m_EditorVersion:/ { print $2 }' "$version_file")"
editor_root="/Applications/Unity/Hub/Editor"
unity_app="$editor_root/$version/Unity.app"
editor="$unity_app/Contents/MacOS/Unity"
client="$unity_app/Contents/Helpers/UnityLicensingClient.app/Contents/MacOS/Unity.Licensing.Client"
license_log="$RUNNER_TEMP/unity-license.log"
license_mode_file="$RUNNER_TEMP/unity-license-mode"

# Unity 6000.6's old intrinsics use ::llabs without including the standard
# header that declares it. Apple's SDK and Xcode's clang no longer pull that
# declaration in transitively when building the PCH, and the iOS Xcode project
# compiles its own copy against the same SDK. Only add the include; keep all
# flags, generated game sources and compiler targets intact.
patch_llabs_header() {
    local header="$1" sudo=""
    [[ -w "$header" ]] || sudo=sudo
    if grep -q 'llabs(' "$header" && ! grep -Eq '^# *include *[<"]stdlib\.h[>"]' "$header"; then
        $sudo /usr/bin/sed -i '' '1i\
#include <stdlib.h>
' "$header"
    fi
}

case "${1:-}" in
    install)
        # mac-il2cpp (default), ios, or several modules (mac-il2cpp mac-coreclr).
        shift
        modules=("${@:-mac-il2cpp}")
        revision="$(awk '/^m_EditorVersionWithRevision:/ { gsub(/[()]/, "", $3); print $3 }' "$version_file")"
        unity_cli="$RUNNER_TEMP/unity-cli"
        mkdir -p "$unity_cli" "$editor_root"
        curl --fail --silent --show-error --location --retry 3 \
            https://public-cdn.cloud.unity3d.com/hub/prod/cli/install.sh -o "$unity_cli/install.sh"
        UNITY_CLI_HOME="$unity_cli" bash "$unity_cli/install.sh"
        "$unity_cli/bin/unity" install-path --set "$editor_root" --non-interactive
        "$unity_cli/bin/unity" install "$version" --changeset "$revision" --module "${modules[@]}" \
            --architecture arm64 --child-modules --accept-eula --yes --non-interactive
        ;;
    activate)
        # The mode is written before activating, so return-license also runs
        # after an activation that failed or was cancelled half-way.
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
    build)
        patch_llabs_header "$unity_app/Contents/Resources/Scripting/il2cpp/libil2cpp/codegen/il2cpp-codegen-oldintrinsics.h"
        project="$PWD"
        case "${2:-mac}" in
            mac) target=StandaloneOSX method=MacReleaseBuild.Build ;;
            replay)
                # One Editor process per backend, its log in the evidence
                # directory under a stall watchdog, and the IL2CPP
                # intermediates deleted between builds (the runner has about
                # 7 GB free). A backend that fails is reported by
                # compare_macos_players.py; the step fails only when none built.
                evidence="$RS_REPLAY_OUTPUT/evidence"
                mkdir -p "$evidence"
                built=0
                for backend in ${RS_REPLAY_BACKENDS:-IL2CPP Mono2x CoreCLR}; do
                    if RS_REPLAY_BACKENDS="$backend" python3 -I .github/scripts/watchdog.py \
                        --label "$backend player build" --log "$evidence/build-$backend.log" \
                        --silence 900 --timeout 2400 -- \
                        "$editor" -batchmode -nographics -quit -logFile - \
                        -projectPath "$PWD" -buildTarget StandaloneOSX -executeMethod MacReplayBuild.Build \
                        && [[ -d "$RS_REPLAY_OUTPUT/$backend/StrictReplay.app" ]]; then
                        built=$((built + 1))
                    else
                        echo "::warning::The $backend replay player did not build; see build-$backend.log in the macos-strict-replay artifact."
                        mkdir -p "$RS_REPLAY_OUTPUT/$backend"
                        [[ -f "$RS_REPLAY_OUTPUT/$backend/build-failed.txt" ]] ||
                            echo "the Editor build stopped; see build-$backend.log" >"$RS_REPLAY_OUTPUT/$backend/build-failed.txt"
                    fi
                    rm -rf Library/Bee/artifacts/MacStandalonePlayerBuildProgram \
                        "$RS_REPLAY_OUTPUT/$backend"/*_BackUpThisFolder_ButDontShipItWithYourGame
                    df -h . | tail -n 1
                done
                [[ "$built" -gt 0 ]] || { echo "::error::No replay player built."; exit 1; }
                exit 0
                ;;
            ios) target=iOS method=IosReleaseBuild.Build ;;
            i6) target=StandaloneOSX method=I6Build.Run project="$PWD/tools/i6-harmony/Player" ;;
            *) echo "Unknown build target: $2" >&2; exit 2 ;;
        esac
        "$editor" -batchmode -nographics -quit -logFile - \
            -projectPath "$project" -buildTarget "$target" -executeMethod "$method"
        ;;
    xcode-ios)
        # Compile the exported Xcode project without code signing, strip the
        # local symbols of UnityFramework into a dSYM, and pack the app into
        # Payload/ the way an .ipa is laid out.
        out="$PWD/Builds/iOS"
        project="$(find "$out" -maxdepth 1 -name '*.xcodeproj' | head -n 1)"
        [[ -n "$project" ]] || { echo "::error::Unity did not export an Xcode project."; exit 1; }
        # The project carries its own copy of libil2cpp.
        while IFS= read -r header; do
            patch_llabs_header "$header"
        done < <(find "$out" -name il2cpp-codegen-oldintrinsics.h)
        app_target="$(xcodebuild -list -json -project "$project" |
            jq -r '.project.targets[] | select(. != "UnityFramework" and (endswith("Tests") | not))' | head -n 1)"
        echo "Building $app_target from ${project##*/}"
        products="$RUNNER_TEMP/ios-products"
        xcodebuild -project "$project" -target "$app_target" -configuration Release \
            -sdk iphoneos ARCHS=arm64 ONLY_ACTIVE_ARCH=NO SYMROOT="$products" \
            CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO CODE_SIGN_IDENTITY="" \
            CODE_SIGN_ENTITLEMENTS="" DEVELOPMENT_TEAM="" -quiet build
        app="$(find "$products/Release-iphoneos" -maxdepth 1 -name '*.app' | head -n 1)"
        [[ -n "$app" ]] || { echo "::error::xcodebuild did not produce an app."; exit 1; }
        # UnityFramework keeps about half a million local symbols, a third of
        # the binary (docs/research/build-size.md, step 1). Keep them in a
        # dSYM made from the unstripped binary, so crash reports of this
        # build can still be symbolicated, then strip them (strip -x keeps
        # every global symbol, so linking and dlsym are unchanged).
        framework="$app/Frameworks/UnityFramework.framework/UnityFramework"
        [[ -f "$framework" ]] || { echo "::error::The app has no UnityFramework."; exit 1; }
        dsyms="$RUNNER_TEMP/dSYMs"
        rm -rf "$dsyms"
        mkdir -p "$dsyms" dist
        xcrun dsymutil "$framework" -o "$dsyms/UnityFramework.framework.dSYM"
        uuid() { xcrun dwarfdump --uuid "$1" | awk '{print $2}'; }
        locals() { nm "$1" | awk 'NF == 3 && $2 ~ /^[a-z]$/' | wc -l | tr -d ' '; }
        nm -gU "$framework" | sort >"$RUNNER_TEMP/exports-before.txt"
        size_before="$(stat -f %z "$framework")"
        locals_before="$(locals "$framework")"
        uuid_before="$(uuid "$framework")"
        # ld gives an arm64 binary an ad-hoc signature even without signing;
        # strip invalidates it, so sign it ad hoc again the same way (a
        # sideloading tool replaces it on install).
        signed=false
        codesign -v "$framework" 2>/dev/null && signed=true
        xcrun strip -x "$framework"
        if [[ "$signed" == true ]]; then
            codesign --force --sign - "$framework"
            codesign -v "$framework"
        fi
        nm -gU "$framework" | sort >"$RUNNER_TEMP/exports-after.txt"
        cmp -s "$RUNNER_TEMP/exports-before.txt" "$RUNNER_TEMP/exports-after.txt" ||
            { echo "::error::Stripping changed the exported symbols of UnityFramework."; exit 1; }
        [[ "$(uuid "$framework")" == "$uuid_before" ]] || { echo "::error::Stripping changed the UUID of UnityFramework."; exit 1; }
        [[ "$(uuid "$dsyms/UnityFramework.framework.dSYM")" == "$uuid_before" ]] ||
            { echo "::error::The dSYM does not match UnityFramework."; exit 1; }
        size_after="$(stat -f %z "$framework")"
        locals_after="$(locals "$framework")"
        (cd "$dsyms" && zip -qry -X "$OLDPWD/dist/rise-and-swine-ios-dSYMs.zip" .)
        mib() { awk -v b="$1" 'BEGIN { printf "%.2f", b / 1048576 }'; }
        {
            echo "### UnityFramework symbols"
            echo "- $(mib "$size_before") → $(mib "$size_after") MiB, local symbols $locals_before → $locals_after, UUID $uuid_before (unchanged, matches the dSYM)"
            echo "- $(wc -l <"$RUNNER_TEMP/exports-after.txt" | tr -d ' ') defined global symbols, unchanged"
        } | tee -a "${GITHUB_STEP_SUMMARY:-/dev/null}"
        payload="$RUNNER_TEMP/ipa/Payload"
        rm -rf "${payload%/*}"
        mkdir -p "$payload"
        ditto "$app" "$payload/${app##*/}"
        (cd "${payload%/*}" && zip -qry -X "$OLDPWD/dist/rise-and-swine-ios.ipa" Payload)
        ;;
    return-license)
        if [[ ! -f "$license_mode_file" ]]; then
            exit 0
        fi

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
    *)
        echo "Usage: $0 {install [module ...]|activate|build [mac|replay|ios|i6]|xcode-ios|return-license}" >&2
        exit 2
        ;;
esac
