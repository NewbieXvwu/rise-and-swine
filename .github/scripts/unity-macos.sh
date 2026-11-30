#!/usr/bin/env bash
set -euo pipefail

version="$(awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt)"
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
        # mac-il2cpp (default) or ios.
        module="${2:-mac-il2cpp}"
        revision="$(awk '/^m_EditorVersionWithRevision:/ { gsub(/[()]/, "", $3); print $3 }' ProjectSettings/ProjectVersion.txt)"
        unity_cli="$RUNNER_TEMP/unity-cli"
        mkdir -p "$unity_cli" "$editor_root"
        curl --fail --silent --show-error --location --retry 3 \
            https://public-cdn.cloud.unity3d.com/hub/prod/cli/install.sh -o "$unity_cli/install.sh"
        UNITY_CLI_HOME="$unity_cli" bash "$unity_cli/install.sh"
        "$unity_cli/bin/unity" install-path --set "$editor_root" --non-interactive
        "$unity_cli/bin/unity" install "$version" --changeset "$revision" --module "$module" \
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
        case "${2:-mac}" in
            mac) target=StandaloneOSX method=MacReleaseBuild.Build ;;
            ios) target=iOS method=IosReleaseBuild.Build ;;
            *) echo "Unknown build target: $2" >&2; exit 2 ;;
        esac
        "$editor" -batchmode -nographics -quit -logFile - \
            -projectPath "$PWD" -buildTarget "$target" -executeMethod "$method"
        ;;
    xcode-ios)
        # Compile the exported Xcode project without code signing and pack the
        # app into Payload/ the way an .ipa is laid out.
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
        payload="$RUNNER_TEMP/ipa/Payload"
        rm -rf "${payload%/*}"
        mkdir -p "$payload" dist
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
        echo "Usage: $0 {install [mac-il2cpp|ios]|activate|build [mac|ios]|xcode-ios|return-license}" >&2
        exit 2
        ;;
esac
