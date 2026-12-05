"""Run the bundled I6 probe on a native macOS arm64 CI runner.

The Unity 7.0 evidence spike runs it once per Unity version (UNITY_VERSION_FILE
names the Editor). It builds one IL2CPP player as the float reference and
three CoreCLR players that differ only in managed stripping, then loads two
Harmony releases into each CoreCLR player under four signatures:

- strip-minimal: Minimal stripping and coreclr-link.xml, as in PR #201, where
  6.7's CoreCLR failed in Harmony's constructor;
- strip-corelib: the same plus System.Private.CoreLib preserved, which tests
  whether UnityLinker removed OperatingSystem.get_Platform() from CoreLib;
- strip-disabled: no managed stripping.

Signatures: Unity's own ad-hoc one, then hardened runtime ad-hoc signatures
with allow-jit, allow-jit + allow-unsigned-executable-memory, and allow-jit +
disable-library-validation.
"""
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
HARMONY_VERSIONS = os.environ.get("I6_HARMONY_VERSIONS", "2.4.3 3.0.0-rc.10").split()
FLOAT = re.compile(r"^I6 FP (\S+) (\d+) ([0-9a-f]+)$", re.MULTILINE)
COREL_PRESERVE = '  <assembly fullname="System.Private.CoreLib" preserve="all" />\n</linker>'
BUILDS = (
    # name, backend, stripping, link.xml
    ("IL2CPP", "IL2CPP", None, None),
    ("CoreCLR-strip-minimal", "CoreCLR", "Minimal", "link"),
    ("CoreCLR-strip-corelib", "CoreCLR", "Minimal", "link+corelib"),
    ("CoreCLR-strip-disabled", "CoreCLR", "Disabled", None),
)
SIGNATURES = {
    "unity": None,
    "allow-jit": {"com.apple.security.cs.allow-jit": True},
    "allow-jit-unsigned-memory": {"com.apple.security.cs.allow-jit": True,
                                  "com.apple.security.cs.allow-unsigned-executable-memory": True},
    "allow-jit-library-validation-off": {"com.apple.security.cs.allow-jit": True,
                                         "com.apple.security.cs.disable-library-validation": True},
}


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


def mscorlib_facade():
    """mscorlib.dll of the newest .NET 10 runtime the runner has, or None."""
    dotnet = shutil.which("dotnet")
    if not dotnet:
        return None
    shared = Path(dotnet).resolve().parent / "shared/Microsoft.NETCore.App"
    found = sorted(shared.glob("10.*/mscorlib.dll"))
    return found[-1] if found else None


def play(app, name, variant, harmony=None, mod=None, facade=None):
    prefix = LOGS / f"{name}-{variant}"
    suffix = lambda ending: prefix.parent / (prefix.name + ending)  # keeps "2.4.3" whole
    command = [app / "Contents/MacOS/I6Probe", "-batchmode", "-nographics",
               "-logFile", suffix(".player.log")]
    if harmony:
        command.extend(["-i6Mods", harmony, mod])
    if facade:
        command.extend(["-i6Facade", facade])
    with suffix(".signing.log").open("w") as output:
        for args in (["-dv", "--verbose=4"], ["-d", "--entitlements", ":-"]):
            subprocess.run(["codesign", *args, app], stdout=output,
                           stderr=subprocess.STDOUT, check=False)
    status = run(command, suffix(".stdout.log"), timeout=90)
    logfile = suffix(".player.log")
    log = logfile.read_text(errors="replace") if logfile.is_file() else ""
    rows = {(n, sample): bits for n, sample, bits in FLOAT.findall(log)}
    summary = [f"{name} {variant}: process exit {status}, {len(rows)} float values"]
    lines = log.splitlines()
    for index, line in enumerate(lines):
        if line.startswith(("I6 Runtime ", "I6 Dynamic ", "I6 Hook ", "I6 Exit ", "I6 Assemblies ", "I6 Diag ", "I6 Facade ")):
            summary.append(line)
        elif line.startswith("I6 Install failure "):
            # The exception and its whole stack, up to the next probe line.
            summary.append(line)
            for follow in lines[index + 1:index + 30]:
                if not follow.startswith("   at ") and not follow.startswith(" ---> "):
                    break
                summary.append(follow)
    return rows, status, summary


