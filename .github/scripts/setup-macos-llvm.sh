#!/usr/bin/env bash
set -euo pipefail

developer_dir="$(xcode-select -p)"
xcode_toolchain="$developer_dir/Toolchains/XcodeDefault.xctoolchain"
overlay="$RUNNER_TEMP/XcodeLLVM.app/Contents"
overlay_developer="$overlay/Developer"
overlay_toolchains="$overlay_developer/Toolchains"
overlay_toolchain="$overlay_toolchains/XcodeDefault.xctoolchain"

brew install llvm
llvm_bin="$(brew --prefix llvm)/bin"

# Unity's macOS build program finds clang++ inside the selected Xcode bundle.
# Reuse that Xcode's Apple SDK and build tools, with LLVM's clang in the overlay.
mkdir -p "$overlay_toolchain/usr/bin"
link_entries() {
    local source="$1" destination="$2" entry
    shift 2
    for entry in "$source"/*; do
        case " $* " in
            *" ${entry##*/} "*) continue ;;
        esac
        ln -s "$entry" "$destination/"
    done
}

link_entries "${developer_dir%/Developer}" "$overlay" Developer
link_entries "$developer_dir" "$overlay_developer" Toolchains
link_entries "$developer_dir/Toolchains" "$overlay_toolchains" XcodeDefault.xctoolchain
link_entries "$xcode_toolchain" "$overlay_toolchain" usr
link_entries "$xcode_toolchain/usr" "$overlay_toolchain/usr" bin
link_entries "$xcode_toolchain/usr/bin" "$overlay_toolchain/usr/bin" clang clang++
ln -s "$llvm_bin/clang" "$overlay_toolchain/usr/bin/clang"
ln -s "$llvm_bin/clang++" "$overlay_toolchain/usr/bin/clang++"

export DEVELOPER_DIR="$overlay_developer"
xcode-select -p
sdk="$(xcrun --sdk macosx --show-sdk-path)"
compiler="$overlay_toolchain/usr/bin/clang++"
"$compiler" --version
for cpu in apple-m1 apple-m5; do
    printf '#include <string>\nint main() { return std::string("arm64").empty(); }\n' |
        "$compiler" -target arm64-apple-macos12 -isysroot "$sdk" -mcpu="$cpu" \
            -x c++ - -o "$RUNNER_TEMP/$cpu-probe"
done

printf 'DEVELOPER_DIR=%s\n' "$DEVELOPER_DIR" >> "$GITHUB_ENV"
