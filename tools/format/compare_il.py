#!/usr/bin/env python3
"""Compiles two revisions with Unity's own compiler inputs and compares the IL.

Usage:
  python3 -I tools/format/compare_il.py --unity-project DIR [--dag 200b0aE] \
      [--defines-from 200000P ...] --base REV --head REV --work DIR

For each first-party assembly in a Bee DAG (`200b0aE` is the Editor), the
script runs the exact `csc` command Bee ran (from `Library/Bee/<dag>.dag.json`
in the Unity checkout DIR, which is only read) on a copy of the response file
whose outputs go to WORK. Both revisions are exported in turn to the same
folder and compiled there, so source paths are equal too. `/shared` is dropped
so no compiler server is left running. References, analyzers and source
generators stay those of the Unity checkout, the same for both builds. Then
`SourceProof il` compares each pair of assemblies.

The Editor DAG is the one Unity rebuilds on every script change; a player DAG
is only as current as the last player build, and may list sources and
assemblies that no longer exist. `--defines-from` therefore builds the
Editor's inputs a second time with the define set of another DAG's response
file for the same assembly, so player-only `#if` branches are compiled too.
That configuration approximates the player build: its references are the
Editor's.
"""
import argparse
import json
import os
import shlex
import shutil
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import first_party_files  # noqa: E402
from run_format import find_dotnet  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
PROOF_PROJECT = os.path.join(ROOT, "tools", "format", "SourceProof", "SourceProof.csproj")
PROOF_DLL = os.path.join(ROOT, "tools", "format", "SourceProof", "bin", "Release", "net8.0", "SourceProof.dll")
PATH_OPTIONS = ("r", "reference", "analyzer", "additionalfile", "ruleset", "analyzerconfig", "keyfile", "win32res", "resource", "link")


def read_rsp(path):
    with open(path, encoding="utf-8-sig") as f:
        return [arg for line in f if line.strip() for arg in shlex.split(line)]


def is_source(arg):
    return not arg.startswith(("-", "/")) and arg.endswith(".cs")


def csc_nodes(unity_project, dag):
    with open(os.path.join(unity_project, "Library", "Bee", dag + ".dag.json"), encoding="utf-8") as f:
        nodes = json.load(f)["Nodes"]
    found = {}
    prefix = f"Csc Library/Bee/artifacts/{dag}.dag/"
    for node in nodes:
        annotation = node.get("Annotation", "")
        if annotation.startswith(prefix):
            name = annotation[len(prefix):].split(".dll")[0]
            found[name] = node
    return found


def rewrite_rsp(args, unity_project, out_dir, sources):
    lines = []
    for arg in args:
        if is_source(arg):
            continue
        key, sep, value = arg.partition(":")
        option = key.lstrip("-/").lower()
        if sep and option in ("out", "refout"):
            value = os.path.join(out_dir, os.path.basename(value))
        elif sep and option in PATH_OPTIONS and not os.path.isabs(value):
            value = os.path.join(unity_project, value)
        lines.append(f'{key}:"{value}"' if sep and option in PATH_OPTIONS + ("out", "refout") else arg)
    lines += [f'"{s}"' for s in sources]
    return "\n".join(lines) + "\n"


def is_define(arg):
    return arg.lstrip("-/").lower().startswith(("define:", "d:"))


def rsp_path(unity_project, dag, name):
    return os.path.join(unity_project, "Library", "Bee", "artifacts", dag + ".dag", name + ".rsp")


def plan(unity_project, dag, defines_from):
    """(configuration, assembly name, csc node, rsp args, sources) for each first-party assembly."""
    first_party = set(first_party_files.classify(ROOT)[0])
    jobs = []
    for name, node in sorted(csc_nodes(unity_project, dag).items()):
        args = read_rsp(rsp_path(unity_project, dag, name))
        sources = [a for a in args if is_source(a)]
        if not first_party.intersection(sources):
            continue
        if any(not os.path.isfile(os.path.join(ROOT, s)) for s in sources):
            sys.exit(f"compare_il.py: {dag}/{name}.rsp lists files this checkout does not have; "
                     "let Unity compile this revision there first")
        jobs.append((dag, name, node, args, sources))
        for other in defines_from:
            other_rsp = rsp_path(unity_project, other, name)
            if os.path.isfile(other_rsp):
                defines = [a for a in read_rsp(other_rsp) if is_define(a)]
                swapped = [a for a in args if not is_define(a)] + defines
                jobs.append((f"{dag}-with-{other}-defines", name, node, swapped, sources))
    return jobs


