# Formatter passes

Tools for the Phase H mechanical rewrites (`docs/plans/phase-h.md`, H1): run
one `dotnet format` pass over the first-party C# and prove it changed only
what it was allowed to. Each pass lands as its own commit, recorded in
`.git-blame-ignore-revs` by a follow-up commit.

| File | What it does |
|---|---|
| `first_party_files.py` | Lists the tracked C# the passes may touch. `--excluded` lists the rest with the reason (vendored folders, e2dTerrain, `Assembly-CSharp-firstpass`, `Pathfinding.JsonFx`, generated). |
| `run_format.py` | Builds a temporary SDK project per Unity assembly from the Bee compiler response files and runs `dotnet format` on it with `--include` set to the first-party files. |
| `SourceProof/` | `tokens`: compares two checkouts token by token. `il`: compares two builds of an assembly. |
| `compare_il.py` | Compiles two revisions with the exact `csc` command and response files Unity used and runs `SourceProof il` on each assembly. |

The formatter settings live in `/.editorconfig`. Why the passes work this way:
`.agents/notes/implemented/process/2026-12-01-formatter-passes.md`.

## Inputs

`dotnet format` needs projects, and Unity's generated `.csproj` files are not
in Git. Both scripts read the compiler inputs of a Unity checkout that has
compiled the same revision, normally the integration worktree, without
changing it: `Library/Bee/artifacts/200b0aE.dag/*.rsp` (the Editor) and
`Library/Bee/200b0aE.dag.json` (the `csc` command line). A response file that
lists files this checkout does not have is from another revision; recompile
there first. The Unity Editor is not opened.

## Running a pass

```sh
python3 -I tools/format/run_format.py \
    --bee ~/rise-and-swine-int/Library/Bee/artifacts/200b0aE.dag \
    --unity-project ~/rise-and-swine-int --work /tmp/format-projects -- whitespace
```

Arguments after `--` go to `dotnet format`, for example
`style --diagnostics IDE0003 --severity info` for the `this.` pass.

The whitespace pass keeps every line where it is. The Roslyn formatter has no
option to leave a brace on the line of a `try` or `catch`, and it writes LF
where it rewrites a line break; after it runs, `run_format.py` puts the
original line breaks and line terminators back and re-indents the lines it
would have moved with tabs.

## Proving a pass

Commit the pass, then:

```sh
mkdir /tmp/format-base && git archive <base> | tar -x -C /tmp/format-base
dotnet build tools/format/SourceProof/SourceProof.csproj -c Release
git diff --name-only <base> <pass> -- '*.cs' > /tmp/changed.txt
dotnet tools/format/SourceProof/bin/Release/net8.0/SourceProof.dll tokens \
    --base /tmp/format-base --head . --files-from /tmp/changed.txt [--define 'A;B']
python3 -I tools/format/compare_il.py --unity-project ~/rise-and-swine-int \
    --defines-from 200000P --base <base> --head <pass> --work /tmp/format-il
```

`tokens` checks that the BOM, the line terminators, the non-whitespace text
of every line and the Roslyn token stream are unchanged, including comments,
directives and code in inactive `#if` branches. With `--define` set to the
symbols the formatter ran with (the `-define:` lines of the response file),
it also reports whether any inactive branch changed at all.

`compare_il.py` exports both revisions to the same folder in turn and
compares declarations, attributes, constants and method bodies with
Mono.Cecil, without the module ID or debug information. The folder must be the
same: Unity's MonoScript source generator compiles the absolute source paths
into each assembly. `--defines-from 200000P` builds the Editor's inputs again
with the macOS player's defines, because the player DAG is only as current as
the last player build.
