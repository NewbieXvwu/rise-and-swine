"""Run the bundled I6 probe on a native macOS arm64 CI runner."""
import os
from pathlib import Path
import platform
import plistlib
import re
import shutil
import subprocess

ROOT = Path(__file__).resolve().parent
TEMP = Path(os.environ["RUNNER_TEMP"]) / "i6-harmony"
LOGS = TEMP / "logs"
PACKAGES = TEMP / "packages"
MOD = TEMP / "mod" / "I6Mod.dll"
BACKENDS = ("IL2CPP", "Mono2x", "CoreCLR")
FLOAT = re.compile(r"^I6 FP (\S+) (\d+) ([0-9a-f]+)$", re.MULTILINE)


def run(command, log, *, env=None, timeout=None):
    with log.open("w") as output:
        try:
            status = subprocess.run(command, stdout=output, stderr=subprocess.STDOUT,
                                    env=env, timeout=timeout).returncode
        except subprocess.TimeoutExpired:
            print(f"Timed out after {timeout}s", file=output)
            status = 124
        print(f"Process exit: {status}", file=output)
    return status


def play(app, backend, variant, harmony=None):
    prefix = LOGS / f"{backend}-{variant}"
    command = [app / "Contents/MacOS/I6Probe", "-batchmode", "-nographics",
               "-logFile", prefix.with_suffix(".player.log")]
    env = dict(os.environ)
    if harmony:
        command.extend(["-i6Mods", harmony, MOD])
        if backend == "CoreCLR":
            env["DOTNET_JitDisasm"] = "I6Probe:Early I6Probe:Late I6Probe:HotTarget I6Probe:HotLoop I6Probe:MultiplyAdd I6Probe:AddSubtract"
        else:
            env["MONO_VERBOSE_METHOD"] = "I6Probe:MultiplyAdd"

    with prefix.with_suffix(".signing.log").open("w") as output:
        for args in (["-dv", "--verbose=4"], ["-d", "--entitlements", ":-"]):
            subprocess.run(["codesign", *args, app], stdout=output,
                           stderr=subprocess.STDOUT, check=False)
    status = run(command, prefix.with_suffix(".stdout.log"), env=env, timeout=75)
    logfile = prefix.with_suffix(".player.log")
    log = logfile.read_text(errors="replace") if logfile.is_file() else ""
    rows = {(name, sample): bits for name, sample, bits in FLOAT.findall(log)}
    summary = [f"{backend} {variant}: process exit {status}, {len(rows)} float values"]
    for line in log.splitlines():
        if line.startswith(("I6 Runtime ", "I6 Dynamic ", "I6 Hook ", "I6 Exit ", "I6 Install failure ")):
            summary.append(line)
    return rows, status, summary


def disassemble_il2cpp():
    build = ROOT / "Player/Library/Bee/artifacts/MacStandalonePlayerBuildProgram"
    for library in build.glob("*/GameAssembly.dylib"):
        result = subprocess.run(["xcrun", "nm", "-an", library], capture_output=True, text=True)
        names = [line.split()[-1] for line in result.stdout.splitlines()
                 if re.search(r" _I6Probe_\w+_m[0-9A-Fa-f]+$", line)]
        if names:
            run(["xcrun", "llvm-objdump", f"--disassemble-symbols={','.join(names)}", library],
                LOGS / "IL2CPP-assembly.log", timeout=30)


def main():
    if platform.machine() != "arm64":
        raise SystemExit("The I6 probe needs a native arm64 runner.")
    LOGS.mkdir(parents=True, exist_ok=True)
    subprocess.run(["xcrun", "clang", "--version"], check=True)
    mod_status = run(["dotnet", "build", ROOT / "Mod/I6Mod.csproj", "-c", "Release",
                      "-o", MOD.parent], LOGS / "mod-build.log",
                     env=dict(os.environ, NUGET_PACKAGES=str(PACKAGES)))
    results = {}
    summary = []
    for backend in BACKENDS:
        app = TEMP / backend / "I6Probe.app"
        app.parent.mkdir(parents=True, exist_ok=True)
        if backend == "CoreCLR":
            shutil.copyfile(ROOT / "coreclr-link.xml", ROOT / "Player/Assets/link.xml")
        status = run(["bash", ".github/scripts/unity-macos.sh", "build", "i6"],
                     LOGS / f"{backend}-build.log",
                     env=dict(os.environ, I6_BACKEND=backend, I6_OUTPUT=str(app)), timeout=30 * 60)
        if status:
            summary.append(f"{backend}: build exit {status}")
            continue
        if backend == "IL2CPP":
            disassemble_il2cpp()
            harmony = None
        else:
            framework = "net10.0" if backend == "CoreCLR" else "net472"
            harmony = PACKAGES / f"lib.harmony/2.4.3/lib/{framework}/0Harmony.dll" if not mod_status else None
        rows, status, lines = play(app, backend, "unity", harmony)
        summary.extend(lines)
        if not rows and harmony:
            rows, _, lines = play(app, backend, "floats-only")
            summary.extend(lines)
        results[backend] = rows

        if harmony:
            # First test the narrow hardened configuration. Expand only on failure.
            for variant in ("allow-jit", "allow-jit-library-validation-off"):
                entitlements = {"com.apple.security.cs.allow-jit": True}
                if variant != "allow-jit":
                    entitlements["com.apple.security.cs.disable-library-validation"] = True
                config = TEMP / f"{variant}.plist"
                config.write_bytes(plistlib.dumps(entitlements))
                signed = run(["codesign", "--force", "--options", "runtime", "--sign", "-",
                              "--entitlements", config, app], LOGS / f"{backend}-{variant}-codesign.log")
                if signed:
                    summary.append(f"{backend} {variant}: codesign exit {signed}")
                    continue
                variant_rows, status, lines = play(app, backend, variant, harmony)
                summary.extend(lines)
                if not results[backend]:
                    results[backend] = variant_rows
                if status == 0:
                    break

    reference = results.get("IL2CPP", {})
    complete = not mod_status and bool(reference)
    for backend in BACKENDS[1:]:
        rows = results.get(backend, {})
        missing = reference.keys() - rows.keys()
        complete &= not missing
        differences = sorted(key for key in reference.keys() & rows.keys() if rows[key] != reference[key])
        summary.append(f"IL2CPP vs {backend}: {len(differences)} differing float values; {len(missing)} missing")
        for key in differences:
            summary.append(f"{key[0]}[{key[1]}] {reference[key]} -> {rows[key]}")

    summary_text = "\n".join(summary) + "\n"
    print(summary_text, end="")
    (LOGS / "summary.txt").write_text(summary_text)
    if step_summary := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(step_summary, "a") as output:
            print("### Backend probe\n\n```text\n" + summary_text + "```", file=output)
    if not complete:
        raise SystemExit("Probe did not collect all three float controls or failed to compile the sample mod.")


if __name__ == "__main__":
    main()
