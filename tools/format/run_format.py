#!/usr/bin/env python3
"""Runs one `dotnet format` pass over the first-party C# files.

Usage:
  python3 -I tools/format/run_format.py [--inputs SNAPSHOT | --bee DAG_DIR --unity-project DIR] --work DIR \
      [--only PREFIX ...] -- whitespace
  python3 -I tools/format/run_format.py ... -- style --diagnostics IDE0003 --severity info
  python3 -I tools/format/run_format.py ... -- style --diagnostics IDE0002 --severity info

`--severity` is the lowest severity that is fixed, and dotnet format skips a
diagnostic below it without a message. The projects therefore get a rule set
that reports the pass's `--diagnostics` as info, so `--severity info` works
for IDE0002 (hidden by default) on .NET 8 and 10 alike.

`dotnet format` needs a project. Unity's generated .csproj files are not in
Git, so this builds a temporary SDK project per Unity assembly from the Bee
compiler response files of the same revision: a compile-input snapshot
(snapshot_inputs.py; by default the one for this checkout's first-parent
history), or a live Unity checkout that has compiled it (DAG_DIR is
`Library/Bee/artifacts/<dag>` there: `200b0aE.dag` is the Editor). Each project lists the exact sources, references, defines,
language version and unsafe switch of its response file, with implicit usings,
SDK-generated assembly attributes and default items off. Sources are taken
from this checkout, references from the snapshot or Unity checkout, which is
only read.
The tools with a checked-in project under tools/ are formatted through a copy
of that project in WORK.

Only files listed by first_party_files.py are passed to `--include`, so
vendored code in the same assemblies is left alone. A first-party file that is
in no project is an error: it would silently miss the pass.

The generated projects and their restore output go to WORK, outside the
repository.
"""
import argparse
import difflib
import os
import shlex
import shutil
import subprocess
import sys
from xml.etree import ElementTree
from xml.sax.saxutils import escape, quoteattr

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import first_party_files  # noqa: E402
import snapshot_inputs  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
PROOF_PROJECT = os.path.join(ROOT, "tools", "format", "SourceProof", "SourceProof.csproj")
PROOF_DLL = os.path.join(ROOT, "tools", "format", "SourceProof", "bin", "Release", "net8.0", "SourceProof.dll")
DOTNET_ENV = {
    "DOTNET_NOLOGO": "1",
    "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
    "DOTNET_SKIP_FIRST_TIME_EXPERIENCE": "1",
}


def find_dotnet():
    for candidate in (shutil.which("dotnet"), os.path.expanduser("~/.dotnet/dotnet")):
        if candidate and os.access(candidate, os.X_OK):
            listed = subprocess.run([candidate, "--list-sdks"], capture_output=True, text=True)
            if listed.returncode == 0 and listed.stdout.strip():
                return candidate
    sys.exit("run_format.py: no dotnet host with an SDK was found")


def read_rsp(path):
    """The arguments of a Bee response file, one per line, quotes removed."""
    args = []
    with open(path, encoding="utf-8-sig") as f:
        for line in f:
            line = line.strip()
            if line:
                args.extend(shlex.split(line))
    return args


class Assembly:
    def __init__(self, name):
        self.name = name
        self.sources = []
        self.references = []
        self.defines = []
        self.nowarn = []
        self.lang_version = None
        self.unsafe = False


def parse_rsp(path, unity_project):
    def resolve(p):
        return p if os.path.isabs(p) else os.path.join(unity_project, p)

    assembly = None
    rest = []
    for arg in read_rsp(path):
        key, _, value = arg.partition(":")
        key = key.lstrip("-/").lower()
        if key == "out":
            assembly = Assembly(os.path.splitext(os.path.basename(value))[0])
        elif key in ("r", "reference"):
            rest.append(("r", resolve(value)))
        elif key in ("define", "d"):
            rest.append(("d", value))
        elif key == "nowarn":
            rest.append(("w", value))
        elif key == "langversion":
            rest.append(("l", value))
        elif arg.lower() in ("/unsafe+", "-unsafe+", "/unsafe", "-unsafe"):
            rest.append(("u", True))
        elif not arg.startswith(("-", "/")) and arg.endswith(".cs"):
            rest.append(("s", arg))
    if assembly is None:
        sys.exit(f"run_format.py: {path} has no -out argument")
    for kind, value in rest:
        if kind == "r":
            assembly.references.append(value)
        elif kind == "d":
            assembly.defines.extend(v for v in value.split(";") if v)
        elif kind == "w":
            assembly.nowarn.extend(v for v in value.split(",") if v)
        elif kind == "l":
            assembly.lang_version = value
        elif kind == "u":
            assembly.unsafe = True
        else:
            assembly.sources.append(value)
    return assembly