def export(rev, tree):
    shutil.rmtree(tree, ignore_errors=True)
    os.makedirs(tree)
    archive = subprocess.run(["git", "archive", rev], cwd=ROOT, capture_output=True, check=True).stdout
    subprocess.run(["tar", "-x", "-C", tree], input=archive, check=True)


def build(jobs, unity_project, tree, out_root):
    for dag, name, node, args, sources in jobs:
        out_dir = os.path.join(out_root, dag)
        os.makedirs(out_dir, exist_ok=True)
        rsp = os.path.join(out_dir, name + ".rsp")
        with open(rsp, "w", encoding="utf-8") as f:
            f.write(rewrite_rsp(args, unity_project, out_dir, sources))
        command = []
        for arg in shlex.split(node["Action"]):
            if arg == "/shared":
                continue
            if arg.startswith("@") and arg.endswith(".rsp"):
                arg = "@" + rsp
            elif arg.startswith("@") and not os.path.isabs(arg[1:]):
                arg = "@" + os.path.join(unity_project, arg[1:])
            command.append(arg)
        env = dict(os.environ, **{e["Key"]: e["Value"] for e in node.get("Env", [])})
        result = subprocess.run(command, cwd=tree, env=env, capture_output=True, text=True)
        if result.returncode != 0:
            print(result.stdout[-4000:], file=sys.stderr)
            sys.exit(f"compare_il.py: {dag}/{name} does not compile")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--unity-project", required=True)
    parser.add_argument("--dag", default="200b0aE", help="Bee DAG to rebuild (default: 200b0aE, the Editor)")
    parser.add_argument("--defines-from", action="append", default=[],
                        help="also build each assembly with the defines of this DAG, such as a player's")
    parser.add_argument("--base", required=True)
    parser.add_argument("--head", required=True)
    parser.add_argument("--work", required=True, help="scratch folder outside the repository")
    args = parser.parse_args()
    work = os.path.abspath(args.work)
    if work == ROOT or work.startswith(ROOT + os.sep):
        sys.exit("compare_il.py: --work must be outside the repository")
    unity_project = os.path.abspath(args.unity_project)

    jobs = plan(unity_project, args.dag, args.defines_from)
    tree = os.path.join(work, "tree")
    for side, rev in (("base", args.base), ("head", args.head)):
        print(f"Building {side} ({rev})", flush=True)
        export(rev, tree)
        build(jobs, unity_project, tree, os.path.join(work, side))
    shutil.rmtree(tree)

    dotnet = find_dotnet()
    subprocess.run([dotnet, "build", PROOF_PROJECT,
                    "-c", "Release", "-v", "q", "--nologo"], check=True, capture_output=True)
    failed = 0
    for dag, name, _, rsp_args, _ in jobs:
        search = []
        for arg in rsp_args:
            key, sep, value = arg.partition(":")
            if sep and key.lstrip("-/").lower() in ("r", "reference"):
                folder = os.path.dirname(value if os.path.isabs(value) else os.path.join(unity_project, value))
                if folder not in search:
                    search += [folder]
        result = subprocess.run(
            [dotnet, PROOF_DLL, "il", *[a for f in search for a in ("--search", f)],
             "--base", os.path.join(work, "base", dag, name + ".dll"),
             "--head", os.path.join(work, "head", dag, name + ".dll"),
             "--dump", os.path.join(work, "dump", dag)],
            capture_output=True, text=True)
        print(f"{dag}: {result.stdout.strip()}{result.stderr.strip()}", flush=True)
        failed += result.returncode != 0
    print(f"{len(jobs)} assemblies compared, {failed} different.")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
