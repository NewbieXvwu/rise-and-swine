# Formatter passes

Tools for the Phase H mechanical rewrites (`docs/plans/phase-h.md`, H1 and
H2): run one pass over the first-party C# and prove it changed only what it
was allowed to. Each pass lands as its own commit, recorded in
`.git-blame-ignore-revs` by a follow-up commit.

| File | What it does |
|---|---|
| `first_party_files.py` | Lists the tracked C# the passes may touch. `--excluded` lists the rest with the reason: vendored code, as marked in `/.editorconfig`, and generated files. |
| `run_format.py` | Builds a temporary SDK project per Unity assembly from the Bee compiler response files and runs `dotnet format` on it with `--include` set to the first-party files. |
| `SourceProof/` | `tokens`: compares two checkouts token by token. `il`: compares two builds of an assembly (`--split-names`: a build of the H4d assembly split, one assembly against its parts, see `IlSplit.cs`; `--member-moves`: a slice that moves members into helper types, see "Moving members into helpers"). `generated`, `symbols`: helpers for the scripts. `self-test`: runs both proofs on cases they must accept or reject (CI runs it). |
| `DelegateRewrite/` | The H1.4 rewrite: `x = (T)Delegate.Combine(x, h);` → `x += h;` (Remove: `-=`) where the semantic model shows the IL is the same; lists every site it leaves and why. `--self-test` (CI runs it). |
| `ModernizeSyntax/` | H3's IL-neutral syntax step: rewrites the old forms `tools/namecheck` counts in `style-syntax/` (block getters, anonymous methods, `string.Format` with a literal format) to their modern spelling, only where the IL stays the same; lists every site it leaves and why. `--self-test` (CI runs it). See "Modernizing syntax". |
| `SameTypeQualifiers/` | H5 step 1a: drops a type's own name in front of its members and nested types (`BasePart.Direction` inside `BasePart`) where the shortened name binds to the same symbol in every configuration; lists every site it leaves and why, and the open PRs the pass would conflict with. `--self-test` (CI runs it). See "Same-type qualifiers (H5)". |
| `RenameLocals/` | H2: renames local variables from a mapping file with the semantic model, refusing anything unsafe; `list` writes a mapping to start from. `--self-test` (CI runs it). See "Renaming locals (H2)". |
| `SourceProof paths` | H4: compares what one method does on every path in two builds, for control-flow rewrites whose IL differs. Evidence for the reviewer, not a proof. See "Control-flow rewrites (H4)". |
| `RenameMembers/` | H3/H4: renames properties, fields, methods and events from a mapping file across every assembly Unity compiles, by the symbol each identifier binds to, refusing anything unsafe and any name the data stores (through `tools/namecheck`); inserts `[FormerlySerializedAs]`/`[LevelDataName]` when asked; `list` writes a mapping to start from; `strip-formerly-serialized-as` deletes every `[FormerlySerializedAs]` once `NameCheck --former-names` finds no old key and lists the same attributes, one by one by file, line and name (H3c; `--skip-data-check` is a dry run that cannot be combined with `--write`). `--self-test` (CI runs it). See "Renaming members". |
| `renames/` | The H2 local and H3/H4 member mapping files, one per slice, kept as the input of each rename commit. |
| `NamespacePass/` | H3 step 3: moves every first-party file to its folder and namespace from `namespaces/layout.json`, adds the usings, aliases and qualifications that keep every name bound as before, and proves it (bindings in every configuration, a text proof per file); `audit` lists every site where a namespace or a move can reach data. `--self-test` (CI runs it). See "Folders and namespaces". |
| `namespaces/` | The layout of the namespace pass: the folder and namespace of every first-party file. |
| `namespace_pass.py` | The real namespace pass as one command: the moves, the rewrite with everything that depends on the old paths and names, the blame entry, and every check. See "Folders and namespaces". |
| `assembly_split.py` | H4d step S, the assembly split, as one command: the two asmdefs, `link.xml`, every C# literal and Editor eval string that names `Assembly-CSharp`, every asset's `m_EditorClassIdentifier`, the hand-decided follow-ups, the blame entry, the IL proof's allowlist and every check that runs before Unity has compiled the split. See "The assembly split (H4d)". |
| `snapshot_inputs.py` | Makes, finds and prunes compile-input snapshots, so the tools never need the integration worktree. See "Inputs". |
| `compare_il.py` | Compiles two revisions with the exact `csc` command and response files Unity used and runs `SourceProof il` on each assembly (`--namespace-map` for the namespace pass; `--added PATH=ASSEMBLY` for a C# file the head adds, which the DAG cannot compile yet; `--split FROM=TO,...` with `--base-inputs`, `--head-inputs` and `--strings` for the H4d assembly split, `--synthesize-split PLAN` for its dry run; `--drop-attribute TYPE` leaves one attribute type out of both builds, for H3c; `--member-moves PLAN` for a slice that moves members of one type into helper types it holds, H5 3c; `--player-define-sets` also builds the macOS player with each define set a build script adds, such as the replay player's `RS_PLAYER_REPLAY`). |

The formatter settings live in `/.editorconfig`. Its sections with
`generated_code = true` are the list of vendored C#: Roslyn analyzers, code
fixes and `dotnet format` skip those files, and `first_party_files.py` reads
the same sections (`run_format.py` checks that Roslyn agrees with it). Why the
passes work this way:
`.agents/notes/implemented/process/2026-12-01-formatter-passes.md`.

## Inputs: compile-input snapshots

Every tool here needs Unity's compiler inputs for the revision it works on:
the Bee response files of the Editor DAG (`Library/Bee/artifacts/200b0aE.dag/*.rsp`:
sources, references, defines, language version), the `csc` command lines
(`Library/Bee/200b0aE.dag.json`), the player define set, and the reference
assemblies, analyzers and source generators those name. Unity's generated
`.csproj` files are not in Git, and the Unity Editor is never opened.

They come from a **compile-input snapshot**: a copy of those files made from
the integration worktree while its Editor has compiled a given revision, kept
in `~/rs-logs/compile-inputs/<key>/` (or `$RS_COMPILE_INPUTS`), where the key
is a hash of the Git trees of `Assets`, `Packages` and `ProjectSettings`. The
maintainer makes one for each `main` the agents start from:

```sh
python3 -I tools/format/snapshot_inputs.py refresh --unity-project "$PWD" --rev origin/main
python3 -I tools/format/snapshot_inputs.py list
python3 -I tools/format/snapshot_inputs.py prune --keep 5             # ~70 MB each
```

`refresh` is the one command for a stale snapshot: check the revision out in
**your own** worktree (never `~/rise-and-swine-int`), then run it; it checks
that the worktree is clean at the revision, runs that project's Unity in
batchmode (`-quit`, no window, the Hub install from `ProjectVersion.txt`, or
`$UNITY_EDITOR`/`--unity`), and then makes the snapshot. It never checks out
and never opens a window. `create` is the lower-level step and refuses unless
the worktree is at that revision's trees with no local changes there and its
Editor DAG compiles exactly the revision's tracked C# files under `Assets`.
`compare_il.py` reports a snapshot that no longer compiles the compared
revision's tracked files as `snapshot stale` and prints the `refresh` command
to run. Sources are not in a snapshot: they come from your checkout.

You never need the integration worktree. Every tool takes `--inputs SNAPSHOT`
and, without it, uses the snapshot of the first commit on your branch's
first-parent history (or of the revisions `compare_il.py` compares) that has
one: a branch off `main` finds `main`'s. `python3 -I tools/format/snapshot_inputs.py find`
prints which. Only if there is none do the tools fall back to the live
integration worktree (`--unity-project`), with the same check: a response file
that lists files your checkout does not have, or a tracked file no response
file compiles, stops the tool. If that happens, ask for a snapshot of your
base revision.

## Running a pass

```sh
RUN="python3 -I tools/format/run_format.py --work /tmp/format-projects"
$RUN -- whitespace                                              # H1.1
$RUN -- style --diagnostics IDE0003 --severity info             # H1.2, `this.`
$RUN --allow-prefix base. --allow-prefix UnityEngine.Object. \
    --keep Assets/Scripts/Assembly-CSharp/ConstructionUI.cs:1133 \
    -- style --diagnostics IDE0002 --severity info              # H1.3
dotnet build tools/format/DelegateRewrite/DelegateRewrite.csproj -c Release
python3 -I tools/format/first_party_files.py > /tmp/first-party.txt
SNAPSHOT=$(python3 -I tools/format/snapshot_inputs.py find)
dotnet tools/format/DelegateRewrite/bin/Release/net8.0/DelegateRewrite.dll \
    --root . --unity-project $SNAPSHOT --files-from /tmp/first-party.txt --write \
    $(for f in $SNAPSHOT/Library/Bee/artifacts/200b0aE.dag/*.rsp; do echo --rsp "$f"; done)   # H1.4
```

`DelegateRewrite` builds one compilation per response file and rewrites a
site only when both forms compile to the same IL: the statement assigns the
result to the same local or field it combines, the cast is to that variable's
type, the handler has that type, and a field is static, on `this` or on a
local. It leaves field-like events (`+=` calls the add accessor), properties,
fields on parameters (`+=` loads them with `dup`), array elements and saved
delegates, and prints every site with its verdict.

Arguments after `--` go to `dotnet format`. `--severity` is the lowest
severity that gets fixed, and `dotnet format` skips a diagnostic below it
without a message. The generated projects get a rule set that reports the
pass's `--diagnostics` as info, so `--severity info` works for IDE0002, which
is hidden by default, on .NET 8 and 10 (.NET 8 rejects `--severity hidden`).
The script prints how many files a pass changed.

IDE0002 drops every qualifier it can: `base.`, `UnityEngine.Object.`, type
names in front of static members, namespaces, and inferable type arguments.
`--allow-prefix` keeps only the drops of those exact qualifiers and puts the
rest back (`SourceProof keep-only`, which stops if the analyzer changed
anything else); `--keep FILE:LINE` keeps every qualifier on a line of the
original file.

The whitespace pass keeps every line where it is. The Roslyn formatter has no
option to leave a brace on the line of a `try` or `catch`, and it writes LF
where it rewrites a line break; after it runs, `run_format.py` puts the
original line breaks and line terminators back and re-indents the lines it
would have moved with tabs.

## Proving a pass

Commit the pass, then compare it with its parent `<base>`:

```sh
mkdir /tmp/format-base && git archive <base> | tar -x -C /tmp/format-base
dotnet build tools/format/SourceProof/SourceProof.csproj -c Release
git diff --name-only <base> <pass> -- '*.cs' > /tmp/changed.txt
TOKENS="dotnet tools/format/SourceProof/bin/Release/net8.0/SourceProof.dll tokens --base /tmp/format-base --head . --files-from /tmp/changed.txt"
$TOKENS                                                          # H1.1
$TOKENS --allow-prefix this.                                     # H1.2
$TOKENS --allow-prefix base. --allow-prefix UnityEngine.Object.  # H1.3
$TOKENS --allow-delegate-assignment                              # H1.4
python3 -I tools/format/compare_il.py --player-dag 200000P --base <base> --head <pass> --work /tmp/format-il
```

Each pass is accepted only with its own `tokens` line: the whitespace check
rejects any dropped qualifier, and the qualifier checks reject any qualifier
other than the ones listed. `--allow-prefix` drops only the tokens of the
qualifier; comments between them must stay. The IL comparison is the same for
every pass, and is what shows that a dropped qualifier did not change binding
or dispatch (`base.M()` on a virtual method is a non-virtual call).
`--allow-delegate-assignment` accepts exactly `x = (T)Delegate.Combine(x, h);`
written as `x += h;` (Remove: `-=`): the same text on both sides of the old
form, the same handler, and nothing but whitespace among the replaced tokens.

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
An attribute's named arguments are compared in the order of its blob, fields
and properties interleaved as written: the runtime sets them in that order,
and a property setter may read a field another argument sets. A blob that
does not read as expected is dumped as bytes, which can only add a
difference.
The folder must be the same: Unity's MonoScript source generator compiles the
absolute source paths into each assembly. The release players use IL2CPP, and
Unity writes no compiler inputs for a player until one is built, so
`--player-dag 200000P` takes the macOS player's define set from that DAG and
edits it into `macos-il2cpp` and `ios-il2cpp` configurations, built from the
Editor's inputs for the assemblies a player includes. The script first prints
every symbol the sources test with `#if` and whether each configuration
defines it; check that table when the code starts testing a new symbol.

`--generated-names` handles the compiler's numbering of generated names:
deleting a private method that has no generated code, or adding a field
(H4a's constants), moves the method ordinal of every later iterator, lambda,
lambda cache and closure (`<M>d__5` becomes `<M>d__4`, `<>9__5_0` and
`<M>b__5_0` become `4_0`, `<>c__DisplayClass5_0` becomes `4_0`). The flag
pairs the base's and head's generated types and methods by owner, kind, stable
lambda/local-function ordinal and, when several share that key, signature and
body fingerprint (a signature's generated type names without their ordinal,
since a local function takes its closure struct by reference), pairs a
lambda's static delegate cache with the lambda, then
writes the paired member's canonical name at every type, method and field
reference. Roslyn lists a type's generated nested types by name, so an ordinal
that gains a digit reorders them; the dump lists them in canonical order. It
never rewrites text, so a string literal is still compared; `<M>b__0` and
`<M>b__1` keep separate names; an ambiguous or unpaired pair fails instead of
being merged, and a cache on one side only keeps its own name. The removed
method and its own generated types are still differences, and a changed body
in a lambda, closure or state machine still shows (the self-test shifts every
kind with a constant and changes each one).

`SourceProof self-test` builds small before/after cases with Roslyn and
shows that each proof accepts what a whitespace pass may do and catches, among
others, whitespace inside strings, directives, documentation comments and
inactive branches, a call moved to an identically named type in another
assembly, and changed marshalling.

## Renaming locals (H2)

H2 renames decompiler locals (`num`, `flag`, `gameObject2`, …) one subsystem
slice at a time (`docs/plans/phase-h.md`, H2 row). A slice is one PR, at most
about 1,500 changed lines, and only renames locals: parameters, fields,
members and labels come later. Start the branch from a `main` that has a
compile-input snapshot (`snapshot_inputs.py find` prints it); the integration
worktree is not needed.

### 1. Write the mapping

```sh
dotnet build tools/format/RenameLocals/RenameLocals.csproj -c Release
RL="dotnet tools/format/RenameLocals/bin/Release/net8.0/RenameLocals.dll"
$RL list --root . \
    Assets/Scripts/Assembly-CSharp/AudioManager.cs ... > /tmp/locals.json
```

`list` prints every local of the files in the mapping format, with `"new"`
empty. Copy the ones worth renaming into `tools/format/renames/<slice>.json`,
fill in `"new"` and delete the rest:

```json
[
  { "file": "Assets/Scripts/Assembly-CSharp/AudioManager.cs",
    "member": "AudioManager.SpawnOneShotEffect(AudioSource[],Vector3)",
    "old": "num", "new": "index", "line": 62 }
]
```

- `member` is the member the local is declared in, written the way `list`
  writes it: `Type.Method(parameter types as written)`, `Type..ctor(...)`,
  `Type.Property.get`, `Type.field` for an initializer; nested types and the
  namespace are part of it. Locals in lambdas and local functions belong to
  the member around them.
- `old` is the local's name as `list` prints it. A decompiler local written
  with a verbatim `@`, such as `@int` or `@string`, is named without it:
  `"old": "int"`. A mapping that writes `"@int"` is refused; the new name is a
  plain camelCase identifier, so it never needs an `@`.
- `line` is the line of the declaration. Keep it from `list`: it is required
  when the member has two locals with the same old name (in separate blocks)
  and harmless otherwise.
- Names are camelCase and say what the value is (`index`, `nearestDistance`,
  `musicSource`), not its type when a better word exists. Don't reuse the
  name of a field, property or method of the class (the tool refuses names
  that shadow).

### 2. Apply it

```sh
$RL apply --root . --mapping tools/format/renames/<slice>.json          # check
$RL apply --root . --mapping tools/format/renames/<slice>.json --write  # edit
```

`apply` writes nothing unless every rename passes. It renames only identifier
tokens bound to the local, never comments, strings or inactive `#if` code, and
refuses, with the reason:

- a new name that is a keyword, not camelCase, or already visible where the
  local is declared or used (another local, a parameter, a field, property,
  method or type): it would collide or shadow;
- a local whose spelling is observable: `new { local }` (an inferred
  anonymous-type member), `(local, …)` (an inferred tuple element name),
  `nameof(local)`, or an argument captured by `[CallerArgumentExpression]`;
- a member where the old or new name appears in an inactive `#if` branch
  (rename those by hand with the branch active, in a separate commit);
- any result that does not compile, or in which any identifier of the file
  binds to a different symbol than before.

Fix the mapping (another name, or drop the entry) and run it again.

### 3. Commit, prove, record

Three commits, as in H1: the mapping file (and nothing else), the tool output
(`--write`, nothing else), then the output commit's hash in
`.git-blame-ignore-revs`. Prove the output commit against its parent:

```sh
$TOKENS --allow-local-renames tools/format/renames/<slice>.json
python3 -I tools/format/compare_il.py --player-dag 200000P --local-names \
    --base <parent> --head <output> --work /tmp/format-il
```

The token proof accepts an identifier changing only from a mapped old name to
its new name, inside the mapped member; comments, strings, everything else
must be identical. The IL must be identical in all 18 assemblies. Local names
are not in the IL at all, with one exception that `--local-names` handles:
the compiler names fields after locals it hoists into an iterator or async
state machine (`<num>5__2`) and after locals a lambda captures (a display
class field `num`). `--local-names` compares those fields by position instead
of name, and only those; everything about them (order, types, every use) must
still match.

### What the reviewer checks

- The mapping is the only hand-written input, and every name in it reads
  well in its code: right meaning, camelCase, no type names where a role word
  exists, consistent within the file.
- The output commit is exactly what `apply --write` produces from the mapping
  (rerun it on the parent and compare), and the PR body shows `apply` with no
  refusals, the token proof and the IL comparison.
- Nothing outside locals changed: no parameters, fields or members.

## Modernizing syntax (H3)

H3's "IL-neutral syntax modernisation" step replaces three old forms, which
`tools/namecheck` counts in its own baseline directory, `style-syntax/`
(`tools/namecheck/README.md`, "Old syntax forms"):

| Category | Old | New |
|---|---|---|
| `block-getter` | `get { return m_x; }` | `get => m_x;`, or `int X => m_x;` for a getter-only property or indexer |
| `anonymous-delegate` | `delegate (int x) { ... }`, `delegate { ... }` | `(int x) => { ... }`, `() => { ... }` |
| `string-format` | `string.Format("{0} of {1}", a, b)` | `$"{a} of {b}"` |

```sh
dotnet build tools/format/ModernizeSyntax/ModernizeSyntax.csproj -c Release
MS="dotnet tools/format/ModernizeSyntax/bin/Release/net8.0/ModernizeSyntax.dll"
$MS --root . --files-from /tmp/batch.txt            # list the sites
$MS --root . --files-from /tmp/batch.txt --write    # rewrite them
```

`--forms` limits a run to some of the three. The tool rewrites only the
cases that compiled to identical IL in every assembly and configuration, and
lists every other site with the reason. The reasons, measured with
`compare_il.py` on every first-party file on 2026-12-09, are in
`.agents/notes/implemented/process/2026-12-09-syntax-modernization-ratchet.md`:

- a `string.Format` whose arguments are all strings (with no alignment or
  format) is left: an interpolated string of strings compiles to
  `string.Concat`;
- an anonymous method that creates another anonymous function is left: as a
  lambda, the compiler caches the delegates it creates in a field of the
  closure class;
- a placeholder an interpolation would write differently (`{0, 4}`),
  arguments out of order or used twice, an argument with quotes or braces, a
  comment inside the site, and a getter's expression over several lines are
  left too.

Before writing, the tool compiles each changed assembly, and checks that
every lambda converts to the same delegate type and every call that takes a
rewritten site binds to the same overload. A batch is three commits, as in
H2: the tool output (nothing else), the regenerated `style-syntax/` baseline,
and the output commit's hash in `.git-blame-ignore-revs`. Its proof is
`compare_il.py` without any option: 0 different.

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P \
    --base <parent> --head <output> --work /tmp/format-il
```

Rerunning `--write` on the parent must give the output commit byte for byte.

## Same-type qualifiers (H5)

Decompiled code names a type's own members and nested types through the
type: `BasePart.Direction` inside `BasePart`,
`EventManager.EventTypeManager<T>.handler` inside `EventManager`
(`docs/plans/phase-h5.md`, step 1a). `SameTypeQualifiers` drops such a
qualifier when it binds to the type containing the site or to a type
enclosing it, and only where the rewrite is checked in every configuration
that compiles the site: the Editor, the macOS and iOS IL2CPP players, and the
macOS player with each define set of `tools/namecheck/expected/player-defines.txt`
(`RS_PLAYER_REPLAY`, `DEVELOPMENT_BUILD` with `RS_CAPTURE`). Other
platforms' symbols (`UNITY_ANDROID`, `UNITY_WEBGL`, `UNITY_STANDALONE_WIN`,
`UNITY_STANDALONE_LINUX`) are defined in none of these, so a name that only
one of their `#if` branches would capture is not checked; when the pass was
written no first-party site had such a branch around it. In each, the
rewritten assemblies must compile, each file must parse to the same tree with
the qualifiers gone, and each shortened name and the expression around it
must bind to the same symbols as before. That leaves, and lists:

- a name a local, parameter, member of a nested or base scope, nested type or
  type parameter would capture (`int S = 2; return C.S + S;`);
- a site whose binding or compilation differs in any configuration;
- a site in an attribute or in `nameof`, a qualifier over several lines or
  with a comment or directive in it, and third-party code
  (`Assets/Scripts/Assembly-CSharp/`, refused).

`G<int>.X` inside `G<T>` is another type and not a site; code no
configuration compiles is not touched. Inside a longer qualifier that goes
(`A.B.` in `A.B.X` inside `B`), the shorter one goes with it; if the longer one
must stay, the shorter one is tried alone. IDE0002 is not used: it also drops
other qualifiers and type arguments.

The pass is one repository-wide commit, run on a fresh `origin/main` when few
open PRs touch the files it changes (`--open-prs` lists them):

```sh
W=/private/tmp/rs-qualifiers; mkdir -p $W
dotnet build tools/format/SameTypeQualifiers/SameTypeQualifiers.csproj -c Release
python3 -I tools/format/first_party_files.py | grep '^Assets/' > $W/files.txt
STQ="dotnet tools/format/SameTypeQualifiers/bin/Release/net8.0/SameTypeQualifiers.dll \
    --root . --player-dag 200000P --files-from $W/files.txt"
$STQ --open-prs                                                 # dry run: every site, the open PRs
$STQ --prefixes $W/prefixes.txt --proof-rsps $W/rsps --write    # the pass
```

Commit the output alone, then prove it against its parent:

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P --player-define-sets \
    --base <parent> --head <output> --work $W/il                 # must end "0 different."
mkdir $W/base && git archive <parent> | tar -x -C $W/base
for c in $W/rsps/*/; do
  dotnet tools/format/SourceProof/bin/Release/net8.0/SourceProof.dll tokens --base $W/base --head . \
      $(for r in $c*.rsp; do echo --rsp $r; done) --files-from ${c}files.txt \
      $(sed 's/^/--allow-prefix /' $W/prefixes.txt)
done
```

`--proof-rsps` writes, for each configuration, a response file per assembly
with that configuration's defines and the changed files it compiles. A site
only a player compiles is inactive code for the Editor, where the token proof
compares it byte for byte and reports it; so the token proof passes when each
configuration reports nothing but changed inactive regions, and every region
one configuration reports is active, and not reported, in another. Rerunning
`--write` on the parent must give the output commit byte for byte. Then the
blame-ignore commit.

Dry run on `origin/main` at `dd653b58` (2026-12-10): 3,341 qualifiers dropped
in 173 files (15 shorter ones inside longer ones go with them), 16 left, all
in `CakeRaceMode`, where a local `cakeRaceInfo` captures the static
`CakeRaceMode.cakeRaceInfo`; `compare_il.py` with every configuration above:
44 assemblies compared, 0 different. The token proof reported only inactive
regions, in 2 files for the Editor and in up to 12 for a player, each active
and unreported in another configuration.

## Renaming members (H3, H4)

A member rename changes a field, property, method or event and every use of
it, in every assembly that can see it: Assembly-CSharp's members are used by
Assembly-CSharp-Editor and the test assemblies too. H3 renames the private and
internal members of one subsystem slice at a time (`docs/plans/phase-h.md`, H3
row; one PR of at most about 1,500 changed lines); public and protected
members are renamed with their callers in reviewed PRs (`--allow-public`, as
in the H4 WPF cache migration). Many member names are data (the seven lists
under "Names are data" in `AGENTS.md`); the tool refuses those, so a slice
needs no knowledge of the data, but read the list before choosing names.

### 1. Write the mapping

```sh
dotnet build tools/format/RenameMembers/RenameMembers.csproj -c Release
RM="dotnet tools/format/RenameMembers/bin/Release/net8.0/RenameMembers.dll"
$RM list --root . Assets/Scripts/Assembly-CSharp/AudioManager.cs ... > /tmp/members.json
```

`list` prints the private and internal members declared in the files in the
mapping format, with `"new"` empty. Copy the ones worth renaming into
`tools/format/renames/<slice>.json`, fill in `"new"` and drop the rest:

```json
[
  { "assembly": "Assembly-CSharp", "member": "M:AudioManager.HandleKeyListenerkeyPressed(UnityEngine.KeyCode)", "new": "HandleKeyPressed" },
  { "assembly": "Assembly-CSharp", "member": "F:MusicManager.commonAudio", "new": "m_commonAudio", "formerlySerializedAs": true }
]
```

- `member` is the member's documentation comment ID, as `list` prints it:
  `F:` a field, `P:` a property, `E:` an event, `M:` a method with its
  parameter types (`M:Type.Method(System.Int32,UnityEngine.AudioClip@)`, `@`
  for `ref`/`out`, nested types and namespaces joined with `.`). The ID names
  one overload; the others keep their name. `assembly` declares the member.
- `"formerlySerializedAs": true` is required for a field Unity serializes (a
  public or `[SerializeField]` field of a MonoBehaviour, ScriptableObject or
  `[Serializable]` type), and refused for any other: the tool puts
  `[FormerlySerializedAs("old")]` on its own line above the declaration and
  adds `using UnityEngine.Serialization;` if the file lacks it.
  `"levelDataName": true` is required when level data names the member (see
  the `[LevelDataName]` note), and refused when none does: the tool adds
  `[LevelDataName("old")]` the same way. `list` sets both where they are
  needed; leave them as `list` prints them.
- An entry with a `"note"` is one the tool will refuse whatever the new name
  (a Unity message such as `Update`, a member data looks up, a member another
  string names ...); drop it. The note is ignored when the mapping is read.
- Names follow `AGENTS.md`: methods, properties and events PascalCase; fields
  `m_camelCase` in a class that already uses `m_`, otherwise camelCase. Say
  what the member does or holds. Don't reuse a name of the type, its base
  types or its derived types, or one that a local or parameter where the
  member is used already has (refused as a collision).

### 2. Apply it

```sh
$RM apply --root . --mapping tools/format/renames/<slice>.json          # check
$RM apply --root . --mapping tools/format/renames/<slice>.json --write  # edit
```

Every Editor response file of the snapshot is a project, and a reference to
another response file's assembly becomes a reference to that project, so
the semantic model is Unity's for every file. `apply` renames the
declaration and every identifier and cref bound to the member, never
comments, strings or other symbols with the same name, inserts the requested
attribute lines, and drops a `new` modifier that hides nothing after the
rename (CS0109). Before anything else it runs `tools/namecheck`, which must
pass, to learn every member name the data looks up; after renaming it runs
namecheck again on the renamed sources and refuses anything namecheck
reports that it did not before. It writes nothing unless every rename passes,
and refuses, with the reason:

- a public or protected member without `--allow-public`; an enum member (its
  name is `ToString()`, `Enum.Parse` and save-key text); a compiler-declared,
  `extern` or partial member, or anything but an ordinary method;
- a member that is virtual, abstract, an override or an interface
  implementation (also through a derived type, generic or not, in any
  assembly), or not declared in source of
  that assembly; a method Unity calls by name on a MonoBehaviour,
  ScriptableObject or Editor (`Awake`, `Update`, `OnTriggerEnter`, ...), or a
  rename to such a name;
- a field Unity serializes without `formerlySerializedAs` (and the attribute
  for a field it does not serialize, or on a declaration of several fields); a
  property whose backing field is serialized (`[field: SerializeField]`); a
  member of a type a serializer call in any assembly writes by name
  (`JsonUtility`, `XmlSerializer`, `JsonConvert`, ...: the types it is given,
  the types derived from an object's static type, every type argument given
  for a type parameter it is given (a generic factory such as
  `For<Report>()`), their base classes and their members' types) or with a
  serializer's attribute;
- a name namecheck finds the data looking up on the member's type, a base type
  or a derived type: level data (unless `levelDataName`), prefab, scene and
  asset YAML (unless `formerlySerializedAs` on a field: `MethodCaller` and
  `PullButton` targets and animation event receivers are methods and have no
  such attribute), animation curves and events (they bind by the current
  name; no attribute helps), string names and save keys; and a new name the
  data looks up there, because data would then find the member;
- the old name as any compile-time constant string in any assembly (a
  literal, `"O" + "ld"`, a constant interpolated string, `nameof`: reflection,
  `Invoke`, `SendMessage` and tests reach members that way, also through
  helpers), or the new name given to a call that finds members by name or to
  an attribute; when that call's `BindingFlags` may hold `IgnoreCase` (a
  constant with it, or flags that are not a constant), its name is compared
  ignoring case;
- a member a reflection call can reach by a name that is not a constant
  (`GetField(name)`, `GetMethods()`, `SendMessage(name)`, `Invoke(name)`,
  `FindProperty(path)` ...): `typeof(X)` reaches X and its base types,
  `x.GetType()` also the types derived from x's static type, a Unity message
  every MonoBehaviour. A call whose types the tool cannot tell refuses every
  rename, unless that call is listed in `RenameMembers/reflection-sites.txt`
  with where its names come from (data namecheck checks, or constants at the
  callers). A line lists one call: the member that makes it, as declared
  (`ObjectDeserializer.SetProperty(object,string,object)`), the call with
  its receiver and its first argument
  (`component.GetType().GetField(propertyData.name)`), the reason; a new
  call in a listed member is not covered. `tools/check.py` (namecheck) fails
  when a call in `Assets` is not listed or a line no longer matches one, so
  the PR that adds such a call has to list it or use a literal or `nameof`.
  `$RM sites --root .` prints every call the compiler shows and whether it
  is listed. Adding a line is a reviewed decision: never add one to get a
  rename through;
- a new name a member of the type, its base types or any derived type
  already has, or that a local, parameter or member would collide with where
  the member is used;
- a use that binds to candidates only, or whose spelling is observable:
  `nameof`, an inferred anonymous-type member or tuple element name
  (`new { x.count }`, `(x.count, 1)`), an argument `[CallerArgumentExpression]`
  captures, an expression tree; or a member that passes its own name to a
  `[CallerMemberName]` parameter of a method, constructor or indexer;
- the old or new name, as an identifier or inside a string, in an inactive
  `#if` branch of any file, and any reflection call there that lists members
  or takes a name that is not a single string literal (or a literal with
  `IgnoreCase` that matches in another case): inactive code has no semantic
  model, so such a call may reach anything (rename by hand with that branch
  active, in a separate commit);
- any result that does not compile, has a warning it did not have, or in
  which any identifier, in any file of any assembly, binds to a different
  symbol than before other than the renamed member under its new name.

Fix the mapping (another name, or drop the entry) and run it again.

### 3. Commit, prove, record

The same three commits as for locals: the mapping, the tool output
(`--write`, nothing else), then the output commit's hash in
`.git-blame-ignore-revs`. Prove the output commit against its parent:

```sh
$TOKENS --allow-member-renames tools/format/renames/<slice>.json
python3 -I tools/format/compare_il.py --player-dag 200000P \
    --member-renames tools/format/renames/<slice>.json \
    --base <parent> --head <output> --work /tmp/format-il
```

The token proof accepts an identifier changing from a mapped member's old
name to its new name, in code and in a documentation comment's `cref`, and
lines that hold nothing but a requested attribute among the renamed member's
attributes (or the `using UnityEngine.Serialization;` the base lacked);
comments, strings and everything else must be identical.

`--member-renames` renames the base assembly in memory before it is dumped:
each mapped member by its ID, every reference to it in that assembly and in
the others, a property's or event's accessors and backing field, and the
compiler-generated names that start with the method's name (lambdas, local
functions, iterator and async state machines: `<Old>b__3_0`, `<Old>d__3`),
which it renames only where the head has the new name and not the old one.
The head is dumped as it is, except that each requested
`[FormerlySerializedAs("old")]` or `[LevelDataName("old")]` on the renamed
member is left out, and must be there. The IL must then be identical in every
assembly: a use the rename missed, another name, a missing or extra
attribute or any other change is a difference. Each side's assemblies are
compiled against that side's own builds of the assemblies they reference, so
a call in one assembly that binds to something else after a rename in
another shows up too.

### What the reviewer checks

- The mapping is the only hand-written input; every new name reads well
  where it is used and follows the naming rules above.
- Every `formerlySerializedAs` and `levelDataName` is one the tool asked for.
  The old names stay in the assets and levels until Unity reserializes them;
  the attributes are what reads them, so they are never dropped in this PR.
- The output commit is exactly what `apply --write` produces from the mapping
  (rerun it on the parent and compare), and the PR body shows `apply` with no
  refusals, the token proof and the IL comparison.

## Control-flow rewrites (H4)

Replacing a `goto` with structured statements changes the IL, so the IL
comparison cannot cover it alone. A control-flow PR needs three things: a
path-by-path mapping in its description (every original label and `goto`
path and where it goes now), a review by a model from another provider that
checks that mapping against the code, and the comparison below.

`compare_il.py --paths TYPE::METHOD` leaves that method's body out of
Assembly-CSharp's IL comparison (its declaration is still compared, and every
other method and every other assembly must stay identical) and compares its
paths with `SourceProof paths` in every configuration instead:

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P \
    --paths "CakeRaceComplete::OnAnimationEvent" \
    --base <parent> --head <rewrite> --work /tmp/format-il
```

An iterator or async method changes in its state machine, so name its
`MoveNext` (`"CoroutineRunner/<DeltaAction>d__7::MoveNext"`; the dump of
`SourceProof il --dump` shows the generated names). `SourceProof paths
--print` lists the paths of both builds.

`paths` is strong evidence, not a proof: it is a model of IL semantics, and
two review rounds found pairs of methods that behave differently but that an
earlier version reported as the same (see the self-test). Treat "same paths"
as "no difference found in what the model sees"; the reviewer still checks
the mapping. "Different paths" or "unproven" is a reason to look, not
necessarily a regression, because the comparison is deliberately strict.

What it compares: the body is executed symbolically from its first
instruction. Locals, arguments and the stack hold symbolic values, so storing
the value a local already has, or reaching the same code by another jump,
changes nothing. Observable effects are events, in order:

- every call with its symbolic arguments (a `Random` draw is a call), with
  generic return and parameter types substituted; an argument passed by
  address (`ref`/`out`/`in`, a struct method's receiver, also a field of a
  struct reached through an address) is written with the value of the
  location before the call, and the location holds a fresh value after it;
- every store to a field, static field, array element or through an address,
  with the opcode's size and sign, `return` and `throw`;
- everything that may throw: array element access (with its `readonly.`
  prefix, which changes the covariance check), array length, integer division
  and remainder, checked arithmetic and conversions, field access through an
  object other than `this`, casts and unboxing;
- the first access on a path to a static member of a constructed type that
  has a static constructor (or cannot be resolved), which may run it;
- every `box`, which makes a new object.

Types and fields are named with their declaring type and assembly (a hidden
base class field is a different field, `G<int>` and `G<string>` are different
types); loads through an address or an array element name their opcode,
because `ldind.i1` and `ldind.u1` read the same bytes differently; strings
are written with every non-ASCII UTF-16 code unit escaped, so lone surrogates
stay apart. A value read from a field, an array or a static is named with
the number of events before it, because a call may change it, except the
fields of a compiler-generated state machine read through `this`, which only
`MoveNext` writes until their address is passed to a call. Every conditional
branch and `switch` adds an assumption: a comparison in a canonical form
(integer `<=` is `!(b < a)`; floating-point comparisons keep their ordered
and unordered forms apart, so NaN still differs) and whether it held. A
condition the path already knows, or one decided by known constants, takes
only the branch it allows, so a condition evaluated twice is one condition. A
path is its sorted assumptions and its events; both builds must have the same
paths. Only loop-free code is compared: a path that reaches an instruction
twice makes the result "unproven", a failure. Exception handlers and unknown
opcodes or prefixes stop the comparison with a message.

`SourceProof self-test` shows it accepts a `goto` to a shared tail written as
`break`/`default`, a tail shared by two cases written as a check after the
switch, a dropped store of a value a local already has, and an iterator's
two exits merged with a repeated condition evaluated once. It rejects such a
check admitting another case, a `Random` draw moved before the call it
followed or added to one path, a case falling into another case's code, a
changed comparison, a call dropped from one path, and every class of false
"same paths" the reviews found: values passed by `ref` (also struct fields
and nested struct fields), a value used after a `ref` call, an argument read
after it was assigned, a struct method on a different value, an iterator
local changed through `ref`, reordered implicit exceptions and static
constructors (also two constructions of one generic type), a hidden field,
generic return types compared as the wrong kind of number, boxing once versus
twice, a dropped `readonly.` prefix, a type from another assembly, signed and
unsigned loads, ambiguous or merged strings, and any loop.

## Folders and namespaces (H3 step 3)

One serial mechanical pass puts every first-party file under `Assets/Scripts`
in its final folder and namespace, so the later asmdef split only adds
`.asmdef` files. The decision, the namespace map, the names-are-data audit and
the prerequisites are in
`.agents/notes/implemented/architecture/2026-12-04-folders-and-namespaces.md`.
Third-party code stays where it is and is never edited.

### 1. The layout

`namespaces/layout.json` lists every first-party file under `Assets/Scripts`
once, by its current path, under the namespace and folder it goes to; a file
keeps its name. `namespaceRenames` renames a namespace files already declare
(`CakeRace` -> `RiseAndSwine.CakeRace`), with every `using` of it.
`uncertain` is for the reviewer. No namespace segment may be the name of a
type the sources can see (`Cameras`, not `Camera`): inside `RiseAndSwine.*`
the namespace would be found first.

### 2. Check, audit, apply

```sh
dotnet build tools/format/NamespacePass/NamespacePass.csproj -c Release
NP="dotnet tools/format/NamespacePass/bin/Release/net8.0/NamespacePass.dll"
$NP audit --root . --layout tools/format/namespaces/layout.json --player-dag 200000P > /tmp/ns-audit.md
$NP apply --root . --layout tools/format/namespaces/layout.json --player-dag 200000P --map /tmp/ns-map.json
$NP apply --root . --layout tools/format/namespaces/layout.json --player-dag 200000P --map /tmp/ns-map.json \
    --write --commit-moves "Move the first-party scripts into their H3 folders"
```

`apply` compiles every Editor response file of the snapshot, and with
`--player-dag` also the macOS and iOS IL2CPP configurations. For each file it:

- wraps the types in `namespace N { ... }` after the usings (C# 9 has no
  file-scoped namespaces), indenting every non-blank line one level except
  lines inside a multi-line string and preprocessor directives at column 0;
  a file inside one `#if` gets the namespace inside it;
- adds a `using` for each namespace whose types the file names by a simple
  name or whose extension methods it calls (from the semantic model in every
  configuration; in code no configuration compiles, from its identifiers);
- writes the new full name into a string literal that names a moved type as
  `Type.GetType` reads it (`"PhysicsReplay, Assembly-CSharp"`);
- compiles the result and compares, in every file of every assembly and
  configuration, what each simple name binds to before and after (an old type
  name compared as its new name). A name the new usings make ambiguous gets a
  using alias (`using Sprite = RiseAndSwine.Ui.Sprite;`); a generic type, or
  `global::Sprite`, gets its namespace written in front of it. Anything else
  is refused.

What the pass does not rewrite, it refuses, so the real run must not need it:

- code that no configuration compiles (an `#if` branch for Android, WebGL,
  Windows, Linux ...) and that mentions a moved type or a renamed namespace in
  any form: a simple name, an attribute without its `Attribute` suffix, after
  `global::` or after a renamed namespace, or in a `"Type, Assembly"` string.
  No compiler sees that code, so no rewrite of it could be proven. A member
  after a dot (`string.Empty` when a type `Empty` moves) is not a mention;
- a `using static` or an alias whose target is a moved type or a renamed
  namespace (rewrite it by hand first);
- a `"Type, Assembly"` string that names a moved type but reaches anything
  other than the name parameter of `Type.GetType` or `Assembly.GetType`
  (directly, or as the value of a constant used only there), or that names it
  through an escape sequence. A plain `"Type"` that `GetType` reads gets the
  namespace too.

It also refuses a layout that misses a first-party file under
`Assets/Scripts`, a partial type split over namespaces, a third-party file
that would need an edit (`--allow-third-party` lets a dry run go on and
prints it as a BLOCKER), an `#if` the namespace braces would cross, any
compile error, and more warnings of any kind in a file than before. Each
rewritten file must pass `TextProof`: the same tokens apart from the added
usings, the namespace wrapper, renamed namespaces and inserted qualifiers;
the same comments, directives and inactive code apart from leading
whitespace; the same line terminators. It keeps each file's encoding mark.

`--write` moves each file with its `.meta` (`git mv`, so the GUID and every
reference to the script stay), adds a `.meta` with a new GUID for each new
folder and removes the folders it empties. The moves are all or nothing: first
every file and its `.meta` must be tracked and neither destination may exist
(a stale `.meta` there would give the script another GUID), and if a step then
fails, every step done is undone. A `#define` or `#undef` stays the first
thing in its file. `--commit-moves` commits the moves alone first, naming
exactly the paths they touched, and refuses to start while the index holds
anything staged: Git then records every file as renamed without changes, and
`git log --follow` and `git blame` follow it. The rewrite is the next commit;
record its hash in `.git-blame-ignore-revs`. Reviewers rerunning `apply`
compare everything but the new folders' GUIDs.

The rewrite commit also regenerates the shrink-only style baseline
(`tools/namecheck/style-debt/`, one file per source path) with
`NameCheck --write-style-baseline`: a moved file's debt otherwise shows up as
growth under its new path.

### The real run: `namespace_pass.py`

The real run is one command, on a branch from a fresh `origin/main` with no
other C# work in flight (the runbook is in the note):

```sh
python3 -I tools/format/namespace_pass.py
```

It finds or makes the compile-input snapshot, builds the tools, runs
`apply --write --commit-moves` with the IL2CPP configurations, and commits
the rewrite together with the regenerated style baseline, the moved paths in
the repository's tool inputs (every tracked text file except `docs/`,
`.agents/`, `*.md` and `tools/format/`; `level-bake-inputs.txt` re-sorted as
`LevelBaker` writes it), the C# that `local-unity-check.sh` sends to the
Editor (`EVAL_SITES`), and the type names Unity keeps in assets: each moved
MonoBehaviour's `m_EditorClassIdentifier` (which a re-save, such as a level
rebake, rewrites) and the `typeName` of MethodCaller and EventSender
parameters, found with `tools/analysis/unity_yaml.py`; then it adds the
rewrite to `.git-blame-ignore-revs`.
It then checks, with the map's file moves applied to the old baseline, that
every file keeps its count in every category except `global-type`, which is
gone for every placed file, that no tracked text outside the history
folders names an old path or an old `"Name, Assembly-CSharp"`, and that no
asset names a moved type by its old name, and runs
`compile-check.py`, `check.py`, the C# tools' self-tests and the IL proof
below. It prints the per-category baseline totals for the PR description.

### 3. Prove

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P --namespace-map /tmp/ns-map.json \
    --base <before the moves> --head <the rewrite> --work /tmp/format-il
```

The head is compiled with each moved file at its new path, sorted by path as
Unity sorts them. `SourceProof il --namespace-map` writes the base's moved
types under their new names everywhere a type is named (signatures, operands,
attributes, `typeof`, explicit interface implementation names, Unity's
`StubBodyIfTypeNotInstantiated` strings, `"Type, Assembly"` strings and
constants), and compares the tables Unity's source generators compile into
each assembly decoded: the MonoScript table (each source file and its types)
and the `TypeManagerV2` factory registrations (`*__SFR`, named by what they do
and for which type, and their calls as one sorted list). Top-level types and
assembly references are compared in name order, because moves change the
order they are defined in; the proof prints how many moved. Constants passed
to `[CallerFilePath]` and `[CallerLineNumber]` parameters are where a call is
written, which the pass moves; they are counted, not compared. Every other
difference fails, in every assembly and configuration.

What the proof does not prove, and why the pass accepts it:

- **Type definition order.** Unity compiles sources sorted by path and
  Roslyn emits types namespace by namespace, so moved types are defined in
  another order; the proof compares them sorted. Code that depends on the
  order `Assembly.GetTypes()` lists types in, or on the order of
  `[RuntimeInitializeOnLoadMethod]` methods, is found by `audit` and checked
  separately (prerequisite P6 in the note).
- **Factory registration order.** The `TypeManagerV2` registrations are
  compared as a sorted list on the reasoning that each call registers one
  type under its own handle; the order of the calls is not compared.
- **Caller paths and lines.** Counted, not compared (above).
- **Same-named types of different arity.** The MonoScript table writes a
  generic type without its arity (`|Singleton` for `Singleton`1`); if a
  generic and a non-generic type, or two generics of different arity, had the
  same name in one assembly, their table entries would collapse to one name
  and the mapping would pick one. The game has no such pair.
- **Attribute string arguments.** Only `StubBodyIfTypeNotInstantiated`'s type
  name strings are mapped. Any other attribute string that names a moved type
  by its full name is a difference, which the proof reports; `audit` lists
  such strings as "type name literal".

### A nested type moved to the top level

A map entry may also move a nested type out of its declaring type, under a new
name, which the namespace pass never does: the resource IDs note's I2-6 renames
`BasePart.PartType` to a top-level `LegacyPartType`. The old name is Cecil's,
with `/` before the nested name:

```json
{ "types": [ { "assembly": "Assembly-CSharp", "old": "RiseAndSwine.Parts.BasePart/PartType",
               "new": "RiseAndSwine.Parts.LegacyPartType" } ], "files": [] }
```

Before the base is dumped, the proof moves that type definition to the
module's top level with its new namespace and name and the top-level form of
its visibility (a `protected` nested type has none and is reported), and
rewrites every reference another assembly makes to it. Its MonoScript entry
(`RiseAndSwine.Parts.BasePart|PartType`), a `TypeManagerV2` key and a
`"RiseAndSwine.Parts.BasePart+PartType, Assembly-CSharp"` string are mapped
like a moved top-level type's. The type then counts among the "types under
their new names". With no file moved, the head compiles the base's file list,
so the type is declared at the top level of the file it was nested in.

A string is mapped only where `Type.GetType` would find the nested type
(`Ns.Outer+Kind`); the dotted `"Ns.Outer.Kind, Assembly"` names no type, so a
base string written that way stays a difference. Code that reads the type's
name at run time compiles to the same IL before and after, yet sees another
name: `Type.Name` and `FullName` (`PartType` becomes `LegacyPartType`),
`GetNestedType("PartType")`, a type name string without its assembly or built
by concatenation. The proof cannot see those; find them before the rename.

The rename itself has no tool: the IL proof is what makes it safe. A trial on
`0f5f860b` (`BasePart.PartType` replaced by `LegacyPartType` in 43 files, the
enum moved below `BasePart` in `BasePart.cs`, and three message strings that
named it kept as they were) compiled with `compile-check.py`, and `compare_il.py
--player-dag 200000P` found all 36 assemblies identical in the Editor, macOS
IL2CPP and iOS IL2CPP configurations. The same run with the map's new name
misspelt (`LegacyPartTypes`) fails at the first operand that names the type.

## The assembly split (H4d)

The split of `Assembly-CSharp` into `RiseAndSwine.Game` and
`RiseAndSwine.Desktop` changes no file's place and no method body: it adds
two asmdefs and rewrites the names that say which assembly a type is in. It
runs alone, with the merge queue drained (the runbook is in
`.agents/notes/proposed/architecture/2026-12-05-assembly-split.md`), as one
command on a branch from a fresh `origin/main`:

```sh
python3 -I tools/format/assembly_split.py
```

It finds or makes the compile-input snapshot as `namespace_pass.py` does and
asks `AssemblySplit sites` (tools/analysis) for every string literal of every
assembly Unity compiles that names `Assembly-CSharp`, with the compiler: a
`"T, Assembly-CSharp"` goes to the part that defines `T`, a bare
`"Assembly-CSharp"` and an appended `", Assembly-CSharp"` to Game, an
`InternalsVisibleTo` stays (its follow-up deletes it after the split), and
any other text stays and is listed. The same answer gives the IL string
changes for the proof's allowlist (`<work>/strings.json`): one per `ldstr` of
a topmost constant expression and per const field, named `Type::Member` for a
method, accessor or constructor body and by the type for lambdas, local
functions, iterators, async methods and field initializers (an instance
initializer once per constructor that does not call `this(...)`), and widened
to the type when the type has an entry of the same text. Assets: each
MonoBehaviour's `m_EditorClassIdentifier` `Assembly-CSharp::T` becomes
`<part>::T` where `m_Script` is the script that declares `T`.

It makes three commits (the split, the hand-decided follow-ups in
`FOLLOW_UPS`, the blame entry) and then checks that nothing names
`Assembly-CSharp` but what it keeps, `check.py`, `AssemblySplit compile` with
the real asmdefs, the tools' self-tests, and the proof's dry run on the
split commit: `compare_il.py --synthesize-split` with `--strings`, which
builds the head from the base's compile inputs divided by the asmdefs and,
unlike the dry run of an unchanged tree, rejects any string that still names
`Assembly-CSharp` or names the wrong part. `compile-check.py` is left out: it
cannot compile `Assembly-CSharp-Editor` against assemblies Unity has not
compiled yet, which the dry run does. The real proof needs the head's own
compile inputs, which the split's own local check keeps
(`RS_CAPTURE_INPUTS=1`, added by the follow-ups).

## Moving members into helpers (H5)

H5 step 3c splits `Contraption` into objects it holds
(`.agents/notes/proposed/architecture/2026-12-11-contraption-composition.md`):
each slice moves fields, whole methods and nested types into a new plain
class and leaves one-line forwarders, and must not change what any code
does. `compare_il.py --member-moves PLAN` proves a slice:

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P --player-define-sets \
    --member-moves <plan>.json --base <parent> --head <slice> --work /tmp/member-moves-il
```

The plan says what moved; it is the only hand-written input:

```json
{
  "assembly": "Assembly-CSharp",
  "owner": "RiseAndSwine.Construction.Contraption",
  "helpers": [
    {
      "type": "RiseAndSwine.Construction.ContraptionPower",
      "field": "m_power",
      "file": "Assets/Scripts/Game/Construction/ContraptionPower.cs",
      "fields": [
        { "name": "m_oneShotPartAmount", "readonly": true, "property": "OneShotPartAmount" },
        { "name": "m_poweredPartAmount", "access": "internal" }
      ],
      "methods": [
        { "member": "HasPoweredParts(RiseAndSwine.Modding.ResourceId,RiseAndSwine.Parts.BasePart/Direction)", "forwarder": true },
        { "member": "CountActiveParts()", "forwarder": true, "append": [ "m_parts" ] },
        { "member": "ActivateOnePartOfType(RiseAndSwine.Modding.ResourceId)", "append": [ "m_parts", "m_pig", "this" ], "access": "internal" }
      ],
      "nestedTypes": [ { "name": "PartOrder", "access": "internal" } ]
    }
  ]
}
```

- `owner` is the type members leave, `type` a helper the head adds in the
  file `file` (compare_il.py adds it to the head build of `assembly`, as
  `--added` does), and `field` the owner's field that holds it. The head
  creates every helper in that field's initializer.
- `fields`: the owner's fields that move, with the helper's `access`
  (`private`, `internal`, `protected`, `public`, `protected internal`,
  `private protected`; default: unchanged) and `readonly`. With `property`,
  code outside the helper uses the field through that property (`internal`,
  or `propertyAccess`; `setter: true` for a setter), whose getter is
  `ldarg.0; ldfld F; ret`.
- `methods`: the moved methods, by name and Cecil's full names of the
  parameter types (`Outer/Nested` for a nested type, ``List`1<System.Int32>``
  for a generic one). `forwarder: true` keeps the method on the owner as
  `=> m_helper.M(arguments, appended)`. `append` lists the owner state the
  moved method now takes, after its own parameters and in that order:
  `"this"` for the owner, or the name of an owner field that stays.
- `nestedTypes`: nested types of the owner that move, with an optional
  `access`.
- `lookups` (optional, at the top): strings that name a moved member and that
  a reviewer checked, each as `{ "method": "Ns.Type::Method", "string": "m_name" }`
  (for example a test support that finds a field by name and whose head
  hunk is reviewed apart from the proof). Each must still be in that
  method; the summary lists them.
- `ownerFields` (optional, at the top): owner fields that stay but that a
  moved method now reads through the appended owner (`"this"`), each as
  `{ "name": "m_parts", "access": "internal" }`, the access the head gives
  the field so the helper can reach it. Only an instance field and a
  change between non-public accesses are accepted: reflection still finds
  the field with `NonPublic` only, and whether Unity serializes it does not
  change. A moved method that reads such a field reads it live, at the same
  points as before, instead of being given its value when it is called.

A plan that does not parse, an `access` that is not one of the six above,
or a `member` that is not `Name(Type,...)` (with the calling convention
after a space when it is not the default) is a plan error: `SourceProof`
prints `plan error:` and exits 2.

The base is changed in memory into what the head must be (`IlMoves.cs`),
then both are dumped and compared as `il` does, so anything the plan does
not explain is a difference:

- the moved members become the helper's; the helper's constructor is the
  moved fields' initializers in the head's field order, then the object
  constructor, and the owner's constructor creates the helper where the
  head declares its field, instead of running those initializers. An
  initializer may only allocate: constants, arrays, an empty corlib `List`,
  `Dictionary`, `HashSet`, `Queue` or `Stack` (no constructor arguments), or
  `new` of a class of the same assembly that derives from `object`, has no
  static constructor and whose constructor only allocates too. Running it
  earlier or later can then change nothing; any other `new` may run code (its
  constructor, or a static constructor it triggers), and is refused;
- a moved method's body stays as it was, except: `this` is the helper where
  it is the receiver of a moved member, or the target of a delegate to a
  moved method; an appended field's read `ldarg.0; ldfld F` (that field
  itself, not a base class's field it hides) is that parameter; any other use
  of `this` is the appended owner (a `call` on it becomes `callvirt`);
- in the owner and the helpers, a moved member used through an owner `x`
  is used through `x.helper`: `ldfld helper` right after the instruction
  that loads `x`, and `this.F op= v` in the compiler's `dup` form; a call
  then passes the appended state after its arguments, and calls the helper
  even where a forwarder exists. Code elsewhere keeps calling the forwarder;
  where there is none, it is rewritten the same way;
- a forwarder is exactly `ldarg.0; ldfld helper; ldarg.1..n; appended;
  callvirt M; ret` with the moved method's old declaration and attributes;
- closures, iterators, lambdas and lambda caches that only moved methods use
  move with them, `<>4__this` typed as the helper. Generated names are
  compared without the compiler's method ordinals, as with
  `--generated-names`;
- in the Editor build, Unity's MonoScript table loses the moved nested types
  from the owner's file and gains a row for each helper file, and its file
  and type counts change with them.

Bodies of the owner, the helpers and any other method the rewrite changed
are compared without offsets, code size, max stack or short instruction
forms, since inserted instructions move them, and without the initlocals
flag when the body has no locals and no `localloc` (a body that outgrows the
tiny header gets the flag, which then zeroes nothing); the instructions,
their operands and their order, branch targets, locals, initlocals where it
has an effect and exception handlers are compared as always. Every other assembly is compared the same way through
its references to the owner.

The proof refuses, with the reason, what it cannot explain: a virtual,
abstract, overriding, generic, vararg, synchronized (it would lock the
helper) or compiler-generated method, an accessor or constructor, a Unity
message (`tools/namecheck/UnityMessages.cs`) without a forwarder, a static
field, a field Unity serializes on the owner, a holder field Unity
serializes when the helper is `[Serializable]` or the field
`[SerializeReference]`, an initializer that does more than allocate, a
constructor that calls a constructor on `this` twice, a moved method that
uses the owner without appending `"this"`, writes or takes the address of
appended state, or reaches state that stays through a closure or lambda (in
the head that closure would capture the state instead, and a delegate it
makes to a method that stays, such as `GetType`, would have another target),
a generated member both moved and staying code use, a delegate to a moved
method outside the helper, a receiver that comes from more than one place or
cannot be loaded again for an appended argument, and a string in the base or
the head that names a moved field, method or nested type (alone, or after
`.`, `+` or `/`): code that finds a member by name (`GetField`, `GetMethod`,
`Invoke`, `SendMessage`, `Type.GetType`) would no longer find it on the
owner, unless the plan lists it under `lookups`. Names in data (level data, prefabs, animation events) are the name
checker's (`tools/check.py`), which runs on the slice's PR.

A moved method that took an appended field is given its value when it is
called, where it used to read the field at the point of use (or pass it on
to a moved method it calls). The read is accepted only when no instruction on
any path from the method's entry to it may write the field, by what the
instruction may run transitively (`SourceProof/WriterReach.cs`, read from
the base before the move changes it). The analysis covers every method of
the compared assemblies: the plan's assembly and, given with `--also` (which
`compare_il.py` passes), every other assembly of the same configuration. An
instruction may write the field if it stores to it or takes its address on
any object, if it stores through an address while some method takes the
field's address, or if it may run a method that does. It may run:

- the method it calls, and on a `callvirt` of a virtual method every
  override (same name and parameter count in a derived type: an
  over-approximation); of an interface method, in every class implementing
  the interface, the method of that name the class or its nearest base
  declares, or failing that a default body (`void I.M() { ... }`) of an
  interface the class implements, and unknown when none is found; a
  `constrained.` call on a value type runs that type's own implementation.
  When the receiver's static type is known (from the instruction that
  pushed it: a local, a parameter, a field, a call's return type, a cast,
  `newobj`; a generic member's type read with the reference's type
  arguments), only overrides declared in a type some class of the compared
  assemblies may derive from together with that type count; an enumeration
  method (`GetEnumerator`, `MoveNext`, `Current`, `Reset`, `Dispose`) on an
  `IEnumerable<T>` or `IEnumerator<T>` receiver runs only the enumerables
  and enumerators of `T` (or of a type assignable to it), the same set the
  iterator rule below uses;
- what an implementation a class of the compared assemblies inherits from
  a base outside them may run when dispatch reaches it (an interface method
  that `Collection<T>` implements and that calls the class's `InsertItem`,
  or `StringWriter`'s `ToString` for a call of `Object.ToString`), for
  every interface, the compared assemblies' own and those outside them,
  and in the equality, comparer, enumerator, formatter and log handler sets
  below: `Object`'s own `Equals`, `GetHashCode` and `ToString` nothing;
  `ValueType`'s and `Attribute`'s `Equals` and `GetHashCode` the `Equals`
  and `GetHashCode` of the class's field types; a method
  `WriterReach.External` lists as pure, collection or equality, without
  delegate parameters, what a call of it would (an interface parameter's
  implementations; for a collection or equality method every equality
  method, comparer and `ToString`; for a pure one the `ToString` of an
  `object` it formats, and nothing for a pure comparison); anything else is
  unknown;
- the static constructor of the type of a method it calls, an object it
  creates or a static field it touches, and of the type of each method a
  delegate it invokes may target;
- for a delegate's `Invoke`, every method a compiler-made delegate of a
  compatible type targets (`ldftn M; newobj D::.ctor`; for a generic
  delegate type, type arguments related either way, for variance), and every
  method a delegate made by reflection with the same arity may target. Each
  reflection site must be bounded: by its type (`typeof(D)`, or a method type
  parameter with every instantiation of the method; delegates of that type
  are then unknown) or by its target (`typeof(C).GetMethod("Name", ...)`,
  perhaps through `MakeGenericMethod` and a local stored once). An unbounded
  site, `GetDelegateForFunctionPointer`, emitted types, or compiled expression
  trees when the compared assemblies use any factory beyond `Parameter`,
  `Empty`, `Default`, `Constant` and `Lambda`, make every delegate unknown;
- outside the compared assemblies (corlib, Unity), only the methods
  `WriterReach.External` lists, through their callback channels: generic
  collections, `Nullable`, `Array`, tuples and LINQ run the Equals,
  GetHashCode, CompareTo and ToString (tuples, `KeyValuePair` and
  `Nullable` format their values, and so do the messages of a duplicate or
  missing key) of types related to their type arguments, to the element
  types of their array arguments and to the static types of their `object`
  arguments (`Array.Sort(Array)`, `IndexOf(Array, object)`; any type when
  the static type is not an array; not for `Array`'s methods that only move
  or count elements, such as `Clear` and `Copy`), and the
  `IComparer<T>`/`IEqualityComparer<T>` of those types (never of the
  collection type itself, which they do not compare or format);
  `Array.Initialize` is unknown (it runs the elements' constructor); `Object.Equals`
  and `ValueType`'s Equals and GetHashCode run any of those; a call on an
  enumerable or enumerator of unknown type may be a LINQ iterator: every
  equality method, every `Func<,>` and `Func<,,>` target, and the
  enumerables and enumerators of the compared assemblies whose element
  type is assignable to the sequence's (read from the interface or the
  receiver's static type); `Debug.Log*` runs the log handlers
  (`Application.LogCallback` targets and `ILogHandler` implementations);
  an `object` argument runs the ToString of the types related to the
  argument's static type; delegate and interface arguments run their targets
  and implementations, except that an array argument (its static type an
  array) runs none of them, since no array is an object of the compared
  assemblies or holds a callback, and that a delegate argument made right
  there (`ldftn M; newobj D::.ctor`, a closure's lambda) runs only its own
  target (and its type's static constructor), not every target of its type.
  A delegate read from a compiler-generated lambda cache (`<>9__…`) is any
  target of its type: reflection (`FieldInfo.SetValue`, which the game uses
  on static fields) may have stored another delegate there, and bounding
  every reflective write in the game is not worth it. The list also has math, strings and value types with
  no callbacks, corlib exceptions, delegates' `Combine`, `Remove`,
  `Equals` and `GetHashCode` (they compare targets by reference), Unity's
  liveness checks (`Object.op_Implicit`, `op_Equality`, `op_Inequality`)
  and getters that only read engine state (`Component.transform`,
  `Transform.position`, `Time.time`, `Object.name` and `Object.ToString`,
  the native name and type ...). Any other method outside them is unknown: Unity may call
  back into scripts (`Instantiate`, `AddComponent` and `SetActive` run
  `Awake`, `OnEnable` and `OnDisable`, `SendMessage` runs any message,
  serialization writes fields), and setters and engine actions
  (`ParticleSystem.Play`, `GameObject.layer`) stay unknown until someone
  shows they cannot.
- `calli`, native methods and methods that cannot be resolved are unknown.
  Bee's reference assemblies (`Name.ref.dll`) are resolved too.

Something unknown on the way counts as a write. Other threads and
finalizers writing the field are not modelled (Unity objects are used from
the main thread only), nor code outside the compared assemblies calling
back through channels the list does not name: the list is that claim, and
each entry is reviewed like code. A readonly field cannot change after
construction and is accepted wherever it is read. A private field that only
the owner's constructors store to gets no such exemption: reflection
(`FieldInfo.SetValue`), Unity's deserialization of a `[SerializeField]` and
`MemberwiseClone` write fields without a `stfld`, so its reads go through
the analysis like any other, where those calls are unknown. A refusal names the
read and, for each instruction in between that may write the field, the
shortest chain of methods to the write or to the unknown call. The summary
lists each accepted read. `compare_il.py` fails unless every configuration
that builds the plan's assembly proved the move there.
`SourceProof self-test member-moves` runs only these cases (`self-test` runs
them with the rest).