def project_xml(assembly, ruleset):
    props = [
        ("TargetFramework", "netstandard2.1"),
        ("OutputType", "Library"),
        ("AssemblyName", assembly.name),
        ("EnableDefaultItems", "false"),
        ("DisableImplicitFrameworkReferences", "true"),
        ("NoStdLib", "true"),
        ("NoCompilerStandardLib", "true"),
        ("ImplicitUsings", "disable"),
        ("Nullable", "disable"),
        ("GenerateAssemblyInfo", "false"),
        ("GenerateTargetFrameworkAttribute", "false"),
        ("AllowUnsafeBlocks", "true" if assembly.unsafe else "false"),
        ("DefineConstants", ";".join(assembly.defines)),
        ("NoWarn", ";".join(assembly.nowarn)),
    ]
    if assembly.lang_version:
        props.append(("LangVersion", assembly.lang_version))
    if ruleset:
        props.append(("CodeAnalysisRuleSet", ruleset))
    lines = ['<Project Sdk="Microsoft.NET.Sdk">', "  <PropertyGroup>"]
    lines += [f"    <{k}>{escape(v)}</{k}>" for k, v in props]
    lines += ["  </PropertyGroup>", "  <ItemGroup>"]
    lines += [f"    <Compile Include={quoteattr(os.path.join(ROOT, s))} />" for s in assembly.sources]
    lines += ["  </ItemGroup>", "  <ItemGroup>"]
    for r in assembly.references:
        name = os.path.splitext(os.path.basename(r))[0]
        lines += [f"    <Reference Include={quoteattr(name)}><HintPath>{escape(r)}</HintPath></Reference>"]
    lines += ["  </ItemGroup>", "</Project>", ""]
    return "\n".join(lines)


BOM = b"\xef\xbb\xbf"


def split_lines(data):
    """(content, terminator) pairs; the terminator is b"" on an unterminated last line."""
    lines = []
    start = 0
    i = 0
    while i < len(data):
        if data[i:i + 1] in (b"\r", b"\n"):
            end = i + (2 if data[i:i + 2] == b"\r\n" else 1)
            lines.append((data[start:i], data[i:end]))
            start = i = end
        else:
            i += 1
    if start < len(data):
        lines.append((data[start:], b""))
    return lines


def retab(content, tab_width=4):
    """The line with its indentation in tabs and no trailing whitespace."""
    body = content.lstrip(b" \t")
    column = 0
    for c in content[:len(content) - len(body)]:
        column = column + tab_width - column % tab_width if c == 9 else column + 1
    if not body.strip():
        return b""
    return b"\t" * (column // tab_width) + b" " * (column % tab_width) + body.rstrip(b" \t")


def keep_line_structure(before, after):
    """The whitespace pass may change spacing and indentation, not lines.

    The Roslyn formatter has no option to keep a brace or `catch` on its line:
    it splits `try {` and `} catch (...) {` in the Allman-style tree, and it
    writes its own line terminator where it rewrites a line break (LF in the
    one CRLF file). Lines the formatter changed only in whitespace keep its
    version; lines it joined or split keep the original break, re-indented
    with tabs; every line keeps its original terminator; the BOM is kept.
    """
    bom = BOM if before.startswith(BOM) else b""
    old = split_lines(before[len(bom):])
    new = split_lines(after[len(BOM):] if after.startswith(BOM) else after)

    def key(line):
        return bytes(b for b in line[0] if b not in b" \t\f\v")

    matcher = difflib.SequenceMatcher(None, [key(l) for l in old], [key(l) for l in new], autojunk=False)
    out = [bom]
    for op, i1, i2, j1, j2 in matcher.get_opcodes():
        for k in range(i2 - i1):
            content = new[j1 + k][0] if op == "equal" else retab(old[i1 + k][0])
            out.append(content + old[i1 + k][1])
    return b"".join(out)


def tool_projects():
    """The checked-in SDK projects under tools/ and the C# files they compile.

    Each is formatted through a copy in WORK that lists its sources explicitly
    and uses the pass's rule set, so nothing is written next to it.
    """
    listed = subprocess.run(["git", "ls-files", "-z", "--", "tools/*.csproj"],
                            cwd=ROOT, capture_output=True, check=True).stdout.decode("utf-8")
    projects = []
    for project in sorted(p for p in listed.split("\0") if p):
        directory = os.path.join(ROOT, os.path.dirname(project))
        sources = []
        for current, dirs, files in os.walk(directory):
            dirs[:] = [d for d in dirs if d not in ("bin", "obj")]
            sources += [os.path.relpath(os.path.join(current, f), ROOT) for f in files if f.endswith(".cs")]
        projects.append((os.path.join(ROOT, project), sorted(sources)))
    return projects


def tool_project_xml(project, sources, ruleset):
    """A copy of a checked-in tool project that compiles the same files from WORK."""
    tree = ElementTree.parse(project)
    root = tree.getroot()
    # The copy lives in WORK, so items that name files next to the original
    # (such as a source shared with another tool) must not stay relative.
    for item in root.iter():
        include = item.get("Include")
        if include and not os.path.isabs(include):
            target = os.path.normpath(os.path.join(os.path.dirname(project), include))
            if os.path.exists(target):
                item.set("Include", target)
    group = ElementTree.SubElement(root, "PropertyGroup")
    ElementTree.SubElement(group, "EnableDefaultCompileItems").text = "false"
    if ruleset:
        ElementTree.SubElement(group, "CodeAnalysisRuleSet").text = ruleset
    items = ElementTree.SubElement(root, "ItemGroup")
    for source in sources:
        ElementTree.SubElement(items, "Compile", Include=os.path.join(ROOT, source))
    return ElementTree.tostring(root, encoding="unicode") + "\n"


def diagnostics(format_args):
    """The diagnostic IDs a `dotnet format style/analyzers` pass is limited to."""
    if "--diagnostics" not in format_args:
        return []
    ids = []
    for arg in format_args[format_args.index("--diagnostics") + 1:]:
        if arg.startswith("-"):
            break
        ids.append(arg)
    return ids


def write_ruleset(work, ids):
    """A rule set that reports each diagnostic as info.

    `dotnet format --severity` is the lowest severity that gets fixed, and a
    diagnostic below it is skipped without a message. IDE0002 defaults to
    hidden; .NET 8's dotnet format does not accept `--severity hidden`, and a
    global analyzer config in WORK is not read for sources in the repository.
    A rule set in the generated projects works on .NET 8 and 10, so every pass
    runs with `--severity info` and the repository's .editorconfig is unchanged.
    """
    path = os.path.join(work, "pass.ruleset")
    rules = "\n".join(f'    <Rule Id="{escape(i)}" Action="Info" />' for i in ids)
    with open(path, "w", encoding="utf-8") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n'
                '<RuleSet Name="Formatter pass" ToolsVersion="17.0">\n'
                '  <Rules AnalyzerId="Microsoft.CodeAnalysis.CSharp.Features" RuleNamespace="Microsoft.CodeAnalysis.CSharp.Features">\n'
                f"{rules}\n  </Rules>\n</RuleSet>\n")
    return path


