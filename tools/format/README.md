# Formatter passes

Tools for the Phase H mechanical rewrites (`docs/plans/phase-h.md`, H1): run
one `dotnet format` pass over the first-party C# and prove it changed only
what it was allowed to. Each pass lands as its own commit, recorded in
`.git-blame-ignore-revs` by a follow-up commit.

| File | What it does |
|---|---|
| `first_party_files.py` | Lists the tracked C# the passes may touch. `--excluded` lists the rest with the reason: vendored code, as marked in `/.editorconfig`, and generated files. |
| `run_format.py` | Builds a temporary SDK project per Unity assembly from the Bee compiler response files and runs `dotnet format` on it with `--include` set to the first-party files. |
| `SourceProof/` | `tokens`: compares two checkouts token by token. `il`: compares two builds of an assembly. `generated`, `symbols`: helpers for the scripts. `self-test`: runs both proofs on cases they must accept or reject (CI runs it). |
| `compare_il.py` | Compiles two revisions with the exact `csc` command and response files Unity used and runs `SourceProof il` on each assembly. |

The formatter settings live in `/.editorconfig`. Its sections with
`generated_code = true` are the list of vendored C#: Roslyn analyzers, code
fixes and `dotnet format` skip those files, and `first_party_files.py` reads
the same sections (`run_format.py` checks that Roslyn agrees with it). Why the
passes work this way:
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
`style --diagnostics IDE0003 --severity info` for the `this.` pass and
`style --diagnostics IDE0002 --severity hidden` for name simplification.
`--severity` is the lowest severity that gets fixed: IDE0003 is a suggestion
through `.editorconfig`, IDE0002 defaults to hidden and does nothing at
`info`. The script prints how many files a pass changed.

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
    --base /tmp/format-base --head . --files-from /tmp/changed.txt \
    $(for f in ~/rise-and-swine-int/Library/Bee/artifacts/200b0aE.dag/*.rsp; do
        case $f in *.mvfrm.rsp) ;; *) echo --rsp "$f";; esac; done)
python3 -I tools/format/compare_il.py --unity-project ~/rise-and-swine-int \
    --player-dag 200000P --base <base> --head <pass> --work /tmp/format-il
```

For the `this.` pass, add `--allow-this-qualifier` to `tokens`: it then also
accepts a head that drops `this.` in front of a member access, and nothing
else.

`tokens` parses each file with the defines of the response file that compiles
it, the defines the formatter used (`--define` for files in none). It checks
that the BOM, the line terminators and the non-whitespace text of every line
are unchanged, that the token stream of the active code is unchanged, that
code in inactive `#if` branches is unchanged byte for byte, and that
directives, comments and documentation comments are unchanged except for
whitespace at the start and end of each line.

`compare_il.py` exports both revisions to the same folder in turn and
compares declarations, attributes, constants, marshalling and P/Invoke
metadata and method bodies with Mono.Cecil, without the module ID or debug
information. Every type and member is named with the assembly it comes from.
The folder must be the same: Unity's MonoScript source generator compiles the
absolute source paths into each assembly. The release players use IL2CPP, and
Unity writes no compiler inputs for a player until one is built, so
`--player-dag 200000P` takes the macOS player's define set from that DAG and
edits it into `macos-il2cpp` and `ios-il2cpp` configurations, built from the
Editor's inputs for the assemblies a player includes. The script first prints
every symbol the sources test with `#if` and whether each configuration
defines it; check that table when the code starts testing a new symbol.

`SourceProof self-test` builds small before/after cases with Roslyn and
shows that each proof accepts what a whitespace pass may do and catches, among
others, whitespace inside strings, directives, documentation comments and
inactive branches, a call moved to an identically named type in another
assembly, and changed marshalling.
