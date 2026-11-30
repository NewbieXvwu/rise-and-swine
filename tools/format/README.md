# Formatter passes

Tools for the Phase H mechanical rewrites (`docs/plans/phase-h.md`, H1 and
H2): run one pass over the first-party C# and prove it changed only what it
was allowed to. Each pass lands as its own commit, recorded in
`.git-blame-ignore-revs` by a follow-up commit.

| File | What it does |
|---|---|
| `first_party_files.py` | Lists the tracked C# the passes may touch. `--excluded` lists the rest with the reason: vendored code, as marked in `/.editorconfig`, and generated files. |
| `run_format.py` | Builds a temporary SDK project per Unity assembly from the Bee compiler response files and runs `dotnet format` on it with `--include` set to the first-party files. |
| `SourceProof/` | `tokens`: compares two checkouts token by token. `il`: compares two builds of an assembly. `generated`, `symbols`: helpers for the scripts. `self-test`: runs both proofs on cases they must accept or reject (CI runs it). |
| `DelegateRewrite/` | The H1.4 rewrite: `x = (T)Delegate.Combine(x, h);` → `x += h;` (Remove: `-=`) where the semantic model shows the IL is the same; lists every site it leaves and why. `--self-test` (CI runs it). |
| `RenameLocals/` | H2: renames local variables from a mapping file with the semantic model, refusing anything unsafe; `list` writes a mapping to start from. `--self-test` (CI runs it). See "Renaming locals (H2)". |
| `SourceProof paths` | H4: compares what one method does on every path in two builds, for control-flow rewrites whose IL differs. See "Control-flow rewrites (H4)". |
| `RenameMembers/` | H3/H4: renames properties, fields, methods and events from a mapping file across every assembly Unity compiles, by the symbol each identifier binds to, refusing anything unsafe. `--self-test` (CI runs it). See "Renaming members". |
| `renames/` | The H2 local and H3/H4 member mapping files, one per slice, kept as the input of each rename commit. |
| `snapshot_inputs.py` | Makes, finds and prunes compile-input snapshots, so the tools never need the integration worktree. See "Inputs". |
| `compare_il.py` | Compiles two revisions with the exact `csc` command and response files Unity used and runs `SourceProof il` on each assembly. |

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
python3 -I tools/format/snapshot_inputs.py create --rev origin/main   # needs the integration worktree parked there
python3 -I tools/format/snapshot_inputs.py list
python3 -I tools/format/snapshot_inputs.py prune --keep 5             # ~70 MB each
```

`create` refuses unless the worktree is at that revision's trees with no local
changes there and its Editor DAG compiles exactly the revision's tracked C#
files under `Assets`. Sources are not in a snapshot: they come from your
checkout.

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

## Renaming members

A member rename (`docs/plans/phase-h.md`, H3 names and the H4 WPF cache
migration) changes a declaration and every use of it, in every assembly
that can see it: Assembly-CSharp's members are used by Assembly-CSharp-Editor
too. Check the "Names are data" lists in `AGENTS.md` first; a member that data
names by string needs its guard (`[LevelDataName]`, `[FormerlySerializedAs]`)
in the same PR, and the tool does not know about data.

### 1. Write the mapping

`tools/format/renames/<slice>.json` names each member by its documentation
comment ID, as Roslyn writes it, and the assembly that declares it:

```json
[
  { "assembly": "Assembly-CSharp", "member": "P:WPFMonoBehaviour.rigidbody", "new": "CachedRigidbody" }
]
```

`P:` is a property, `F:` a field, `E:` an event, `M:` a method
(`M:Type.Method(System.Int32)`; nested types and namespaces joined with `.`).

### 2. Apply it

```sh
dotnet build tools/format/RenameMembers/RenameMembers.csproj -c Release
RM="dotnet tools/format/RenameMembers/bin/Release/net8.0/RenameMembers.dll"
$RM apply --root . --mapping tools/format/renames/<slice>.json          # check
$RM apply --root . --mapping tools/format/renames/<slice>.json --write  # edit
```

Every Editor response file of the snapshot is a project, and a reference to
another response file's assembly becomes a reference to that project, so
the semantic model is Unity's for every file. `apply` renames the
declaration and every identifier and cref bound to the member, never
comments, strings or other symbols with the same name, and drops a `new`
modifier that hides nothing after the rename (CS0109). It writes nothing
unless every rename passes, and refuses, with the reason:

- a member that is virtual, abstract, an override or an interface
  implementation, or not declared in source of that assembly;
- a new name that a member of the type, its base types or any derived type
  already has, or that a local, parameter or member would collide with where
  the member is used;
- a use that binds to candidates only, or in `nameof` (its spelling is a
  string then);
- the old name in an inactive `#if` branch of any file (check it by hand
  with that branch active);
