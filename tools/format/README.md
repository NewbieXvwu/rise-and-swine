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
| `SingletonSpelling/` | H3g-1: `Singleton<T>.Instance` → `T.Instance` (and `IsInstantiated()`) where the short form binds to the same member, so the IL is the same; lists every site it leaves and why. The rule is `tools/namecheck/SingletonSpelling.cs`, shared with the name checker. `--self-test` (CI runs it). See "Singleton spelling (H3g-1)". |
| `RenameLocals/` | H2: renames local variables from a mapping file with the semantic model, refusing anything unsafe; `list` writes a mapping to start from. `--self-test` (CI runs it). See "Renaming locals (H2)". |
| `SourceProof paths` | H4: compares what one method does on every path in two builds, for control-flow rewrites whose IL differs. Evidence for the reviewer, not a proof. See "Control-flow rewrites (H4)". |
| `RenameMembers/` | H3/H4: renames properties, fields, methods and events from a mapping file across every assembly Unity compiles, by the symbol each identifier binds to, refusing anything unsafe and any name the data stores (through `tools/namecheck`); inserts `[FormerlySerializedAs]` when asked (refuses the deleted `[LevelDataName]`); `list` writes a mapping to start from; `check-accessors` checks a mapping that turns methods and fields into properties (H5 step 4c, see "Methods and fields that become properties (H5)"); `strip-formerly-serialized-as` deletes every `[FormerlySerializedAs]` once `NameCheck --former-names` finds no old key and lists the same attributes, one by one by file, line and name (H3c; `--skip-data-check` is a dry run that cannot be combined with `--write`); `move-nested-type` moves a nested type to the top level under a new name (I2-6). `--self-test` (CI runs it). See "Renaming members", "A nested type moved to the top level" and "Methods and fields that become properties (H5)". |
| `renames/` | The H2 local and H3/H4 member mapping files, one per slice, kept as the input of each rename commit. |
| `NamespacePass/` | H3 step 3: moves every first-party file to its folder and namespace from `namespaces/layout.json`, adds the usings, aliases and qualifications that keep every name bound as before, and proves it (bindings in every configuration, a text proof per file); `audit` lists every site where a namespace or a move can reach data. `--self-test` (CI runs it). See "Folders and namespaces". |
| `namespaces/` | The layout of the namespace pass: the folder and namespace of every first-party file. |
| `namespace_pass.py` | The real namespace pass as one command: the moves, the rewrite with everything that depends on the old paths and names, the blame entry, and every check. See "Folders and namespaces". |
| `assembly_split.py` | H4d step S, the assembly split, as one command: the two asmdefs, `link.xml`, every C# literal and Editor eval string that names `Assembly-CSharp`, every asset's `m_EditorClassIdentifier`, the hand-decided follow-ups, the blame entry, the IL proof's allowlist and every check that runs before Unity has compiled the split. See "The assembly split (H4d)". |
| `snapshot_inputs.py` | Makes, finds and prunes compile-input snapshots, so the tools never need the integration worktree. See "Inputs". |
| `compare_il.py` | Compiles two revisions with the exact `csc` command and response files Unity used and runs `SourceProof il` on each assembly (`--namespace-map` for the namespace pass; `--partial-split` for H3g and `--member-moves PLAN` for H5 3c; each revision's own C# files are compiled, one the snapshot does not list into the assembly Unity compiles it into, and `--added PATH=ASSEMBLY` asserts which, see "New files"; `--split FROM=TO,...` with `--base-inputs`, `--head-inputs` and `--strings` for the H4d assembly split, `--synthesize-split PLAN` for its dry run; `--drop-attribute TYPE` leaves one attribute type out of both builds, for H3c; with `--player-dag`, the macOS player is also built with each define set a build script adds, such as the replay player's `RS_PLAYER_REPLAY`, unless `--no-player-define-sets`). |
| `MoveStatics/` | H3g-2: moves static members to other types of the same namespace from a plan in `moves/`, points every use at them, splits the reset method, follows reflection by name, deletes dead members, and rebuilds every compilation before writing anything. `--self-test` (CI runs it). See "Moving static members (H3g-2)". |
| `moves/` | The H3g move plans, one per slice, kept as the input of each move commit; `h3g-2-scene-objects.json` is the input of the H3g-2 move and of its `--member-moves` proof. |
| `dump_differences.py` | Lists every member (method, field, property, event, or the type itself) whose IL dump differs in a `compare_il.py` work folder, for a change that is meant to leave a few differences. |
| `il_accessor_proof.py` | Reads a `compare_il.py` run of an H3 hand commit and compares each changed method body after inlining trivial accessors and applying the hand renames (`renames/*-by-hand*.json`), so what is left is what the commit really changed. See "Renaming members". |
| `SplitPartial/` | H3g: moves named member declarations of a type, verbatim, into a new `partial` file of the same type, refusing anything that would change the compiled type. `--self-test` (CI runs it). See "Splitting a class into partial files". |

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
Sources are not in a snapshot. `run_format.py`, `SourceProof tokens` and
`RenameLocals` read them from your checkout; `compare_il.py` exports each
compared revision with `git archive` and compiles its files, as below.

`compare_il.py` compiles the C# files each compared revision has, not the
snapshot's list, so it works on revisions the snapshot is not of, such as a
PR stacked on another PR's branch: a file the snapshot does not list goes to
the assembly Unity compiles it into, and a file the snapshot lists that the
revision lacks is left out (see "New files").

You never need the integration worktree. Every tool takes `--inputs SNAPSHOT`
and, without it, uses the snapshot of the first commit on your branch's
first-parent history (or of the revisions `compare_il.py` compares) that has
one: a branch off `main` finds `main`'s. `python3 -I tools/format/snapshot_inputs.py find`
prints which. Only if there is none do the tools fall back to the live
integration worktree (`--unity-project`). For `run_format.py`, `SourceProof
tokens` and `RenameLocals`, a snapshot or live response file that lists files
your checkout does not have, or a tracked file no response file compiles,
stops the tool; if that happens, ask for a snapshot of your base revision.
`compare_il.py` instead assigns or leaves out each revision's files as
"New files" describes, and stops only in the cases listed there.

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

`compare_il.py` exports both revisions to the same folder in turn, builds
every assembly the snapshot compiles from files under `Assets` (the vendored
e2d and MentalTools assemblies too: the game reads their constants, so a
change there can change physics) and compares declarations, attributes, constants, marshalling and P/Invoke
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
Editor's inputs for the assemblies a player includes. The macOS player is
then built once more for every define set a build script adds
(`tools/namecheck/expected/player-defines.txt` at both `--base` and `--head`,
their union, as `tools/ci/compile-check.py` reads it), such as
`macos-il2cpp+RS_PLAYER_REPLAY` for the replay player, so code that only those
players compile is compared too; `--no-player-define-sets` leaves them out.
A comparison whose sources test one of those defines when no configuration of
their assembly defines it (one without `--player-dag`, or with
`--no-player-define-sets`, or an assembly whose `defineConstraints` keep it
out of that player) is refused: the code under it would go unseen. Coverage is
per assembly, so one assembly's replay job does not hide another assembly's
uncovered branch. `-define:` values may be `;`-separated; a job argument that
is an `@` response file the tool does not expand is refused, since its defines
are unknown. The script first prints every symbol the sources test with `#if`
and whether each configuration defines it; check that table when the code
starts testing a new symbol.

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

## Singleton spelling (H3g-1)