def keep_only(dotnet, env, work, originals, bee, prefixes, keep):
    """Narrow a qualifier pass to the qualifiers it is meant to drop.

    IDE0002 drops every qualifier and inferable type argument it can; a pass
    takes only some (`base.` and `UnityEngine.Object.` for H1.3). The original
    files go to WORK and `SourceProof keep-only` rewrites each changed file as
    the original with only the allowed qualifiers removed. It stops if the
    analyzer changed anything other than dropping qualifiers.
    """
    base = os.path.join(work, "original")
    shutil.rmtree(base, ignore_errors=True)
    changed = []
    for path, before in originals.items():
        with open(os.path.join(ROOT, path), "rb") as f:
            if f.read() == before:
                continue
        target = os.path.join(base, path)
        os.makedirs(os.path.dirname(target), exist_ok=True)
        with open(target, "wb") as f:
            f.write(before)
        changed.append(path)
    if not changed:
        return
    rsps = [os.path.join(bee, f) for f in sorted(os.listdir(bee)) if f.endswith(".rsp") and not f.endswith(".mvfrm.rsp")]
    command = [dotnet, PROOF_DLL, "keep-only", "--base", base, "--head", ROOT,
               *[a for r in rsps for a in ("--rsp", r)],
               *[a for p in prefixes for a in ("--allow-prefix", p)],
               *[a for k in keep for a in ("--keep", k)], *changed]
    if subprocess.run(command, cwd=ROOT, env=env).returncode != 0:
        sys.exit("run_format.py: keep-only failed; the files are left as the analyzer wrote them")


def check_vendored_list(dotnet, env, first_party, excluded):
    """first_party_files.py and Roslyn read the same vendored list from .editorconfig."""
    subprocess.run([dotnet, "build", PROOF_PROJECT, "-c", "Release", "-v", "q", "--nologo"],
                   cwd=ROOT, env=env, check=True, capture_output=True)
    candidates = first_party + [path for path, _ in excluded]
    roslyn = set(subprocess.run([dotnet, PROOF_DLL, "generated", "--root", ROOT, *candidates],
                                cwd=ROOT, env=env, capture_output=True, text=True, check=True).stdout.split())
    ours = {path for path, reason in excluded if reason.startswith("vendored")}
    if roslyn != ours:
        sys.exit("run_format.py: first_party_files.py and Roslyn read .editorconfig differently:\n  "
                 + "\n  ".join(sorted(f"{p} (Roslyn: {'vendored' if p in roslyn else 'ours'})" for p in roslyn ^ ours)))


