# Structural readers

`unity_yaml.py` is a structural reader for Unity's YAML subset: document
headers, block mappings, block sequences at their key's indentation, flow
mappings (`{fileID: 123, guid: ...}`), quoted and multiline scalars, and block
scalars. It mirrors the document model of
[tools/namecheck/UnityYaml.cs](../namecheck/UnityYaml.cs) and resolves a
serialized object reference to its GameObject path through the Transform
chain. `csharp_index.py` is a narrow, comment- and string-aware C# index
(namespaces, nested types, base lists, method signatures and bodies); it is
deliberately not a compiler, and the authoritative C# model remains Roslyn in
[tools/namecheck](../namecheck/). Both run where the .NET SDK is not installed
(`tools/ci/affected.py`, `tools/ci/unity_audio.py`, the namespace pass).

They were written for the MethodCaller inventory of the typed method calls
(`.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md`),
whose tool, `--verify` and manifests were removed with `MethodCaller` itself;
they are in the git history.

# Part IDs in assets (I2-7b)

`part_id_assets.py` rewrites the part integers that Unity YAML still stores
(`LegacyPartType` fields of prefabs, scenes, ScriptableObject assets and the
baked levels' prefab overrides) into the `ResourceId` form of their new
fields, through `tools/namecheck/expected/legacy-part-ids.txt`. Which paths
hold a part integer comes from the name checker
(`NameCheck --serialized-part-fields`, Roslyn), not from field names; the
YAML is parsed with `unity_yaml.py`. Without `--write` it is a dry run that
prints the inventory; it refuses unknown integers, `Unknown` where a field
does not allow None, and any value it cannot place, and then writes
nothing. A second run changes nothing. Plan and inventory: the "I2-7b 修订"
section of `.agents/notes/proposed/architecture/2026-12-05-resource-ids.md`.

```sh
python3 -I tools/analysis/part_id_assets.py            # dry run over this checkout
python3 -I tools/analysis/part_id_assets.py --write    # rewrite (I2-7b's mechanical commit)
```

# Assembly split (H4d)

`AssemblySplit/` measures how `Assembly-CSharp` splits into
`RiseAndSwine.Game`, `RiseAndSwine.Desktop`, `RiseAndSwine.ThirdParty.E2d` and
`RiseAndSwine.ThirdParty.MentalTools` (next to the existing
`RiseAndSwine.Messages` and `RiseAndSwine.Modding`), with Roslyn's semantic
model over Unity's own compiler inputs (a compile-input snapshot, see
[tools/format/README.md](../format/README.md#inputs-compile-input-snapshots)).
Files are placed by the namespace pass's layout
(`tools/format/namespaces/layout.json`) before the pass and by their folder
after it. The plan and the cuts are in
`.agents/notes/proposed/architecture/2026-12-05-assembly-split.md`.

```sh
dotnet build tools/analysis/AssemblySplit/AssemblySplit.csproj -c Release
SPLIT="dotnet tools/analysis/AssemblySplit/bin/Release/net8.0/AssemblySplit.dll"
$SPLIT graph   --root . --player-dag 200000P [--detail]   # every edge, the cycle edges with file:line
$SPLIT compile --root . --player-dag 200000P              # each planned assembly compiled alone; must print "no errors"
$SPLIT runtime --root .                                   # Type.GetType/Assembly lookups, "Assembly-CSharp" strings, component name clashes
$SPLIT sites   --root . --out sites.json                  # what the split step rewrites in C# (tools/format/assembly_split.py reads it)
```

`compile` gives each planned assembly exactly the references its asmdef
declares: `AssemblySplit/plan.json`, or, once a tracked `.asmdef` of that name
exists, the file itself (a difference from `plan.json` is printed). An
assembly Unity compiles from an asmdef (a `.ref.dll` in Assembly-CSharp's
response file) is given only when named; engine modules, the class library
and auto-referenced precompiled DLLs always are, as Unity does. So a missing
package reference is an error here, as it would be in Unity. `graph`'s list
of package assemblies includes the assemblies of base types and interfaces
and is an upper bound; `compile` decides.

`--place FILE.cs=ASSEMBLY` measures a proposed move before it is made, and
`--define SYMBOL` adds a scripting define to the player configurations
(`DEVELOPMENT_BUILD` for the capture build, `RS_PLAYER_REPLAY` for
`MacReplayBuild`). `compile` is the gate before the asmdef PR:
`tools/ci/compile-check.py` cannot compile an assembly Unity has not compiled
once. It runs only while Unity still compiles an `Assembly-CSharp`; after the
split the compiler enforces the graph. A planned assembly that is already
split out (the two third-party assemblies, H4f) has no sources left in
`Assembly-CSharp`; `compile` uses Unity's own compilation of it from the
snapshot, which the others then reference.

`--plan JSON` reads another plan than `plan.json`. `plan-2a.json` is H5 step
2a's (`docs/plans/phase-h5.md`): the split plus `RiseAndSwine.SpineBake`,
`RiseAndSwine.Replay` and `RiseAndSwine.TestSupport` out of Game. A planned
assembly whose folder is inside Game's or Desktop's takes that folder, as its
asmdef will; the files that change folder are placed by hand:

```sh
$SPLIT graph --root . --player-dag 200000P --plan tools/analysis/AssemblySplit/plan-2a.json \
    --place PhysicsReplay.cs=RiseAndSwine.Replay --place ReplayFixture.cs=RiseAndSwine.Game
```

Its `NOT ALLOWED` edges are the cuts each move makes first; its internal
members are what `InternalsVisibleTo` must open. Like the rest of the tool it
reads `Assembly-CSharp`, so it measures the moves only until the H4d split
lands; the first move after it needs a source-assembly option first.

# Find inventory (H5 step 3a)

`FindClassifier/` lists every `Transform.Find` and `GameObject.Find` call in
game code (`Assets/Scripts/Game`) with the hazards it found for turning the
call into a serialized reference: what someone migrating a subsystem's
lookups by hand (see [the H5 plan](../../docs/plans/phase-h5.md), 3a) has to
check first. **A site without a hazard is not proven safe**; the report's
first section says what the tool does not see. The directory keeps its name
from when it tried to prove sites safe to migrate by tool, which was
rejected (`.agents/notes/rejected/architecture/2026-12-11-static-find-auto-migration.md`).

The call sites, their receivers and what the code does at run time come from
Roslyn, bound against the name checker's Unity stub
(`tools/namecheck/StyleUnityApi.cs`). Changes to the hierarchy in run-time
code (re-parent, rename, destroy, reorder, deactivate) are tied to the sites
they can reach by the component the changed object carries and by the
prefabs and scenes it can come from (`Origins.cs`); a change in another type
that neither bounds is listed once, by folder, rather than on every site.
Prefabs and scenes are read with the name checker's YAML reader
(`tools/namecheck/UnityYaml.cs`) and resolved into GameObject hierarchies,
nested prefab instances of the baked levels included. Neither needs Unity.
The decision note is
`.agents/notes/proposed/architecture/2026-12-10-transform-find-classifier.md`.

```sh
dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- inventory --root . --out docs/reports/find-inventory.md
dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- self-test
```

The report ([docs/reports/find-inventory.md](../../docs/reports/find-inventory.md))
is a snapshot; regenerate it before migrating a subsystem's lookups.
`inventory` exits with 1 when a prefab or scene could not be read.
The self-test runs the tool on a fixture repository whose Find calls carry
their expected first hazard, or `none`, in an `// expect:` comment.

# Game API inventory (H5 step 4)

`GameApi/` lists the public and protected surface of the game's code
(`Assets/Scripts/Game`) by subsystem folder, for the step that adds a Game
API snapshot and reshapes Game's names, properties and fields
([the H5 plan](../../docs/plans/phase-h5.md), step 4; decision note
`.agents/notes/proposed/architecture/2026-12-11-game-api-shaping.md`). For
each type and member it records how far its uses reach (its own type, its
folder, another game folder, or code that is not in `RiseAndSwine.Game` once
H4d S and step 2a are done: Desktop, the Editor assembly, the tests and the
infrastructure 2a moves out; a file 2a moves out on its own, such as
`Core/PhysicsReplay.cs`, uses its old folder from outside) and what binds its name: Unity messages and
serialized fields, serializers, level data, assets, animation, reflection and
test strings, script GUIDs, overrides of members declared outside Game.

Every assembly is bound with Unity's own compiler inputs (a compile-input
snapshot, as `AssemblySplit` and `RenameMembers` read them), so a use from
the Editor assembly binds as Unity binds it; the macOS player's compilation
says what is Editor-only. What data names comes from the rename tool's
guards (`tools/format/RenameMembers/NameGuards.cs`, `ReflectionUses.cs`) and
the name checker's lookups (`Program.CheckAll`), compiled into the tool, not
copied: namecheck must pass first.

```sh
dotnet run --project tools/analysis/GameApi/GameApi.csproj -c Release -- inventory --root . --out docs/reports/game-api-inventory.md [--members FILE.tsv]
dotnet run --project tools/analysis/GameApi/GameApi.csproj -c Release -- self-test
```

The report ([docs/reports/game-api-inventory.md](../../docs/reports/game-api-inventory.md))
is a snapshot; its first section says what it does not see. The tool warns
when the compile-input snapshot is of another revision than the checkout's
`HEAD`: the code is still the checkout's, but a file added, removed or moved
since, or a changed `.asmdef`, needs a new snapshot. `--members` writes one
tab-separated line per type and member for the PRs that act on it. The self-test runs the inventory on a fixture of a game assembly, an
Editor assembly that references it and a test assembly that only names it
in strings.
