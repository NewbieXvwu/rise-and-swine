#!/usr/bin/env bash
set -euo pipefail

version="$(awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt)"
editor_root="/Applications/Unity/Hub/Editor"
unity_app="$editor_root/$version/Unity.app"
editor="$unity_app/Contents/MacOS/Unity"
client="$unity_app/Contents/Helpers/UnityLicensingClient.app/Contents/MacOS/Unity.Licensing.Client"
license_log="$RUNNER_TEMP/unity-license.log"
license_mode_file="$RUNNER_TEMP/unity-license-mode"

case "${1:-}" in
    install)
        revision="$(awk '/^m_EditorVersionWithRevision:/ { gsub(/[()]/, "", $3); print $3 }' ProjectSettings/ProjectVersion.txt)"
        unity_cli="$RUNNER_TEMP/unity-cli"
        mkdir -p "$unity_cli" "$editor_root"
        curl --fail --silent --show-error --location --retry 3 \
            https://public-cdn.cloud.unity3d.com/hub/prod/cli/install.sh -o "$unity_cli/install.sh"
        UNITY_CLI_HOME="$unity_cli" bash "$unity_cli/install.sh"
        "$unity_cli/bin/unity" install-path --set "$editor_root" --non-interactive
        "$unity_cli/bin/unity" install "$version" --changeset "$revision" --module mac-il2cpp \
            --architecture arm64 --child-modules --accept-eula --yes --non-interactive
        ;;
    activate)
        umask 077
        if [[ -n "${UNITY_EMAIL:-}" && -n "${UNITY_PASSWORD:-}" ]]; then
            if [[ -n "${UNITY_SERIAL:-}" ]]; then
                mode=serial
                if ! "$editor" -batchmode -nographics -quit -logFile - -serial "$UNITY_SERIAL" \
                    -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" >"$license_log" 2>&1; then
                    echo "::error::Unity rejected the serial activation."
                    exit 1
                fi
            else
                mode=personal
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
            mode=file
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

        printf '%s\n' "$mode" >"$license_mode_file"
        echo "Unity activation completed."
        ;;
    build)
        # Unity 6000.6's old intrinsics use ::llabs without including the
        # standard header that declares it. Apple's SDK + upstream LLVM no
        # longer pull that declaration in transitively when building the PCH.
        # Only change the freshly installed runner header; keep all flags,
        # generated game sources and the native M1/M5 targets intact.
        header="$unity_app/Contents/Resources/Scripting/il2cpp/libil2cpp/codegen/il2cpp-codegen-oldintrinsics.h"
        if grep -q 'llabs(' "$header" && ! grep -Eq '^# *include *[<"]stdlib\.h[>"]' "$header"; then
            sudo /usr/bin/sed -i '' '1i\
#include <stdlib.h>
' "$header"
        fi
        "$editor" -batchmode -nographics -quit -accept-apiupdate -logFile - \
            -projectPath "$PWD" -buildTarget StandaloneOSX -executeMethod MacReleaseBuild.Build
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
            echo "::warning::Unity did not confirm that the runner released its license."
        fi
        ;;
    *)
        echo "Usage: $0 {install|activate|build|return-license}" >&2
        exit 2
        ;;
esac