`SingletonSpelling` writes `Singleton<GameManager>.Instance` as
`GameManager.Instance` and `Singleton<GameManager>.IsInstantiated()` as
`GameManager.IsInstantiated()`. C# finds a static member of a base class
through the derived type's name and emits the same member reference for both,
so the IL does not change, but only where the short form binds to that very
member: the type argument must be a closed type (`T.Instance` on a type
parameter is CS0704), its name must bind to the type there and not to a
member of the same name (`ScreenshotCapture` has a method `DailyChallenge`),
and `T.Instance` must not bind to a member that hides it (`CoroutineRunner`
has its own `new static Instance`, which creates an object when none is
found). Nothing inside `nameof` is touched, and neither is the protected
field `Singleton<T>.instance`. The rule is `tools/namecheck/SingletonSpelling.cs`;
the pass and the name checker's `SingletonSpellingChecks` link the same file,
so they apply the same conditions. They bind against different inputs (the
pass against the Editor's references and defines, the checker against the
engine stub in every `#if` branch); on `main` at `0f5f860b` they agree on all
1,343 sites and the 2 kept.

```sh
dotnet build tools/format/SingletonSpelling/SingletonSpelling.csproj -c Release
python3 -I tools/format/first_party_files.py > /tmp/first-party.txt
dotnet tools/format/SingletonSpelling/bin/Release/net8.0/SingletonSpelling.dll \
    --root . --files-from /tmp/first-party.txt [--write]
```