def main():
    argv = sys.argv[1:]
    if "--" not in argv:
        sys.exit("run_format.py: give the dotnet format subcommand and its options after --")
    split = argv.index("--")
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--inputs", help="compile-input snapshot (snapshot_inputs.py); default: the one for this checkout")
    parser.add_argument("--bee", help="Library/Bee/artifacts/<dag> of a live Unity checkout")
    parser.add_argument("--unity-project", help="that Unity checkout's root")
    parser.add_argument("--work", required=True, help="scratch folder outside the repository")
    parser.add_argument("--only", action="append", default=[], help="limit to paths with this prefix")
    parser.add_argument("--allow-prefix", action="append", default=[],
                        help="keep only dropped qualifiers with this text (repeatable), revert the rest")
    parser.add_argument("--keep", action="append", default=[], help="FILE:LINE whose qualifiers stay (repeatable)")
    args = parser.parse_args(argv[:split])
    format_args = argv[split + 1:]

    work = os.path.abspath(args.work)
    if work == ROOT or work.startswith(ROOT + os.sep):
        sys.exit("run_format.py: --work must be outside the repository")
    unity_project = snapshot_inputs.resolve(args.inputs, args.unity_project)
    bee = os.path.abspath(args.bee) if args.bee else os.path.join(unity_project, "Library", "Bee", "artifacts", "200b0aE.dag")

    first_party, excluded = first_party_files.classify(ROOT)
    dotnet = find_dotnet()
    env = dict(os.environ, **DOTNET_ENV)
    check_vendored_list(dotnet, env, first_party, excluded)
    wanted = [p for p in first_party if not args.only or p.startswith(tuple(args.only))]
    wanted_set = set(wanted)

    os.makedirs(work, exist_ok=True)
    ids = diagnostics(format_args)
    ruleset = write_ruleset(work, ids) if ids else None

    projects = []
    rsps = sorted(f for f in os.listdir(bee) if f.endswith(".rsp") and not f.endswith(".mvfrm.rsp"))
    for rsp in rsps:
        assembly = parse_rsp(os.path.join(bee, rsp), unity_project)
        include = [s for s in assembly.sources if s in wanted_set]
        if not include:
            continue
        missing = [s for s in assembly.sources if not os.path.isfile(os.path.join(ROOT, s))]
        if missing:
            sys.exit(f"run_format.py: {rsp} lists files this checkout does not have, "
                     f"so it is from another revision: {missing[:3]}")
        folder = os.path.join(work, assembly.name)
        os.makedirs(folder, exist_ok=True)
        path = os.path.join(folder, assembly.name + ".csproj")
        with open(path, "w", encoding="utf-8") as f:
            f.write(project_xml(assembly, ruleset))
        projects.append((path, include))

    for project, sources in tool_projects():
        include = [s for s in sources if s in wanted_set]
        if include:
            name = os.path.splitext(os.path.basename(project))[0]
            folder = os.path.join(work, "tools", name)
            os.makedirs(folder, exist_ok=True)
            path = os.path.join(folder, os.path.basename(project))
            with open(path, "w", encoding="utf-8") as f:
                f.write(tool_project_xml(project, sources, ruleset))
            projects.append((path, include))

    covered = {s for _, include in projects for s in include}
    orphans = sorted(wanted_set - covered)
    if orphans:
        sys.exit("run_format.py: first-party files in no project (is the Bee folder current?):\n  "
                 + "\n  ".join(orphans))

    originals = {}
    for path in wanted:
        with open(os.path.join(ROOT, path), "rb") as f:
            originals[path] = f.read()

    failed = False
    for project, include in projects:
        print(f"{os.path.basename(project)}: {len(include)} files", flush=True)
        subprocess.run([dotnet, "restore", project, "-v", "q", "--nologo"], cwd=ROOT, env=env, check=True)
        command = [dotnet, "format", *format_args, project, "--no-restore", "--include", *include]
        if subprocess.run(command, cwd=ROOT, env=env).returncode != 0:
            failed = True

    if args.allow_prefix:
        keep_only(dotnet, env, work, originals, bee, args.allow_prefix, args.keep)
    elif args.keep:
        sys.exit("run_format.py: --keep needs --allow-prefix")

    changed = 0
    for path, before in originals.items():
        full = os.path.join(ROOT, path)
        with open(full, "rb") as f:
            after = f.read()
        if after != before and format_args[:1] == ["whitespace"]:
            kept = keep_line_structure(before, after)
            if kept != after:
                print(f"{path}: kept the original line breaks and line terminators")
                with open(full, "wb") as f:
                    f.write(kept)
                after = kept
        changed += after != before
    # dotnet format skips diagnostics below --severity without a message, so
    # an empty pass is reported instead of looking like success.
    print(f"{changed} of {len(originals)} files changed.")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
