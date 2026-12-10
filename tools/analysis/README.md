# MethodCaller and PullButton inventory

`methodcaller_inventory.py` reads every `.prefab`, `.unity` and `.asset` under
`Assets/` (except `Assets/Tests/**/Fixtures/`) and reports every serialized
`MethodCaller` and `PullButton` reference, grouped by the stored
`(component, method)` pair. It also lists every code call to
`MethodCaller.SetMethod`, every read of `PullButton.methodToCall`, and the
other code that reads `Button.MethodToCall` (tests, `TestSupport` and the
screenshot capture).

The checked-in result is [methodcaller-inventory.txt](methodcaller-inventory.txt).
Regenerate it after an intentional data change:

```sh
python3 tools/analysis/methodcaller_inventory.py --text tools/analysis/methodcaller-inventory.txt
```

Machine-readable output for the migration script or a diff:

```sh
python3 tools/analysis/methodcaller_inventory.py --json /tmp/methodcaller-inventory.json
```

`--strict` prints the cases the migration must resolve and exits non-zero:
a stored pair with no target object, a target component that is not attached,
an unresolved or ambiguous method, a parameter mismatch that is not in
`tools/namecheck/known-methodcallers.txt`, or a non-`nameof` `SetMethod`
name. The current tree has eight such cases on purpose; see the decision note
in `.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md`.

## Structure, not line matching

`unity_yaml.py` is a structural reader for Unity's YAML subset: document
headers, block mappings, block sequences at their key's indentation, flow
mappings (`{fileID: 123, guid: ...}`), quoted and multiline scalars, and block
scalars. It mirrors the document model of
[tools/namecheck/UnityYaml.cs](../namecheck/UnityYaml.cs) and resolves a
serialized object reference to its GameObject path through the Transform
chain. It never decides whether a field is a MethodCaller by matching a line.

`csharp_index.py` is the narrow C# index used for the code half. It is
comment- and string-aware, understands namespaces, nested types, base lists,
method signatures and method bodies, and is deliberately not a compiler; the
authoritative C# model remains Roslyn in [tools/namecheck](../namecheck/).
It exists because the inventory must also run where the .NET SDK is not
installed.

## Tests

```sh
python3 -I -B -m unittest discover -s tools/analysis -p 'test_*.py'
```

`tools/check.py` runs the same discovery as part of the normal pre-commit
checks. The fixtures are temporary and do not touch the checkout.

## Limits

- Prefab-instance `m_Modifications` are reported if they override
  `methodToCall` or `callObject`, but the current data has none; the tool does
  not merge prefab overrides into an instance's effective value.
- Only `Assets/Scripts/**/*.cs` is indexed. Package scripts and precompiled
  assemblies have no source here.
- The code part follows the syntax the repository uses today. A call inside an
  interpolated string hole is treated as part of the string, and an expression
  whose declared type is not visible is reported as `?`.
- A stripped prefab object inside a scene is shown as a placeholder path unless
  its source-prefab path can be resolved; the current data has no stripped
  target object.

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