Like `DelegateRewrite`, it builds one compilation per Editor response file of
the compile-input snapshot and stops when one does not compile. It prints every
site with its verdict, every mention of `Singleton<` in a branch the Editor's
defines leave inactive (the Editor compilation cannot see it), and every listed
file no Editor assembly compiles that mentions `Singleton<` (the retail probes
under `tools/`, compiled against the retail game, which it leaves alone).
Without `--write` it writes nothing. The proof is `compare_il.py --player-dag
200000P` with no normalization: every assembly must be identical in all three
configurations. The pass is safe to rerun: it only touches the long spelling,
and a tree it has rewritten rewrites to nothing. A branch that conflicts with
it merges `main` in steps: the pass's parent first (ordinary conflicts), then
the pass with `git merge -X ours <pass>` (a conflicting hunk keeps the
branch's text, every other hunk takes the pass), then the pass again on the
branch's files, then the rest of `main`. Taking the branch's whole file while
merging a `main` that has commits after the pass would drop their changes to
it. When the branch adds or removes C# files, the snapshot the pass finds no
longer lists them and it refuses or skips them; write the sites
`--singleton-spelling-report` lists by hand instead (the name checker rejects
any left once the rule is on).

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
python3 -I tools/format/compare_il.py --player-dag 200000P \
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
  `"levelDataName": true` asked for `[LevelDataName("old")]` while Rovio's
  binary level data named members; the data and the attribute are gone since
  I3 step (d), so `apply` now refuses it and `list` never sets it; the flag
  stays readable because the mapping files in `renames/` are the inputs of
  the proofs of earlier commits, which still accept it. `list` sets `formerlySerializedAs` where it is needed; leave it
  as `list` prints it.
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
the semantic model is Unity's for every file. The checks that read the code
(serializers, reflection, strings, the replay's field names below) also run
on each player configuration `compare_il.py --player-dag 200000P
--player-define-sets` proves: `tools/format/player_projects.py` names them
(macOS and iOS IL2CPP, and the macOS player with each define set a build
script adds), and the projects a player compiles are parsed again with its
defines, so a serializer call under `#if !UNITY_EDITOR` counts too.
`--player-dag` names the snapshot's macOS player DAG (default `200000P`);
without one the tool stops, and `--editor-only` skips the players and says
so. The names themselves in code a configuration does not compile are the
inactive-branch rule below. `apply` renames the
declaration and every identifier and cref bound to the member, never
comments, strings or other symbols with the same name, inserts the requested
attribute lines, and drops a `new` modifier that hides nothing after the
rename (CS0109). It also drops the `this.` of a renamed field where the new
name needs none: a simple name would still bind to the field unless a local,
parameter, range variable or local function with that name is in scope (or a
local later in the block is in its declaration space), so `this.` stays only
where it is needed (AGENTS.md, "Code style"). Before anything else it runs
`tools/namecheck`, which must pass, to learn every member name the data looks
up; after renaming it runs namecheck again on the renamed sources and refuses
anything namecheck reports that it did not before. It writes nothing unless
every rename passes, and refuses, with the reason:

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
  serializer's attribute. `JToken`, `JObject` and `JArray`'s `FromObject`
  and `ToObject` serialize; a serializer used as a method group
  (`Func<object, string> f = JsonConvert.SerializeObject;`) writes whatever
  its delegate is given, so a parameter of type `object` or `Type` makes the
  types unknown and refuses every member;
- a name namecheck finds the data looking up on the member's type, a base type
  or a derived type: prefab, scene and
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
  ignoring case. A constant path given to `SerializedObject.FindProperty` or
  `SerializedProperty.FindPropertyRelative` is not a plain string: the tool
  bounds the type the path is resolved against the way namecheck check 23
  does (`new SerializedObject(x)`, `GetComponent<T>()`,
  `GetComponent(typeof(T))`, `GetComponent("T")`, `AddComponent`, a custom
  editor's `serializedObject`, a cast, a local assigned once, a conditional;
  and `Type.GetType("...")` for an `AddComponent(Type)`), and refuses the
  rename only when that type is the member's type or a type derived from it.
  A path whose type the code does not bound still refuses every rename, as a
  plain string does; `SerializedProperty.FindPropertyRelative` follows the
  path the property was found by;
- a member a reflection call can reach by a name that is not a constant
  (`GetField(name)`, `GetMethods()`, `SendMessage(name)`, `Invoke(name)`,
  `FindProperty(path)` ...): `typeof(X)` reaches X and its base types,
  `x.GetType()` also the types derived from x's static type, a Unity message
  every MonoBehaviour. A call whose types the tool cannot tell refuses every
  rename, unless that call is listed in `RenameMembers/reflection-sites.txt`
  with where its names come from (data namecheck checks, or constants at the
  callers). A line lists one call: the member that makes it, as declared
  (`UrpMigration.Set(SerializedObject,string,int)`), the call with its
  receiver and its first argument (`serialized.FindProperty(name)`), the
  reason; a new
  call in a listed member is not covered. `tools/check.py` (namecheck) fails
  when a call in `Assets` is not listed or a line no longer matches one, so
  the PR that adds such a call has to list it or use a literal or `nameof`.
  `$RM sites --root .` prints every call the compiler shows and whether it
  is listed. Besides calls, `TypeInfo`'s `DeclaredFields`,
  `DeclaredProperties`, `DeclaredMethods`, `DeclaredMembers`,
  `DeclaredEvents` and `DeclaredNestedTypes` list members (a line names
  them as `type.GetTypeInfo().DeclaredFields`), and so do
  `TypeDescriptor.GetProperties` and `GetEvents` (public instance members of
  the type or object they are given). Adding a line is a reviewed decision: never add one to get a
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

A field or auto-property the replay lists by name (a `[field-names]` line of
`reflection-sites.txt`; for a property, its compiler-generated backing field)
is renamed, and `apply` lists the replay keys that change when nothing is
refused; see "Methods and fields that become properties (H5)" below.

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
`[FormerlySerializedAs("old")]` (or, for a mapping from before I3 step (d),
`[LevelDataName("old")]`) on the renamed member is left out, and must be
there. The IL must then be identical in every
assembly: a use the rename missed, another name, a missing or extra
attribute or any other change is a difference. Each side's assemblies are
compiled against that side's own builds of the assemblies they reference, so
a call in one assembly that binds to something else after a rename in
another shows up too.

A hand commit after the tool output (fields made private behind a property,
renames the tool refuses) is not IL-identical. Compare it without
`--member-renames`, list its renames in `renames/<slice>-by-hand.json` (same
format, never given to `apply`), and read what remains:

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P --base <parent> --head <hand> --work /tmp/format-il-hand
python3 -I tools/format/il_accessor_proof.py --work /tmp/format-il-hand --renames tools/format/renames/<slice>-by-hand.json
```

It prints every method body that still differs once calls to trivial
accessors read as the field they wrap and the hand renames are applied; a
field that became an event leaves its `+=`/`-=` sites, which the PR explains.

### What the reviewer checks

- The mapping is the only hand-written input; every new name reads well
  where it is used and follows the naming rules above.
- Every `formerlySerializedAs` is one the tool asked for.
  The old names stay in the assets and levels until Unity reserializes them;
  the attributes are what reads them, so they are never dropped in this PR.
- The output commit is exactly what `apply --write` produces from the mapping
  (rerun it on the parent and compare), and the PR body shows `apply` with no
  refusals, the token proof and the IL comparison.

## Methods and fields that become properties (H5)

H5 step 4d gives the game's API its C# shape (`docs/plans/phase-h5.md`;
`.agents/notes/proposed/architecture/2026-12-11-game-api-shaping.md`): a
query method becomes a property (`IsBroken()` -> `IsBroken`, `GetCount()`
and `SetCount(v)` -> `Count`), a public field of a MonoBehaviour or
ScriptableObject becomes a `[SerializeField] private` field behind a
property, and a public field used only in its own type becomes
`[SerializeField] private` with no property. None of these is a rename: the
declaration and the uses change shape, so the token proof does not accept
them. `check-accessors` checks a mapping on the sources before the change,
`apply` writes the change, and the IL comparison proves it.

### 1. The mapping

The member rename format, with `"becomes"`:

```json
[
  { "assembly": "Assembly-CSharp", "member": "M:RiseAndSwine.Construction.Contraption.IsBroken", "new": "IsBroken", "becomes": "getter" },
  { "assembly": "Assembly-CSharp", "member": "M:Ns.Type.GetCount", "new": "Count", "becomes": "getter" },
  { "assembly": "Assembly-CSharp", "member": "M:Ns.Type.SetCount(System.Int32)", "new": "Count", "becomes": "setter" },
  { "assembly": "Assembly-CSharp", "member": "F:RiseAndSwine.Parts.BasePart.m_powerConsumption", "new": "PowerConsumption", "becomes": "property" },
  { "assembly": "Assembly-CSharp", "member": "F:Ns.Type.speed", "new": "Speed", "becomes": "property", "field": "m_speed", "formerlySerializedAs": true },
  { "assembly": "Assembly-CSharp", "member": "F:Ns.Type.Height", "new": "Height", "becomes": "property", "field": "m_height", "formerlySerializedAs": true },
  { "assembly": "Assembly-CSharp", "member": "F:Ns.Type.offset", "new": "m_offset", "becomes": "private", "formerlySerializedAs": true }
]
```

- `"getter"`: a method with no parameters that returns a value becomes the
  get accessor of the property `new` (which may be the method's own name).
- `"setter"`: a void method with one parameter, by value, becomes its set
  accessor; the same type must map a getter to the same property.
- `"property"`: the field stays as the private backing field of a new
  property `new` whose accessors only read and write it. `"field"` also
  renames the field, with `formerlySerializedAs` exactly as for a field
  rename; without it the field keeps its name, which is what Unity's YAML
  stores. When `"field"` renames it, the property
  may take the field's old name (a PascalCase field: `Height` becomes
  `m_height` and the property `Height`).
- `"private"` (`--allow-access`): the field becomes private (with
  `[SerializeField]` where Unity serialized it) and gets no property; `new`
  is its name afterwards, its old name or a new one with
  `formerlySerializedAs`. Every use must already be in its
  type, so no use changes.

A mapping holds either renames or such entries, never both: they are
different commits with different proofs, and the mapping reader refuses a
mixed one.

### 2. Check and apply

```sh
$RM check-accessors --root . --allow-public [--allow-access] --mapping tools/format/renames/<slice>.json
$RM apply --root . --allow-public [--allow-access] --mapping tools/format/renames/<slice>.json --write
```

Both read the player configurations too, as `apply` for renames does.

On the sources before the change, `check-accessors` refuses, with the
reason:

- a method that is not ordinary, is generic, extern, partial, an extension
  method or an explicit interface implementation; a getter with parameters,
  without a value or returning by reference; a setter without exactly one
  parameter by value and without a default, or returning a value; a setter
  whose getter has another type, another `static`, `virtual`, `abstract`,
  `override` or `sealed`, or is less accessible;
- a method that overrides, is overridden by, implements or is implemented by
  a method outside the game's sources, or one not mapped to the same kind of
  accessor of the same property (a virtual getter and all its overrides
  change together);
- a property or accessor name (`X`, `get_X`, `set_X`, and the field's new
  name) already used on the type, its base types or derived types (other
  than by the field the entry renames, under its own name), or by a member
  of an interface one of them implements (the new member could become that
  member's implicit implementation on a type that implements it again);
- a method used other than by a call (a method group, a delegate, `nameof`,
  an expression tree), a setter call that is not a statement (or the body of
  a lambda or `=>` member), or one made through `?.` (C# 9 has no `?.`
  assignment), and a getter call whose value is thrown away (a statement,
  or the body of a lambda or member that returns nothing: a property read
  cannot stand alone);
- a constant, volatile, fixed-size or struct field, or a field that code
  outside its type passes by `ref`/`out`/`in` (also to an `in` parameter
  without the keyword), takes the address of, or, when its type may be a
  struct (a struct, or a type parameter not constrained to a class), uses
  for more than reading it or one of its fields: a method call, a write, an
  indexer, `?.`, `foreach`, `using`, `fixed` or `await` acts on the field in
  place and on a copy through a property;
- for `"private"`: a field used outside its type (and the types nested in
  it), one that is private already, or an entry without `--allow-access`;
- what NameGuards refuses: a method as a rename to the property's name would
  be (data or a string that names it, a Unity message, reflection that can
  reach its type, the batch's scope), and a method of a type a serializer can
  write (XmlSerializer, Newtonsoft and System.Text.Json write public
  properties, so the new property would be written) or named for a
  serializer's convention (`ShouldSerializeX`, `XSpecified`); a field when a
  serializer that writes public members reaches its type, a string names it
  (reflection with `BindingFlags.Public` would stop finding it), and its new
  name as a field rename would be; for
  both, data or a constant string that names `X`, `get_X` or
  `set_X`. A
  serializer given a `Type` that is not `typeof(X)`, or a value typed
  `object` (other than what an `XmlSerializer` made for a type is given),
  may write any type: it refuses every entry;
- reflection that lists members filtered by visibility (`BindingFlags.Public`
  without `NonPublic` or the reverse, no flags, or flags that are not a
  constant) and can reach the type, even at a line of
  `reflection-sites.txt`: one that lists fields, for a public field that
  becomes private; one that lists properties, for a type that gains a
  property it can see. The replay's event dump (`SimAttempt.EventData`,
  `GetFields(Instance | Public)` of every event) is such a call: its
  `object` parameter is followed to its callers, which pass events, so a
  public field of an event type stays public. A listed call whose reason
  starts with `[shape-neutral]` says why it cannot see the difference and is
  exempt (`SimWorld.EngineProperties` stops at the first game type);
- any of the names in an inactive `#if` branch, or in a member access on a
  `dynamic` value (bound by name at run time);
- a getter's or setter's body with text in an inactive `#if` branch: the
  compiler never checks that text, so the setter's parameter rename and the
  caller-info checks cannot see it, and a player where the branch is active
  could fail to compile or bind another name. Rewrite the accessor by hand
  with that branch active.

A field the replay lists by name is renamed, not refused. A line of
`reflection-sites.txt` whose reason starts with `[field-names]` writes the
names of the fields it lists: the replay's `describe` and `get` output
(`SimIds.Fields`, for every instance field of the level's objects), the path
segments `get` finds a field by (`SimWorld.Member`), and the event log, keyed
by every public field of every event (`SimAttempt.EventData`). Those names are
diagnostic output that follows the current field names, like a debugger's.
They are not stored data: replay baselines hold hashes, and an accepted guide
sees neither `get`, `describe` nor an EventManager event's data
(`guide_api.py`). A script that asks `get` for an old name gets the replay's
error naming the type and the field (`rs_sim.py selftest` exits 1). So that
the change says so, `check-accessors` and `apply` (for renames too) end with
"replay keys that change": one line for every accepted entry that renames a
field such a line can list, with the site, in the Editor's compilations or a
player's. An auto-property entry counts: the site lists its compiler-generated
backing field, and `SimIds.FieldName` writes that field as the property's
name, so renaming the property renames the key too; a property with a body has
no backing field and changes no key. The list is printed only when nothing is
refused, since a refused change writes no key. A call whose types cannot be
told lists the fields of every type of its own assembly and the assemblies it
references, so this covers every instance field of Assembly-CSharp and the
assemblies it uses (Messages, Modding, the third-party ones); static fields
and constants are not listed.
Put the list in the PR body. The decision and the alternatives it replaced
(the oldest `[FormerlySerializedAs]` name as a stable key, and refusing the
rename) are in the game API note (`2026-12-11-game-api-shaping.md`, "回放字段名的取舍").

`check-accessors` also says which fields need `[SerializeField]` (Unity
serializes no delegate, so an `Action` field needs none, and a public field
that has `[SerializeField]` already keeps the one it has) and which
properties need a setter because code outside the type writes the field.
When it refuses nothing, it also makes the change `apply` would make and
runs namecheck on the result, so a mapping it passes passes `apply`. `apply`
runs the same checks and, when nothing is refused, writes the change; with
`--write` it writes the files, after namecheck passes on the result as for
renames:

- a getter: `public bool IsBroken() => e;` becomes `public bool IsBroken => e;`,
  `{ return e; }` becomes `=> e` (namecheck's `block-getter` rule; Unity
  compiles with `/optimize+`, where both are the same IL), a longer body
  becomes `get { ... }` one level deeper, an abstract or interface method
  `{ get; }`; its calls `x.IsBroken()` become `x.IsBroken`; overrides change
  with it;
- a setter goes into the getter's property as `set` (`set => e;` for one
  expression), its parameter renamed to `value`, its comments above it, with
  its own accessibility when that is narrower; `x.SetCount(v);` becomes
  `x.Count = v;`, and `x.SetCount(x.GetCount() + 1)` becomes
  `x.Count = x.Count + 1`, not `x.Count += 1` (`dup` instead of a second
  load is a difference);
- a `"property"` field becomes `[SerializeField] private` (only where Unity
  serialized it; `[FormerlySerializedAs]` first when it is renamed), followed
  on the next line by `public T Name => field;`, or
  `{ get => field; set => field = value; }` when code outside the type writes
  it, with the field's old accessibility; uses outside the type switch to
  the property, uses inside it to the field's new name;
- a `"private"` field changes the same way, with no property.

`apply` refuses, to be written by hand: a method with attributes, a setter
with a documentation comment above it, a getter and setter indented
differently, a body with a brace that does not start its line or a string
that spans lines, comments where text is removed, a declaration of more than
one field, a bare call whose new name would mean a local or another member
there (a method mapped to the same property is not another member), a setter body that already names `value` or spells its parameter
(`nameof(v)`, `new { v }`, `(v, 1)`, an argument `[CallerArgumentExpression]`
captures: the spelling would become `value`), a getter or setter whose body
has text in an inactive `#if` branch (the compiler never checks it, so the
parameter rename and the caller-info checks cannot see it: write it by hand
with that branch active), a getter or setter whose body leaves a
`[CallerMemberName]`, `[CallerFilePath]` or `[CallerLineNumber]` argument to
the compiler, a changed file with any call that leaves a
`[CallerLineNumber]` argument to it (lines move), and a result with a new
error or warning, or in which an identifier with one of the entries' names
(old, new, field, `get_X`, `set_X`) outside the rewritten text binds to
something else than before, or, for a mapped member, to something else than
what it became (a new property found before an outer type's member of the
same name, for example). The identifiers inside the rewritten text are the
change itself; a setter's moved body is left to the IL proof.

### 3. Prove

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P \
    --member-renames tools/format/renames/<slice>.json \
    --base <parent> --head <change> --work /tmp/format-il       # must end "0 different."
```

`SourceProof il --member-renames` (`IlAccessors`) changes both builds in
memory so that only what the entries describe may differ:

- a getter or setter: in the base, the method is renamed to `get_X`/`set_X`,
  marked `specialname` with its accessor semantics, a setter's parameter
  named `value`, and a property `X` of the getter's type is added with the
  accessors; lambdas and state machines named after the method are renamed
  with it. The head must then have exactly that: the same bodies and
  attributes, and every call the same instruction to the accessor;
- a field's property: in the head, the property must be trivial (no
  parameters, attributes or `virtual`, the getter exactly `ldarg.0; ldfld F;
  ret` or `ldsfld F; ret`, the setter exactly `ldarg.0; ldarg.1; stfld F; ret`
  or `ldarg.0; stsfld F; ret`, F private and of the property's type, the
  getter as accessible as the field was, the setter that or private), or the
  proof fails. Each `call`/`callvirt` of such an accessor, in every
  assembly, is then read as the `ldfld`/`stfld` it performs (the same size,
  stack effect and NullReferenceException: `callvirt` checks the receiver
  in the caller's frame, as `ldfld` does; only a `call` on null, which C#
  never emits for a receiver that can be null, would throw one frame deeper),
  and the property and accessors are left out of the head's dump;
  `ldflda F; ldfld G` (reading a field of a struct field) is read as
  `ldfld F; ldfld G` on both sides;
- a field's property or `"private"`: the base field becomes private (a
  struct's field only with `"private"`), and the head must give it
  `[SerializeField]` exactly when Unity serialized it
  (public, an instance field neither readonly nor `[NonSerialized]`, not a
  delegate, in a UnityEngine.Object or `[Serializable]` type), and the
  `[FormerlySerializedAs]` a renamed field asks for (a mapping from before I3
  step (d) may still ask for `[LevelDataName]`, which the proof accepts);
- a property adds members to its type, which renumbers the compiler's
  generated names after it: the proof pairs the generated names of the types
  that gain a property as `--generated-names` does (only those: everywhere
  else they must match as they are), and compares a changed type's methods
  and properties in the head's order when the members that are not mapped
  accessors keep their order.

Everything else must be identical in every assembly and configuration. A
constant, a struct's field or a field whose address is used outside its type
(a struct method called on it, `ref`) cannot be proven and stays a field.
Every mapped member must be in the Editor's build of its assembly
(`compare_il.py` also stops on a mapping that names an assembly it does not
build); a player's build may lack one, which is then compiled only for the
Editor (`SourceProof il --player`, which `compare_il.py` passes for the
player configurations).
`SourceProof self-test` and `RenameMembers --self-test` have the accepted and
refused cases. A trial on `eaa18f41` (`Contraption.IsBroken()`,
`Balloon.m_popped` and `BasePart.m_powerConsumption` turned into properties
by hand, 3 entries, `check-accessors` with no refusal) compared 36 assemblies
in the Editor, macOS IL2CPP and iOS IL2CPP configurations with 0 different;
without the `Balloon.m_popped` entry it fails at `SimWorld`'s
`callvirt get_Popped()`. On `da98154f`, `apply --write` of 42 entries (the
`BasePart.IsEnabled()`/`SetEnabled` chain with its 15 overrides, 6 other
getters, 6 `"property"` and 6 `"private"` fields keeping their names) changed
44 files, and the comparison with `--player-define-sets` found 44 assemblies
in 5 configurations, 0 different.

### What the reviewer checks

- `check-accessors` passed on the parent with the same mapping, and the PR
  body shows it, `apply`'s summary and the IL comparison.
- The change does nothing the mapping does not say: no new logic in an
  accessor, no reordering of calls, no other member touched. A change
  `apply` refused and someone wrote by hand gets the closest look.
- Every `[SerializeField]` is one `check-accessors` asked for, every
  `[shape-neutral]` line in `reflection-sites.txt` says why its call cannot
  see a field made private or a property added, every call whose field
  names are written out (or looked up by them) is a `[field-names]` line,
  the "replay keys that change" of `check-accessors` and `apply` are in the
  PR body, and `game-api.txt`
  (namecheck check 33, once it exists) shows the members that changed shape.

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
`Assets/Scripts` (unless `--partial`: then it places only the files the
layout lists and leaves every other file where and as it is, adding a using
where one names a placed type, even in a file with types both inside and
outside a namespace; the later pass over the test and Editor code uses
`namespaces/layout-tests-editor.json`), a partial type split over namespaces, a third-party file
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
`.agents/`, `*.md` and `tools/format/`), the C# that `local-unity-check.sh` sends to the
Editor (`EVAL_SITES`), and the type names Unity keeps in assets: each moved
MonoBehaviour's `m_EditorClassIdentifier` (which a re-save rewrites) and the `typeName` of MethodCaller and EventSender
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
and for which type, and their calls as one sorted list; in an assembly with
few types `Register` calls them itself and they are put in name order there
when they are a straight run, with no branch or exception boundary into it;
a key, with `_` for `-` and `__` for `.` in the assembly's name, is written
for the new name only when its `ldstr` goes to nothing but the key
parameter of Unity's `RegisterFactory(RuntimeTypeHandle, string, IntPtr, int)`
or `RegisterType(RuntimeTypeHandle, string, int)` (followed on the evaluation
stack; a `dup`, any other use or any other overload leaves it as written)
and is exactly the key of the type its method registers; a table array's allocation must be its data's length, then the
lengths are blanked and the offsets recomputed, so a table that grows past
127 bytes compares the same). Top-level types and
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

The rename is made by `RenameMembers move-nested-type`, from the semantic
model of every Editor assembly:

```sh
dotnet tools/format/RenameMembers/bin/Release/net8.0/RenameMembers.dll move-nested-type --root . \
    --type 'RiseAndSwine.Parts.BasePart+PartType' --new LegacyPartType [--unlisted PATH=ASSEMBLY ...] --write
```

It moves the declaration, one tab shallower, to just after the end of the
type that declared it, in the same file, so the head compiles the base's file
list. It rewrites every name bound to the type, in code and in crefs, by the
node it is in: `Outer.Inner` (also through a derived type) becomes `New`,
`Ns.Outer.Inner` becomes `Ns.New`, a bare `Inner` inside the declaring type or
a type derived from it becomes `New`, and a `using` alias keeps its name.
Comments, strings and inactive `#if` code are left alone. It refuses a type it
cannot move as it is (generic, partial, private or protected, a comment or
directive in front of its declaration), the type's own name in `nameof`, a
use qualified by anything but the type's namespace, the old or new name in an
inactive `#if` branch, a declaration that names the type itself (in an
attribute such as `[My(Kind.A)] enum Kind`, its base list or a member; the
moved text is copied as it is, so such a name is moved by hand), and, after
the move, any new error or warning, a rewritten name that does not bind to
the moved type, a moved type that differs in kind, accessibility, attributes
or members, and any other identifier that binds to a different symbol than
before. An attribute on the type moves with it, and the type in another
attribute's arguments or as a generic argument is rewritten like any use.
Its self-test has a case for those two uses and for each refusal except
three safety nets that no case reaches: a qualifier other than the
namespace, a new error or warning, and a moved type that differs from the
old one.
`--unlisted` adds a file the snapshot does not compile yet, such as one a
branch stacked on unmerged work adds.

A trial on `0f5f860b` (`BasePart.PartType` replaced by `LegacyPartType` in 43
files, the enum moved below `BasePart` in `BasePart.cs`, and three message
strings that named it kept as they were) compiled with `compile-check.py`, and
`compare_il.py --player-dag 200000P` found all 36 assemblies identical in the
Editor, macOS IL2CPP and iOS IL2CPP configurations. The same run with the
map's new name misspelt (`LegacyPartTypes`) fails at the first operand that
names the type.

## Splitting a class into partial files (H3g)

H3g splits the large classes into `partial` files (`Contraption.Grid.cs`
beside `Contraption.cs`) before any of their code moves into new types. The
plan is the H3g class-split note (PR #391); the proof and the tools are in
`.agents/notes/implemented/process/2026-12-08-partial-split-proof.md`.

### 1. Split

```sh
dotnet build tools/format/SplitPartial/SplitPartial.csproj -c Release
SP="dotnet tools/format/SplitPartial/bin/Release/net8.0/SplitPartial.dll"
$SP --root . --file Assets/Scripts/Game/Menus/GadgetButton.cs --type RiseAndSwine.Menus.GadgetButton \
    --to Assets/Scripts/Game/Menus/GadgetButton.State.cs \
    --member ButtonUpdate --member UpdateState --member UpdateGadgetState            # check
$SP ... --write                                                                      # edit
```

A `--member` is a member name (every overload) or a name with its parameter
types as written (`Find(int,ref Vector3)`); `--members-from LIST` reads one
per line. The tool moves each member's declaration with its comments and
attributes, byte for byte, into the new file, which gets the original's
usings, namespace and type nesting with the same indentation, `partial` on
each type, the original's encoding mark and line endings, and a `.meta` with a
new random GUID; the original gets `partial` where it lacks it. It moves
methods, properties with bodies, events with accessors, indexers and
operators, and refuses, with the reason:

- fields, field-like events and auto-properties (a backing field is a field):
  the compiler emits fields in the order it reads them, so moving one changes
  the type's layout and what Unity serializes;
- nested types: Unity's MonoScript table lists each file's types, nested ones
  included;
- constructors and finalizers (they stay with the fields);
- a member inside an `#if`, one with directives before it (they, and code an
  `#if` leaves out there, would move unnamed), one whose text opens or closes
  an `#if` or `#region` it does not close or open itself, a file with
  `#define`, a type declared inside an `#if`;
- a new file in another folder (another assembly) or not named
  `<OuterType>.<Part>.cs`, or one that exists;
- a type split from a file not named `<OuterType>.cs` with no such file
  beside it that declares the type: Unity binds a MonoBehaviour or
  ScriptableObject in one file to that file whatever its name, but one in
  several files only to the file named after it. The type's own declaration
  never moves, so a MonoBehaviour stays in the file named after it.

Then regenerate the per-file ratchets: the debt and the `BasePart.PartType`
uses of the moved members now count in the new file.

```sh
dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --write-style-baseline --style-base origin/main
dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --update-snapshots
```

Both ratchets let allowance move between the files that declare parts of the
same partial type as long as the files' total does not grow
(`tools/namecheck/PartialGroups.cs`); any other growth still fails. Type-level
rules count each declaration (`global-type`, `type-name`), so a type with such
debt gets one more hit per part: fix that debt before splitting it.

### 2. Prove

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P --partial-split \
    --base <parent> --head <split> --work /tmp/format-il
```

Both sides compile from the snapshot's source lists, and only the head may
add files to them, so the base must be a commit the snapshot compiles. A
slice stacked on another split that has not merged yet (its parent already
has part files the snapshot lacks) is proved from the last commit the
snapshot compiles, usually the branch point from `main`: the proof then
covers every split since, together.

Every C# file the head adds is compiled into the assembly Unity compiles it
into (see "New files"), sorted into its sources by path.

A slice stacked on another split that has not merged yet is proved against
its own parent, though that parent has part files the compile-input snapshot
does not list: like every file a compared revision has and the snapshot
lacks, they are compiled on both sides, into the assembly Unity's rules give
them (the one of their primary file, in the same folder: a partial type is in
one assembly), and the script prints them. The DAG's file list is checked against the two revisions compared, not
the checkout, so the proof runs from any branch. A head that
deletes a C# file or changes or deletes a script's `.meta` is refused: the
`.meta` holds the GUID prefabs and scenes bind the component by and its
execution order (`LevelManager.cs.meta` sets -190), which the IL does not
show; a new script `.meta` must keep execution order 0 (a `.meta` without the
key has 0, as Unity reads it). `SourceProof il
--partial-split` (`IlLayout`) then compares each assembly with the members of
every type (methods, properties, events) as sets and nested types by name,
because the compiler emits them in the order it reads the files; fields in
order, except in compiler-generated types; top-level types in definition
order; compiler-generated names paired as `--generated-names` does, with the
lambda cache fields of `<>c` (`<>9__12_0`) following their lambdas; assembly
references sorted and factory registrations compared as a sorted list, as
the namespace proof does; the path and line the compiler passes to a Unity
method's `[CallerFilePath]` and `[CallerLineNumber]` parameters (the render
graph's debug names) counted, not compared, but only for a call whose file
path argument is an absolute path to a C# file under `Assets` (the IL cannot
tell a written-out argument from the compiler's, so any other argument, and
every argument to a first-party method, is compared as written); a
MonoBehaviour or ScriptableObject the head declares in several files must
have one named after it, and must stay bound to the file the base binds it
to (a new `Widget.cs` beside the base's only `Widget.Legacy.cs` would take
the binding to a new GUID); and both
MonoScript tables decoded: every file of the base must list the same types in
the head, and a new file only types the base declares. A type keeps its
flags, except the `01000000` the generator gives a type declared in more than
one file, which every entry of a split type must have (every other type of
the game's Editor build has `00000000`; the player builds have no table).
Every body must be identical.

`SourceProof self-test` shows it accepts methods, an event, an iterator and
lambdas moved to a part file that sorts before the main file, and members
reordered in one file; and rejects two fields swapped, a field or an
auto-property moved to a part file, a changed body, a part file that declares
a new type, a type that leaves the file named after it, a split type's entry
without the several-files flag and that flag on a type in one file, a nested
type moved to a part file, and a part file that sorts before
another type's file and moves the split type's definition ahead of it.

## Moving static members (H3g-2)

`compare_il.py --member-moves PLAN` accepts a JSON plan with one source
(`owner`) and one or more targets in the same assembly. For a new static
class give its new file. Omit `file` for an existing class such as `GameData`.

```json
{ "assembly": "Assembly-CSharp", "owner": "RiseAndSwine.Core.WPFMonoBehaviour",
  "helpers": [
    { "type": "RiseAndSwine.Core.SceneObjects", "file": "Assets/Scripts/Game/Core/SceneObjects.cs",
      "statics": [
        { "kind": "field", "old": "s_levelManager", "new": "s_levelManager", "access": "private" },
        { "kind": "property", "old": "levelManager", "new": "LevelManager" },
        { "kind": "method", "old": "ScreenToZ0", "new": "ScreenToZ0" }
      ] }
  ] }
```

`old` and `new` are simple names. Use top-level non-generic classes and
unambiguous methods. A property moves both accessors. List cache and backing
fields separately. Optional `access` sets private, internal or public access
(both accessors for a property). Otherwise the original flags must match.
Both revisions must compile. The proof checks private uses after moving all
members and refuses explicit non-public access for external references.
It rejects constants, virtual, abstract, synchronized and interface methods,
and methods that use compiler-generated closures, iterators or local functions.
Keep these plans separate from owned helpers and `ownerFields`.

A member compiled only for the Editor, such as `GameDataForTests`, gets
`"editorOnly": true`. The proof skips it only when absent on both sides of
a comparison. One-sided absence fails and present members get the full
comparison. Comments (`//` and `/* */`)
and trailing commas are allowed, and the MoveStatics keys `newTypes` and
`moves` are ignored, so one plan can be both the move's input and its proof.

`IlMoves` rehomes definitions in the base and redirects client operands,
including the element method of each generic call. It compares the full IL
dumps, including moved bodies and type attributes. A new target must be a
static class with no extra attributes. Targets may appear in any plan order.

`resets` describes a `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`
method that MoveStatics splits, because each target must reset its own private
cache:

```json
"resets": [ { "old": "ResetStatics", "targets": [ "RiseAndSwine.Core.SceneObjects", "RiseAndSwine.Core.GameData" ] } ]
```

The base's method must be a parameterless void reset that assigns `null` to
moved fields and nothing else. The proof removes it and gives each target a
reset with that target's assignments, in their old order and with the old
attribute; the head must have exactly those methods. Both are compared
instruction by instruction (offsets and short forms ignored). Unity runs the
two resets in no fixed order, so only the order inside each type is kept.

`delete` takes the documentation IDs `MoveStatics` resolves: a method with
or without a parameter list (`M:Owner.Name` or `M:Owner.Name(System.Int32)`),
a generic method (```M:Owner.Name``1(``0)``` or ```M:Owner.Name``1```), a field
(`F:`), a property (`P:`) or an event (`E:`). A method must be ordinary, with
a body, no attributes and no virtual or interface dispatch; entry points,
special methods, Unity messages on Unity objects and vararg methods are
refused. A deleted property or event takes its accessors and its
compiler-generated backing field with it; a field, property or event with an
initializer is refused rather than remove its `.cctor` work. Before removing
any member, the proof checks IL operands in all compared assemblies, including
other deleted bodies. A deleted method's call to another deleted method is
still refused; only self-recursion is allowed. The head must lack the member.
Animation events and serialized bindings live outside IL. Namecheck's
`AnimationChecks` checks event receivers and script curves,
`YamlChecks.CheckSerializedFields` checks serialized fields, and
`BakedLevelOverrides` checks nested level overrides.

Deleted and split methods share the static reflection checks below. The
reset name is the same on every target. Strings naming the original reset
type also fail, as do enumerations of the owner or targets.

The proof refuses any string naming an old member or accessor in either
revision of any compared assembly. Matching is ordinal and case-sensitive, so
the Unity tag `MainCamera` does not name `mainCamera`. This includes qualified names, backtick
arities, `ldstr` (including `nameof`), attribute arguments and parameter
defaults. A string alone cannot identify the type used for reflection, and
exception parameter names can be read back. First change the source in a
separate commit or PR. Replace reflection with direct access, use `nameof`
on an unmoved symbol with a different name, or rename a colliding parameter.

A moved method or accessor must not call `MethodBase.GetCurrentMethod`.
In every compared method, including clients, member lookups and enumerations
on `Type`, `TypeInfo`, `IReflect`, `TypeDelegator` and
`RuntimeReflectionExtensions` must use constant `BindingFlags` without
`IgnoreCase` when the overload takes flags.
For enumeration (including `GetMember`, `FindMembers`, `GetDefaultMembers`,
`Declared*` and plural `GetRuntime*` calls), the proof traces the receiver.
The trace is one hop within the same method: a type token, a local's last
assignment, `GetTypeFromHandle`, `GetTypeInfo`, a cast to `TypeInfo` or
`IReflect` (`castclass`/`isinst`), `Object.GetType()` or a `Type`-typed result
the flow can name (such as an array element). It does not follow
`Type.GetType`, `Assembly.GetType`, `UnderlyingSystemType`, a `Type`-typed
parameter or field, a `Type`-typed local from another method, a `Type`
returned by another method or property (`AsType()`), or a method-group
delegate; review those by hand with the paragraph below.
It refuses a type token for the owner, a type derived from the owner, a move
target or a type derived from a target. A type parameter (`typeof(T)`) is
treated as unknown, so static enumeration through it is refused.
For other runtime receivers it refuses static enumeration when the flags
include `FlattenHierarchy` or the receiver's static type is the owner, a base
class (including `object`) or an interface the owner implements. Overloads
without flags include static members. Instance-only enumeration on an
arbitrary object is allowed.
Taking a moved static method's address with `ldftn` is refused because a
delegate exposes the change through `Method.DeclaringType`.
Review computed names, resource contents and indirect reflection separately.

Both types must have `beforefieldinit` throughout. An explicit static
constructor can run on a method call, so moving the call can change timing.
The destination must start without a `.cctor` and the source must end without
one. A source `.cctor` may move intact to one target only when every non-const
static field moves together and the target has no prior non-const static
fields. This preserves which field accesses require initialization. Only
literal loads (numeric, string or null, including integer literals widened
with `conv.i8` or `conv.u8`) stored directly to moved fields,
then a return, are accepted. Calls and other work could expose timing.
In two .NET console programs, reading `Old.a` on `Old : Base` and reading
the relocated `Scene.a` both printed only `1`. Neither read ran the explicit
static constructor on `Base`, so the proof checks the field's declaring type.
The target must reproduce every instruction in order.

## Moving static members (H3g-2)

`MoveStatics` moves static members from one type to others of the same
namespace and assembly, from a plan such as `moves/h3g-2-scene-objects.json`:

```sh
dotnet build tools/format/MoveStatics/MoveStatics.csproj -c Release
python3 -I tools/format/first_party_files.py > /tmp/first-party.txt
dotnet tools/format/MoveStatics/bin/Release/net8.0/MoveStatics.dll --root . \
    --plan tools/format/moves/h3g-2-scene-objects.json --files-from /tmp/first-party.txt \
    [--write]
```

The plan's `moves` are documentation IDs, old and new, with an optional
`access` (replacing the declaration's modifier, or added where it has none) and `locals` (renames of the moved member's locals, which are not in
the IL); `newTypes` are the static classes to create (file, summary, usings);
`delete` lists members with no use left. The tool:

- moves each declaration with its comments and attributes into the new type
  (a new file with a `.meta` of its own, or before the closing brace of an
  existing type), renamed and with its new accessibility; inside it, a static
  member of the old type's base classes it called by simple name is
  qualified (`UnityEngine.Object.FindObjectsByType`), and uses of the other
  moved members are written by simple name;
- moves a declaration that sits alone in an `#if` block with its `#if` and
  `#endif` (an Editor-only member), and leaves no stray directive behind for
  the member after the block; a block with several members or an `#else` is
  refused;
- writes every other use as `NewType.NewName`, by the symbol it binds to;
  `nameof` of a moved member is refused, since its text would change;
- moves each statement of the old type's `[RuntimeInitializeOnLoadMethod]`
  methods that assigns a moved field into the new type's reset method (made
  from the old one, with its comment and attribute), and deletes an old reset
  left empty;
- rewrites `typeof(Old).GetField("old", ...)` to the new type and name, and
  the `"Old.old"` label beside it, and lists every other string that names a
  moved member;
- refuses an instance member, a field declared with others, a new type in
  another namespace (the simple name would not be in scope at every use), a
  member that does not exist, the deletion of a member still in use in any
  assembly, a move from or to a type with a static constructor or static
  initializers and a moved field with an initializer (a use of the member
  would run another type initializer, or none), and a reset method split
  across several types when one of its statements reads anything (Unity runs
  the new reset methods in no fixed order);
- builds every assembly in reference order, each against the sources of the
  ones it uses, so a use from another assembly is found and rewritten like
  any other (a qualified one keeps its namespace);
- before writing, builds every assembly again from the edited sources: no
  errors, no old or deleted member left, each new member exactly as many uses
  as the old one had (less the ones inside deleted members), and no use of a
  deleted member anywhere. The self-test runs this path, and edits that break
  each of these rules.

Two limits: only the Editor's define set is compiled, so a use in a branch
only a player compiles is neither rewritten nor counted (`compile-check.py`
finds it); and reflection is followed only as `typeof(Old).GetField`,
`GetProperty` or `GetMethod` with a string literal and a literal
`"Old.name"` label in the call around it, not `Type.GetType("Old")`, member
lists, string constants or interpolations, nor in `tools/`. The strings the
tool lists are where a manual sweep starts.

The move is proved with the static rule of the plan proof:
`compare_il.py --player-dag 200000P --member-moves <plan>` reads the same
plan's `owner`, `helpers`, `resets` and `delete`. `dump_differences.py` lists
whatever still differs (nothing when the plan explains every change):

```sh
python3 -I tools/format/dump_differences.py /tmp/move-il
```

`compare_il.py` stops at the first difference of each assembly; the list
names every differing member in every configuration, comparing each member's
lines whole (a field, property or event by its own name). Only the differences
the tool printed as `expected IL difference` may appear: the reset method
that lost the statements of the fields that went elsewhere, a new reset
method, a deleted member, and a method whose reflection by name was rewritten.

## New files

The compile-input snapshot lists the files of the revision it was made from,
and `compare_il.py` compiles the C# files each compared revision has: a head
that adds files, and a base stacked on a branch that has not merged (such as
a PR on another PR's branch), have files the snapshot does not list; a
revision may also lack files it lists, which are left out. Every file a
compared revision has goes to the assembly Unity's rules give it at that
revision, as `tools/ci/unity_assemblies.py` implements them for
`tools/ci/compile-check.py` too: the nearest folder above it with an
`.asmdef` or `.asmref` (matched without case; an `.asmref` must name an
assembly by name or by the GUID of an `.asmdef` under `Assets`; a name or GUID
that resolves to none, such as a package asmdef, is refused), else the
predefined assembly Unity's `EditorBuildRules` (6.7) choose on the
ASCII-lowercased path: `-firstpass` under `Assets/Plugins`, `Standard
Assets`, `Pro Standard Assets` or `iPhone Standard Assets`, `-Editor` under a
folder named `editor` in any case, `-Editor-firstpass` for both, else
Assembly-CSharp. An `Assets/Plugins/Editor` file with no asmdef is
`Assembly-CSharp-Editor-firstpass`, as `EditorBuildRules` says. Two layouts
are refused rather than modelled, naming the file and saying so: an `.asmdef`
directly in `Assets/` (Unity then disables every predefined assembly), and an
`.asmdef` or `.asmref` at or under `Assets/Plugins`, `Assets/Standard Assets`,
`Assets/Pro Standard Assets` or `Assets/iPhone Standard Assets` (Unity puts
custom assemblies beside the Standard Assets firstpass references, and only the
predefined entries get the `Editor`-folder conversion). Modelling those would
mean copying Unity's `AssemblyGraphBuilder`; refusing keeps a false green out.
On the snapshot of `main` at `d9e5144f` the rules give each of the 923 files its
Editor DAG lists the DAG's assembly. Unity compiles no file in a folder it
skips (a name starting with `.` or ending with `~`, or `cvs`) or under the
top-level `StreamingAssets`, `WebGLTemplates` and `WebPlayerTemplates`. The
script prints each file it adds or leaves out, and stops, printing the
`refresh` command to run, when the snapshot's command lines cannot compile a
revision: a file whose assembly the snapshot does not compile (a new asmdef),
a file the snapshot lists in another assembly than the rules give it at that
revision (a stale snapshot, or a live project whose asmdefs differ), or an
assembly with every file deleted. `--split` is stricter: each side's snapshot must list exactly its revision's
files, each in its rules' assembly (in the `--synthesize-split` dry run, a
part's files count as FROM's, whose list the dry run divides).

One compile plan builds both sides, so a head that changes an `.asmdef` or
`.asmref`, a response file or a plugin `.dll` (or its `.meta`, which marks a
source generator or analyzer) under `Assets`, anything under `Packages` or
`ProjectSettings/ProjectSettings.asset` or `ProjectSettings/ProjectVersion.txt`
(the Unity version, which decides the compiler and the engine's reference
assemblies) relative to the base is refused in every mode, with a live
`--unity-project` too. So is either revision that changes them relative to the
revision the compile inputs are from: the snapshot's, or a live project's
`HEAD`, which must have no local changes to them (a file under `Packages` its
DAG compiles is in no source list the script checks, so an embedded package's
new file would otherwise go unseen). With `--unity-project` the DAG is the
Editor's last compile, and its command lines are trusted: the Editor must have
recompiled after the last change to an `.asmdef`, `.asmref`, response file,
plugin or `ProjectSettings` input, because a stale DAG can carry defines the
revision no longer names, which checking each file's assembly does not see.
Which assemblies a player includes comes from the base's asmdefs, with Unity's
`||` define constraints, and includes the runtime Assembly-CSharp-firstpass.
Every assembly the DAG compiles from files under `Assets` is built and
compared, the vendored ones too (see "Proving a pass"). Git paths are read NUL-separated, so a non-ASCII folder name
is not quoted. `--added PATH=ASSEMBLY` is not needed; it stays as an
assertion: the base must not have the file, the head must, and the head must
compile it into `ASSEMBLY`, so a wrong name fails instead of compiling the
file into another assembly. `tools/format/test_compare_il.py` tests the
assignment and the refusals, `tools/ci/test_unity_assemblies.py` the rules.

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
split commit: `compare_il.py --synthesize-split` with `--strings` and
the define sets of `player-defines.txt` (the replay and capture players too), which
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
  file `file` (compare_il.py compiles it into the head build of `assembly`
  and asserts it as `--added` does), and `field` the owner's field that holds it. The head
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
  method. A build checks an entry only where its declaring type is in the
  base or the head: an Editor-only type is in neither player build, so the
  entry does not apply there. Where the type is present, a lookup whose
  method is in neither build is refused. `compare_il.py` refuses one whose
  type is in no compared build at all, once at the end, so a stale lookup
  cannot hide by never applying. The summary lists the lookups it found.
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
to a moved method it calls). The read is accepted only when the method's own
code shows that nothing can run or store in between: no path from the
method's entry to the read, loops included (a call late in one iteration
comes before a read early in the next), passes

