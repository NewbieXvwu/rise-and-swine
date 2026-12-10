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
