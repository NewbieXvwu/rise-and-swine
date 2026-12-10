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

# Find classifier (H5 step 3a)

`FindClassifier/` lists every `Transform.Find` and `GameObject.Find` call in
game code (`Assets/Scripts/Game`) and sorts it into the classes of
[the H5 plan](../../docs/plans/phase-h5.md) (3a): Auto, when the site can
become a serialized reference with nothing changing, or Manual, with every
reason it cannot be proven. The call sites, their receivers and what the code
does at run time come from Roslyn, bound against the name checker's Unity
stub (`tools/namecheck/StyleUnityApi.cs`). Every change to the hierarchy in
run-time code (re-parent, rename, destroy, reorder, deactivate) is checked
against every site, bounded by the component the changed object carries and
by the prefabs and scenes it can come from (`Origins.cs`); a change it cannot
bound counts for every site. Prefabs and scenes are read with
the name checker's YAML reader (`tools/namecheck/UnityYaml.cs`) and resolved
into GameObject hierarchies, nested prefab instances of the baked levels
included. Neither needs Unity. The decision note is
`.agents/notes/proposed/architecture/2026-12-10-transform-find-classifier.md`.

```sh
dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- classify --root . --out docs/reports/find-classification.md
dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- rewrite --root . [--dry-run] Online/
dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- check-migrations --root .
dotnet run --project tools/analysis/FindClassifier/FindClassifier.csproj -c Release -- self-test
```

The report ([docs/reports/find-classification.md](../../docs/reports/find-classification.md))
is a snapshot; regenerate it before planning or reviewing a migration batch.
`classify` exits with 1 when a prefab or scene could not be read.
The self-test classifies a fixture repository whose Find calls carry the
expected class or first reason in an `// expect:` comment.

`rewrite` is the source side of a migration batch: each selected site (a
site as the report writes it, `Online/LeaderboardEntry.cs:19:41`, which must
be Auto, or a file or folder prefix under `Assets/Scripts/Game/`, which takes
its Auto sites) becomes a `[FormerFindPath(path)] [SerializeField] private`
field and the call is replaced by it. It refuses the whole batch, writing
nothing, for a Manual site, a kind it does not handle yet (`GameObject.Find`,
chains, including a Find whose result another Find searches through
`.gameObject.transform`, a script a scene uses), a field name it cannot
choose without a clash, or a rewritten file that binds with a new compiler
error. It prints the batch's table for the PR description and adds the
fields to the manifest `Assets/Tests/NameGuards/FindMigrations.txt`. The
prefabs are then written in Unity by `FindMigration.Apply`
(`Assets/Editor/FindMigration.cs`) and checked by the name guard
`FindMigrationTests`, which also compares the fields with the manifest.

`check-migrations`, which `tools/check.py` runs, is what the Unity side
cannot see: the fields marked `[FormerFindPath]` must be exactly the
manifest's lines and keep the field contract, and every scene and prefab
instance of a migrated script (read from the YAML, as the classifier
resolves them) must not override the field, nor rename, remove or shadow an
object on its path; a scene object with the script is an error. With no
marked field and an empty manifest it only parses the scripts, in well under
a second. The decision note is
`.agents/notes/proposed/architecture/2026-12-10-transform-find-migration-tool.md`.