def build(name, backend, stripping, link):
    app = TEMP / name / "I6Probe.app"
    app.parent.mkdir(parents=True, exist_ok=True)
    link_path = ROOT / "Player/Assets/link.xml"
    link_path.unlink(missing_ok=True)
    if link:
        text = (ROOT / "coreclr-link.xml").read_text()
        if link == "link+corelib":
            text = text.replace("</linker>", COREL_PRESERVE)
        link_path.write_text(text)
    env = dict(os.environ, I6_BACKEND=backend, I6_OUTPUT=str(app))
    if stripping:
        env["I6_STRIPPING"] = stripping
    status = run(["bash", ".github/scripts/unity-macos.sh", "build", "i6"],
                 LOGS / f"{name}-build.log", env=env, timeout=30 * 60)
    return app, status


def build_mods():
    mods = {}
    lines = []
    for version in HARMONY_VERSIONS:
        out = TEMP / "mod" / version
        status = run(["dotnet", "build", ROOT / "Mod/I6Mod.csproj", "-c", "Release", "-o", out,
                      f"-p:HarmonyVersion={version}", "--no-incremental"],
                     LOGS / f"mod-build-{version}.log", env=dict(os.environ, NUGET_PACKAGES=str(PACKAGES)))
        harmony = PACKAGES / f"lib.harmony/{version.lower()}/lib/net10.0/0Harmony.dll"
        if status or not harmony.exists():
            lines.append(f"Mod against Harmony {version}: build exit {status}, net10.0 Harmony present: {harmony.exists()}")
            continue
        mods[version] = (harmony, out / "I6Mod.dll")
    return mods, lines


def main():
    if platform.machine() != "arm64":
        raise SystemExit("The I6 probe needs a native arm64 runner.")
    LOGS.mkdir(parents=True, exist_ok=True)
    mods, summary = build_mods()
    results = {}
    only_builds = os.environ.get("I6_BUILDS", "").split()
    only_signatures = os.environ.get("I6_SIGNATURES", "").split()
    for name, backend, stripping, link in BUILDS:
        if only_builds and name not in only_builds:
            continue
        app, status = build(name, backend, stripping, link)
        if status:
            summary.append(f"{name}: build exit {status}")
            continue
        if backend == "IL2CPP":
            rows, _, lines = play(app, name, "floats")
            summary.extend(lines)
            results[name] = rows
            continue
        rows, _, lines = play(app, name, "floats")
        summary.extend(lines)
        results[name] = rows
        for signature, entitlements in SIGNATURES.items():
            if only_signatures and signature not in only_signatures:
                continue
            if entitlements:
                config = TEMP / f"{signature}.plist"
                config.write_bytes(plistlib.dumps(entitlements))
                signed = run(["codesign", "--force", "--options", "runtime", "--sign", "-",
                              "--entitlements", config, app], LOGS / f"{name}-{signature}-codesign.log")
                if signed:
                    summary.append(f"{name} {signature}: codesign exit {signed}")
                    continue
            for version, (harmony, mod) in mods.items():
                _, _, lines = play(app, name, f"{signature}-harmony-{version}", harmony, mod)
                summary.extend(lines)
                facade = mscorlib_facade()
                if facade and os.environ.get("I6_TRY_FACADE") == "1":
                    _, _, lines = play(app, name, f"{signature}-harmony-{version}-facade", harmony, mod, facade)
                    summary.extend(lines)

    reference = results.get("IL2CPP", {})
    for name, rows in results.items():
        if name == "IL2CPP":
            continue
        differences = sorted(key for key in reference.keys() & rows.keys() if rows[key] != reference[key])
        summary.append(f"IL2CPP vs {name}: {len(differences)} differing float values; "
                       f"{len(reference.keys() - rows.keys())} missing")
        for key in differences:
            summary.append(f"{key[0]}[{key[1]}] {reference[key]} -> {rows[key]}")

    summary_text = "\n".join(summary) + "\n"
    print(summary_text, end="")
    (LOGS / "summary.txt").write_text(summary_text)
    if step_summary := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(step_summary, "a") as output:
            print("### Harmony probe\n\n```text\n" + summary_text + "```", file=output)


if __name__ == "__main__":
    main()