- a `call`, `callvirt` (a delegate's `Invoke` too), `newobj`, `calli` or
  `jmp`;
- an `ldsfld`, `ldsflda`, `stsfld` or `box` of a type that has a static
  constructor, is not beforefieldinit or cannot be resolved, or of a member
  of a module with a `<Module>` static constructor (a `[ModuleInitializer]`),
  or an `ldftn` or `ldvirtftn` of a member of such a module;
- an `stfld` or `ldflda` of a field of that name on any object (another
  reference may be the owner), an `stfld` into a struct, or a store through
  an address (`stind.*`, `stobj`, `initobj`, `cpobj`, `cpblk`, `initblk`);
- or any instruction not on the list of those known to run no code and
  store only to the stack, locals, arguments and array elements.

A read in a method that has any exception handler is refused, wherever it
is: a `try`, its `catch` blocks and filters, and a `finally` (including the
one a `foreach` over a disposable enumerator emits) are not modelled, so a
read after code that may have run would use the value captured before it.
Such a method must read the field live. A readonly field gets no exemption
(reflection writes those as well). On the
caller's side the appended value is read right before the call, after the
call's own arguments: a forwarder is exactly `ldarg.0; ldfld helper;
ldarg.1..n; appended; callvirt M; ret`, and a call in the owner or a helper
gets `ldfld F` inserted just before it, so no instruction comes between
that read and the moved method's entry, and a head that reads the field
earlier is a difference.

A read the rule refuses is made live instead: the method appends `"this"`
and reads `owner.F`, which the proof maps from the base's `this.F`
(`ldarg.0; ldfld F` is `ldarg owner; ldfld F`), so it is the same read at
the same point, as many times as before. The plan's `ownerFields` may give
such a field another non-public access so the helper can reach it.

The rule has limits worth stating. It models only the instructions inside
the moved method: another thread or a finalizer that writes an appended
field between the caller's read and the method's read is an explicit
assumption, not something the proof can see. Animation events, `UnityEvent`
method names and names in serialized data are checked by the name checker
(`tools/check.py`) and the Unity check, not by `--member-moves`, which only
sees strings in IL.

Two API consequences are accepted while there are no subclass users.
`ownerFields` may widen a protected field (for example `m_parts` from
`protected` to `protected internal`) so a moved method can read it live, and
moving protected members such as `JointConnection`, `m_jointMap` and
`m_partMap` into an internal helper drops them from the subclass API.
Reflection still needs `NonPublic` and Unity serialization still keys on
`[SerializeField]`, not on the access, so neither changes.

What a call may run is deliberately not followed. Until 2026-12-11 the proof
did follow it ("writer reachability": a call graph over every compared
assembly plus a hand-written list of what corlib and Unity methods call
back into), and four soundness reviews in a row each found callbacks the
list missed: an interface method a corlib base class implements by calling
a game override (`Collection<T>.Add` → `InsertItem`), `Tuple`,
`KeyValuePair` and `Object.ToString`/`GetHashCode` formatting or hashing
their contents, `Exception.ToString` reading the virtual `Message`,
`ReadOnlyCollection<T>` asking the game list it wraps, a private `new`
method hiding the corlib one a call really binds to, reflection writing
readonly fields. Such a list cannot be shown complete, so the proof no
longer needs one. A refusal names the read and each instruction in between
that may run code or store. The summary
lists each accepted read. `compare_il.py` fails unless every configuration
that builds the plan's assembly proved the move there.
`SourceProof self-test member-moves` runs only these cases (`self-test` runs
them with the rest).