- any result that does not compile, has a warning it did not have, or in
  which any identifier, in any file of any assembly, binds to a different
  symbol than before other than the renamed member under its new name.

### 3. Commit, prove, record

The same three commits as for locals: the mapping, the tool output
(`--write`, nothing else), then the output commit's hash in
`.git-blame-ignore-revs`. Prove the output commit against its parent:

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P \
    --member-renames tools/format/renames/<slice>.json \
    --base <parent> --head <output> --work /tmp/format-il
```

`--member-renames` dumps the base with every definition of and reference to
a renamed member written under its new name (a property with its
`get_`/`set_` methods, an event with its accessors); the head is dumped as
it is. The IL must then be identical in every assembly: the rename is the
only difference allowed, and a use the rename missed, a different name or
any other change still differs.

## Control-flow rewrites (H4)

Replacing a `goto` with structured statements changes the IL, so the IL
comparison cannot prove it alone. `compare_il.py --paths TYPE::METHOD`
leaves that method's body out of the IL comparison (its declaration is still
compared, and every other method must stay identical) and compares its paths
with `SourceProof paths` in every configuration instead:

```sh
python3 -I tools/format/compare_il.py --player-dag 200000P \
    --paths "CakeRaceComplete::OnAnimationEvent" \
    --base <parent> --head <rewrite> --work /tmp/format-il
```

An iterator or async method changes in its state machine, so name its
`MoveNext` (`"CoroutineRunner/<DeltaAction>d__9::MoveNext"`; the dump of
`SourceProof il --dump` shows the generated names). `SourceProof paths
--print` lists the paths of both builds.

`paths` executes the body symbolically from its first instruction. Locals,
arguments and the stack hold symbolic values, so storing the value a local
already has, or reaching the same code by another jump, changes nothing.
Observable effects are events, in order:

- every call with its symbolic arguments (a `Random` draw is a call); an
  argument passed by address (`ref`/`out`/`in`, or a struct method's
  receiver) is written with the value of the location before the call, and
  the location holds a fresh value after it;
- every store to a field, static field, array element or through an
  address, `return` and `throw`;
- everything that may throw: array element access, array length, integer
  division and remainder, checked arithmetic and conversions, field access
  through an object other than `this`, casts and unboxing;
- the first access on a path to a static member of a type that has a static
  constructor (or cannot be resolved), which may run it.

A field is named with its declaring type, its type and their assemblies, so
a hidden base class field is a different field; a value read from a field,
an array or a static is named with the number of events before it, because a
call may change it, except the fields of a compiler-generated state machine
read through `this`, which only `MoveNext` writes until their address is
passed to a call. Strings are written JSON-quoted. Every conditional branch
and `switch` adds an assumption: a comparison in a canonical form (integer
`<=` is `!(b < a)`; floating-point comparisons keep their ordered and
unordered forms apart, so NaN still differs) and whether it held. A
condition the path already knows, or one decided by known constants, takes
only the branch it allows, so a condition evaluated twice is one condition.
A path is its sorted assumptions and its events; both builds must have the
same paths. Only loop-free code is proved: a path that reaches an
instruction twice makes the result "unproven", a failure. Exception handlers
and unknown opcodes stop the proof with a message. `--paths` leaves the body
out of Assembly-CSharp's IL comparison only, where the paths are proved.

`SourceProof self-test` shows it accepts a `goto` to a shared tail written
as `break`/`default`, a tail shared by two cases written as a check after the
switch, a dropped store of a value a local already has, and an
iterator's two exits merged with a repeated condition evaluated once, and
rejects such a check admitting another case, a `Random` draw moved before the call it followed or added to one
path, a case falling into another case's code, a changed comparison, and a
call dropped from one path. It also rejects the counterexamples of the
review of #104, each a pair that behaves differently: a different value
passed by `ref`, a value read before a `ref` call used after it, an argument
read after it was assigned, a struct method called on a different value, an
iterator local changed through `ref`, an array access and a division
swapped, field reads through two objects swapped, static fields of two types
with static constructors read in another order, a cast and a call swapped, a
hidden base class field read instead of the derived one, and string
arguments split differently; and it fails any method with a loop, even an
unchanged one.
