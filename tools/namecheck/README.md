# Name checker

`Namecheck` is a .NET 8 console app that verifies the names stored in data and
Unity YAML still exist in the C# code. Those names are looked up by string at
run time, so a rename compiles but silently breaks the game. See "Names are
data" in `AGENTS.md`.

`python3 -I tools/check.py` runs it when `dotnet` is available and prints
`Namecheck skipped: dotnet was not found...` when it is not. CI always installs
.NET 8, so a pull request is always checked.

The C# is parsed with Roslyn syntax trees, not regexes. Most checks need no
semantic model or Unity references: the game does not compile outside Unity,
and the checker only needs declared names and types. The audio-output guard is
the exception: it compiles the scripts with a minimal `UnityEngine` stub so
Roslyn binds `AudioSource` and `AudioListener` members. The binary and YAML
readers live in the same app so there is one type model.

## What is checked

### 1. `ObjectDeserializer` level data

`Assets/BundledAssets/**/*_data.bytes` (277 files) contain `LevelLoader` binary
streams. Some objects have a `PrefabOverrides` payload: a length-prefixed UTF-8
copy of the text format `ObjectDeserializer.ObjectReader` reads. The checker
finds those payloads, parses them with the same indentation and property rules
as `ObjectDeserializer`, and verifies every name assigned with
`GetField`/`GetProperty`:

- the component class exists and is a `Component` (`ObjectDeserializer` also
  logs an error at run time when it cannot resolve one; no level needs a
  known exception for this);
- scalar, string, enum, object-reference and bounds names resolve;
- generic/struct blocks recurse into the declared field type;
- arrays recurse into their element type, including `List<T>` and `T[]`;
- `AnimationCurve` recurses into its keyframes;
- the hand-written aliases are mirrored: `time`/`inSlope`/`outSlope` on
  `Keyframe`, `m_IsKinematic`, `orthographic size`, `m_BackGroundColor`,
  `m_Center`/`m_Size`, and Transform's `m_Local*`;
- the deserializer's hard-coded ignore list is exempt (`m_Name`, `m_Script`,
  `m_GameObject`, `m_Mass`, ...);
- a value of a type `ObjectDeserializer` does not read, and an object-level
  block that is neither a component nor a child object, are reported: the
  reader logs an error and ignores them, and no shipped level has one;
- a renamed member is found by its old name in `[LevelDataName("...")]`, in
  `ObjectDeserializer`'s order: current field, current property, aliased
  field, aliased property with a setter. `Generic`/struct, array and
  `AnimationCurve` blocks, including the elements inside them, only go to
  fields. The aliases are read from the same syntax model, but only this
  check uses them; the Unity YAML check (6) reads `[FormerlySerializedAs]`.

An attribute counts when Roslyn binds it to the game's
`LevelDataNameAttribute` (a compilation of the scripts with only corlib
referenced is enough for that), so `[global::LevelDataName]` and a `using`
alias count and `[Other.LevelDataName]` does not. Every `[LevelDataName]`
must be a string literal and is rejected when it is
empty or repeated, names the member itself, is on a static or `const` member,
an indexer or a property without a `set`/`init` accessor (or targets a
property's backing field with `[field: ...]`), names something the
deserializer handles itself (its ignore list, `m_Enabled`), or would set a
name in `known-unresolved.txt`, which the game has always dropped. On every
class and struct, the members `GetFields`/`GetProperties` return there are
checked together: its own and those of its base classes that are not
`private` (`private protected` ones are returned), no `const`, and for
properties only the most derived declaration: an override, or a redeclaration
with the same type, hides the base property together with its attributes.
Types are compared by the symbol Roslyn binds them to (`System.Single` and a
`using` alias of it are `float`). Unity's types do not bind without its
assemblies: two of them count as the same only when written the same way in
the same scope (the same usings and namespaces) or both from `global::`, and
when the checker cannot tell whether a redeclaration with an alias hides the
base property (`UnityEngine.UI.Image` and `UnityEngine.UIElements.Image`, or
`Image` under different usings) it reports the pair. As in Mono's
`property_equal`, a redeclaration that shares no accessor kind with the base
property hides it by name alone. A base property's `private set` is not
returned on a derived type, so the property is read-only there. An alias
another member's current name shadows is dead, because the current name is
found first; an alias two members share is ambiguous; an alias on a base
property that an override or redeclaration hides without repeating it is lost
on that type; an alias on a base property whose set accessor is private cannot
be set on a derived type.
`known-unresolved.txt` is matched by the component's short name, as
`ObjectDeserializer` matches it, so moving a class into a namespace keeps the
rule. Members Unity
declares (`Component.name`, `Behaviour.enabled`) are not in the model; the
EditMode test `Assets/Tests/LevelData/LevelDataNameTests.cs` checks aliases
against them with Unity's reflection, and loads every shipped level's
`TimeChallenge` limit through the alias.

The reflection rules are mirrored too: a private field declared in a base
class is not found by `GetField(Instance|Public|NonPublic)`, but public and
protected inherited members are. `ObjectDeserializer` silently continues when
a name does not resolve; those existing mismatches are recorded in
`known-unresolved.txt` instead of being "fixed" in the checker.

`String` has a quirk: its branch reads and discards one extra line. The data
contains a dummy line after every string, and the checker skips the same line.
This is why the format must be mirrored rather than parsed as a generic tree.

Other `.bytes` files (localization XML, `guisystem` tables, menu-contraption
XML, JSON config) are not `ObjectDeserializer` payloads and are not parsed by
this check.

### 2. `MethodCaller`

Every serialized `MethodCaller` mapping (`m_targetComponent`, `m_methodToInvoke`,
`m_parameters`) must name a component class that exists, and a public method
that `Type.GetMethod(name)` can resolve. An overload with a different signature
would throw `AmbiguousMatchException`, so that is an error. Stored parameter
counts and type names must match the method.

`MethodCaller.PrepareCall` rewrites `m_parameters` from the method, so some
current prefabs store stale extra parameters that are harmless today. Those are
listed in `known-methodcallers.txt`; a *new* stale entry fails.

### 3. `PullButton.methodToCall`

For each `PullButton`, `callObject` is resolved in the same YAML file, and at
least one script on that object must have a method with the `methodToCall` name
that `SendMessage` could call (including private methods).

`DraggableButton` calls the public method `methodToInvoke` of the component
`targetComponent` with `GetComponent(string)` and `GetMethod`, as
`MethodCaller` does, and passes `messageParameter` when the method's first
parameter is a string and nothing otherwise. A stored pair must name a
component and exactly one public method that takes no parameter or one
string; both empty means no call (every shipped `DraggableButton` stores
none today).

### 4. `EventSender` events

Buttons store the event they send as `EventProperty.m_eventType`, the integer
value of the `EventProperty.EventType` enum (`None = 0`, `UI = 1`,
`TimeBombExplode = 2`). Every stored value must be a value of the enum. A `UI`
event sends `UIEvent.Type` parsed from the first parameter's `stringValue`
(`Enum.Parse`, so a number or a name), which must be a defined value.

Because the numbers are data, the name/number pairs of both enums are
snapshotted in `expected/event-enums.txt` (see below), so reordering,
inserting or renumbering a member fails until the snapshot is updated
deliberately. Values are evaluated like the compiler does (implicit values
count up from the previous one) in the enum's underlying type; an initializer
that is not a number, or a value out of range, is reported.

Both enums are found from the declared types of `EventSender`'s members
(`m_event.m_eventType` and `UIEventType`), resolved through the file's
`using` directives, and the snapshot labels them by role (`event`,
`ui-event`). Event classes are not looked up by name any more, so `UIEvent`
and `TimeBombExplodeEvent` can be moved into a namespace or renamed.

### 5. String names and save keys

Every call with a string literal is collected and compared with a checked-in
snapshot:

| File | Collected names |
|---|---|
| `expected/send-messages.txt` | `SendMessage`, `SendMessageUpwards`, `BroadcastMessage` (empty: the game sends typed messages with `MessageDispatch`; only `PullButton`'s data-driven name is left, see 3) |
| `expected/invokes.txt` | `Invoke`, `CancelInvoke`, `StartCoroutine(string)` |
| `expected/playerprefs.txt` | `PlayerPrefs` keys |
| `expected/gameprogress.txt` | `GameProgress` get/set/has/delete keys, as key patterns (see below), and the members of every enum a key is built from |
| `expected/usersettings.txt` | `UserSettings` (`Settings.xml`) keys, as key patterns |
| `expected/xml-names.txt` | `Settings.xml` element/attribute names |
| `expected/wpf-names.txt` | `WPFPrefs` path/format names, and the XML shape `XmlSerializer` gives each `new XmlSerializer(typeof(T))` type as element paths with `@` before an attribute (`ContraptionDataset/ContraptionDatasetList/ContraptionDatasetUnit@partType`). XmlSerializer's rules are mirrored: public members only, `[XmlIgnore]`, the names in `[XmlRoot]`/`[XmlElement]`/`[XmlAttribute]`/`[XmlArray]`/`[XmlArrayItem]`, otherwise the member name, and list items named after their type; members a type inherits from a base class of the game come first, as XmlSerializer writes them. An `XmlSerializer` created for a type parameter (`typeof(T)` in a generic factory) is reported, because the types it writes cannot be snapshotted. Dropping `[XmlAttribute]` turns `@partType` into `/partType` and fails |
| `expected/event-enums.txt` | `EventProperty.EventType` (`event`) and `UIEvent.Type` (`ui-event`) members as `Name = number`, because prefabs store the numbers (see 4) |
| `expected/part-types.txt` | `BasePart.PartType` members as `Name = number`, because contraption XML stores `partType` as the number |

Adding or removing a name changes the set and fails the check, so the snapshot
diff is reviewed. Message and coroutine names must also have a method with that
name somewhere. `nameof(...)` is compiler-checked and is deliberately not
snapshotted.

Most categories collect string literals only; a name built with string
concatenation or an interpolated string is not in their snapshot. `PlayerPrefs`
keys are also resolved through `const string` fields (`Const` in the same or an
outer type, or `Type.Const`), so `PlayerPrefs.GetString(HatchManager.InstallIdKey)`
is in the snapshot.

Save keys (`gameprogress`, `usersettings`) are collected as patterns. The first
argument is followed through constants, `+`, `string.Format`, interpolated
strings, the initializer and assignments of a local or of a non-serialized
field of the same class, and the return values of a game method that builds the
key (`LootCrateSlot.GetSlotIdentifier(index)` is `LootCrateSlot_{}`). Literal text is kept,
a value the checker cannot know (a level name, an index, a parameter) becomes
`{}`, and an enum value becomes `{Type}`, because its `ToString()` is the member
name. So `levelName + "_part_" + part.ToString()` is
`{}_part_{BasePart.PartType}`, and every member of `BasePart.PartType` is listed
as `enum BasePart.PartType: Name`: renaming a member changes the keys of that
family and fails the check. A pattern that is only `{}` is not collected, and
parameters are not followed into the caller.

### 6. Unity YAML serialized fields

For every `MonoBehaviour` in `.prefab`, `.unity` and `.asset` files, `m_Script`
GUID is mapped to the script file via its `.cs.meta`, and every serialized key
is checked against the class and its base classes. `[FormerlySerializedAs]` is
accepted, private fields need `[SerializeField]`,
and `[NonSerialized]` fields are rejected. Nested `[Serializable]` classes are
recursed into, including `List<T>` elements.

Unity's own header keys (`m_ObjectHideFlags`, `m_CorrespondingSourceObject`,
`m_PrefabInstance`, `m_PrefabAsset`, `m_GameObject`, `m_Enabled`,
`m_EditorHideFlags`, `m_Script`, `m_Name`, `m_EditorClassIdentifier`,
`serializedVersion`) are exempt. Unity engine fields (Vector3 x/y/z and so on)
are not modelled; recursion stops at them.

### 7. Save folder

Game code must reach the save folder through `WPFPrefs.PersistentDataPath`; a
direct `Application.persistentDataPath` anywhere else in `Assets/Scripts` fails.
A macOS player's `persistentDataPath` switches to
`~/Library/Application Support/<company>/<product>` when that folder exists,
which only the Editor creates, so the property pins the bundle identifier
folder there.

### 8. Physics scene queries

Game code in `Assets/Scripts/Assembly-CSharp` calls `GamePhysics` for
raycasts, shape casts, overlaps and `Check*` queries, never `Physics` directly
(`GamePhysics.cs` and `PhysicsReplay.cs` are exempt). In the game
`GamePhysics` is exactly the `Physics` call. The physics replay runs each
attempt in its own physics scene, and a direct `Physics` query would search
the default scene, where the level is not (see
`tools/physics-replay/README.md`). In the syntax tree the check rejects
`Physics.<query>(...)` and `UnityEngine.Physics.<query>(...)`, any use of
`Physics.defaultPhysicsScene`, `using static UnityEngine.Physics` and aliases
of `UnityEngine.Physics`. Each file is parsed once for every combination of
the symbols its `#if` and `#elif` directives test, so Editor-only and
platform branches are checked too. `Physics2D` is not checked: the game has
no 2D physics and the replay isolates only 3D physics scenes.

### 9. `MethodCaller.SetMethod` in code

`SetMethod(component, name, ...)` stores a method name that `MethodCaller`
resolves later with `Type.GetMethod(name)`. The name must be `nameof(...)` or a
`const string`, so renaming the method renames the call. Each name (both
branches of `c ? a : b`) must be a public method of the target type that
`GetMethod` resolves to exactly one method. The target type is the declared
type of the first argument when the syntax shows it (`this`, a local,
parameter, field or property, a cast, `as`, `GetComponent<T>()`); otherwise
the `nameof` must be qualified, `nameof(Type.Method)`, and that type is used.
When both are known, the qualifier must be the target type or one of its base
classes. `SetParameter(s)` writes one method parameter per value, so the method
must take at least as many parameters as `SetMethod` passes (one value, or the
elements of an `object[]` written in place). The class that owns `SetMethod` is found by its
`SetMethod(Component, string)` signature, not by name; its own overloads are
not checked. At run time `MethodCaller.PrepareCall` logs an error when the
component has no such public method, and `Call()` logs one when the component
is missing, before the call fails.

### 10. Animation clips and script references

Clips name game code, and scenes cannot be opened in an EditMode test without
running their Edit mode scripts, so these are read from the YAML here:

- a curve on a script (class ID 114) must name a serialized field of that
  script, by its current name (animation bindings ignore
  `[FormerlySerializedAs]`); `m_Enabled` is Behaviour's own property;
- for every `Animation`, `Animator` (through its controller) and
  `AnimationPlayback` in a prefab or scene, each event of each clip it plays
  must have a receiver on one of the object's scripts: a method of that name,
  any access, inherited or not, with no parameter or one an animation event
  can pass; a clip with events that nothing plays fails, because its receivers
  cannot be checked;
- every `m_Script` GUID in a prefab, scene or asset must be a script under
  `Assets` or a package script listed in `package-scripts.txt`; anything else
  is a missing script.

Unity's own resolution is checked by the EditMode tests in
`Assets/Tests/NameGuards/` on prefab assets, which run no game code: event
receivers, that every curve (path, component type, property) binds on some
object that plays it, and that every referenced script has a class.
`Assets/Tests/**/Fixtures/` holds deliberately broken assets for those tests
and is not checked here.

### 11. Reflection by a name that is not a constant

Every call in `Assets` that finds members by a name that is not a
compile-time constant (`GetField(name)`, `GetMethod(name)`,
`SendMessage(name)`, `Invoke(name)`, `FindProperty(path)` ...) or lists them
(`GetFields()`, `GetMethods()` ...) must be listed, one line per call, in
`tools/format/RenameMembers/reflection-sites.txt` with where its names come
from, and every line there must match a call. `tools/format/RenameMembers`
refuses every member rename an unlisted call could reach, so a new one would
silently block all later renames; this check fails the PR that adds it
instead. The fix is a string literal or `nameof`, or a reviewed line.

Calls are read from syntax, in every `#if` combination of each file: a name
is constant when it visibly is (string literals and their concatenation,
constant interpolated strings, `nameof`, a `const string` the game declares);
`typeof(X)` of a type no file under `Assets` declares (`typeof(Physics)`)
reaches no game member; `Invoke`, `StartCoroutine` and `StopCoroutine` count
only with an argument that is visibly a string, and not as a delegate's
`?.Invoke` or a call to a method of the same name the class declares. A call
is keyed by the member it is in, as declared, and its receiver and first
argument; RenameMembers keys the calls it finds with the compiler the same
way (this file is linked into it), and finds no call this check misses.

## Files to update deliberately

- `unity-members.txt`: Unity engine members that the data genuinely uses.
  Roslyn cannot see `UnityEngine.dll`. Add a line only when the member really
  exists on the Unity type; never use this file to hide a stale data name.
  ObjectDeserializer's hand-written special cases are already exempt and do not
  belong here.
- `known-unresolved.txt`: data names that resolve to nothing today, with a
  reason. These are existing behaviour and often real bugs. Remove a line when
  the data or code is fixed. A new unresolved name fails.
- `package-scripts.txt`: package scripts that prefabs, scenes and assets use,
  by GUID. Add a line only after finding the GUID in a package's `.meta`
  (`Library/PackageCache`), never to hide a deleted script.
- `known-methodcallers.txt`: existing broken or stale `MethodCaller` entries,
  with a reason. Same rule: remove when fixed; a new entry fails.
- `expected/*.txt`: sorted snapshots. After an intended code change, run:
  ```sh
  dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --update-snapshots
  ```
  and review the diff before committing. Do not regenerate them to hide an
  accidental rename.

## H3 style ratchet

The CLI checks Git-tracked first-party C# under `Assets/`, including Editor, tests and any firstpass assembly. It uses the same `.editorconfig` vendor patterns and generated header exclusion as the other source checks. Declarations in global namespaces count even when nested. A `public` type needs a nonempty XML `summary`; one partial declaration may document the whole type. Local names counted are `num` and `flag` with or without ASCII digits, plus the numbered stems in `StyleChecks.cs` (e.g. `array2`, `text2`), including query range variables. Each declaration counts once, regardless of references.

DTO eligibility for public fields is structural: any struct or class outside the `MonoBehaviour` and `ScriptableObject` inheritance chains may expose a `PascalCase` field. There is no suffix or serialization-attribute test. Descendants of either Unity base may expose constants and readonly fields, but their public mutable fields count as debt. Types, properties, methods, events and constants (including enum members) use PascalCase, as do fields outside the private/static and private-or-protected/instance cases. Names contain letters and digits after any required field prefix. Two-letter acronyms may be all caps (`IOStream`); longer ones use normal casing (`HttpClient`).

The semantic pass runs without Unity and reports unresolved operand or base types in a Unity inheritance check. Extend `StyleUnityApi.cs` when it reports a missing engine type or signature. A null-handling construct also counts on an interface (or a type constrained to it) with a first-party Unity object implementer. Struct-property calls count when a non-readonly method writes to its receiver, including through a field chain or a struct-constrained property. For methods without a body in the project, only known engine mutators count. Numeric readonly fields count when they have a constant initializer, are private or internal, have no `ThreadStatic` and are not written or passed by writable reference in the static constructor. The pass scans Editor declarations and the union of conditional declarations for supported Editor and IL2CPP platform symbols.

`known-style-debt.txt` stores counts by path and category. `known-style-behaviour.txt` also keys by the enclosing declaration's ordinal within the file, independent of namespaces and symbol spelling. Both must match the actual counts exactly: growth fails with source locations, and cleanup requires regenerating the baseline. Replacing one finding with another in the same bucket at the same count is allowed. The checked-in baseline is compared against the Git base to prevent growth. The writer carries allowances through file renames found by `git diff -M`, including renames detected through a script's unchanged `.meta` sidecar when the source was reindented.

```sh
dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --write-style-baseline
```

The writer can populate an absent baseline on first setup; use `--style-base <ref>` if the default branch base is not the intended comparison. `[FormerlySerializedAs]` and `[LevelDataName]` totals are reported separately and carry no allowance: H3 adds them to keep old data readable. Turn that report into a hard zero check during the reserialization/alias cleanup after the relevant data has migrated. The check runs separately from `CheckAll`, which `RenameMembers` uses to verify names stored in data. The small style self-test does not repeat the full asset checks.

## Self-test

```sh
dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test
```

It copies the game scripts, one level, `Shop.prefab`, `InGameFlightMenu.prefab`,
`EpisodeSandboxLevels.prefab` and `Workshop.unity` to a temporary directory and
asserts that the copy passes. It then checks that harmless changes still
pass: moving `UIEvent` into a namespace, declaring a `ulong` enum with the
high bit set, mentioning `Physics` queries only in comments, strings and
`Physics2D` calls, and the `[LevelDataName]` cases marked as passing in 1. Then it applies one deliberate breakage at a time and asserts
the expected problem:

1. renames `LevelManager.m_constructionGridRows`, which a level uses (with
   `[LevelDataName("m_constructionGridRows")]` the same rename passes, and as
   a property it fails, because arrays only go to fields), and drops
   `[LevelDataName("m_targetTime")]` from `TimeChallenge.TargetTime`; then
   gives `[LevelDataName]` an empty name, one alias to a base and a derived
   member, an alias a derived member's name shadows, an alias on a property
   without a setter, on a static field, written as a constant, equal to
   `m_Name`, and equal to the dropped `m_currentContraptionIndex` (also with
   `LevelManager` in a namespace); overrides `TargetTime` as a property
   without repeating the alias of `Challenge`'s virtual declaration; moves it
   to a private field of `Challenge`; names the data's member as a `const`;
   and writes `[Other.LevelDataName]` for another attribute type. Passing:
   the override repeating the alias, a `private protected` field in
   `Challenge`, `[global::LevelDataName]`,
   `TargetTime` as a property with a setter, and an alias of a private base
   field's name, which `GetField` does not see;
2. renames `Shop.ChangeShopPage`, which a `MethodCaller` uses;
3. stores an undefined `UIEvent.Type` in a button's UI event;
4. renumbers `EventProperty.EventType.UI`, which prefabs store as 1;
5. swaps `UIEvent.Type.Play` and `Pause`, which keeps every stored number valid
   but changes what it means;
6. gives `EventProperty.EventType` a `byte` underlying type and a value of 300;
7. gives it a `ulong` value with the high bit set, which must be evaluated
   without overflowing;
8. renames `Button.methodToCall`, a serialized field with no
   `[FormerlySerializedAs]`;
9. renames `WorkshopMenu.ChainPulled`, a `PullButton` receiver, and points a
   `DraggableButton` in `PartButton.prefab` at a method that does not exist and
   at one whose parameters it cannot pass (passing: at a target object and a
   public method with one string parameter);
10. adds `SendMessage("X")`, which is not in the snapshot and has no receiver;
11. adds a `PlayerPrefs` key through a `const`, which is not in the snapshot;
12. reads `Application.persistentDataPath` directly (split across two lines);
13. changes a `GamePhysics.OverlapSphere` call in `TNT.cs` back to `Physics`;
14. queries through `using static UnityEngine.Physics`;
15. queries through an alias of `UnityEngine.Physics`;
16. queries `Physics.defaultPhysicsScene`;
17. queries `Physics` inside `#if UNITY_EDITOR && !UNITY_IOS`;
18. renames the `TimeChallenge` class, a component the level data names;
19. writes a `SetMethod` name as a string, makes a `SetMethod` target private,
    qualifies a `nameof` with a class the target is not, and passes more
    parameters than the method takes;
20. renames a contraption `[XmlAttribute]`, drops one, renames the public
    `ContraptionDatasetList` property `XmlSerializer` writes, and adds an
    `[XmlAttribute]` in a new base class of `ContraptionDatasetUnit` (passing:
    moving one there unchanged), and creates an `XmlSerializer` for a type
    parameter;
21. inserts a `BasePart.PartType` member, renames a `LootCrateType` member a
    save key family uses, changes the `part_unlocked_` key prefix, and changes
    the key `LootCrateSlot.GetSlotIdentifier` builds;
22. renames an animation event receiver a scene plays, renames a receiver on
    an `AnimationPlayback` owner, renames a script field an animation curve
    animates, and points a scene component at a script GUID that does not
    exist;
23. writes reflection-sites.txt for the fixture's own calls (passing), adds a
    `GetField(name)` call it does not list, and lists a call the code does
    not have (passing: calls by constant names and a delegate's `?.Invoke`).

CI runs it on every pull request.

## Limits

- Only `Assets/Scripts/**/*.cs` is modelled. Package scripts have no source
  here, so their serialized fields are not checked; their GUIDs are listed in
  `package-scripts.txt` (all URP and SRP core scripts today).
- `ObjectDeserializer`'s binary container is parsed only far enough to find the
  UTF-8 payloads. Terrain and mesh binary data is not inspected.
- Enum values stored as integers (`WPFPrefs` `partType`) cannot be checked by
  name; `expected/part-types.txt` makes renumbering `BasePart.PartType` a
  reviewed change.
- Outside save keys, runtime strings built from variables or interpolated
  strings are outside the snapshots. The game code should prefer `nameof`
  where it can.
- Expression types are read from syntax only (see 9); a `SetMethod` target
  the checker cannot type needs a qualified `nameof`.
- `GetComponent(string)` for `MethodCaller` is checked against the class name.
  The target object is not required to have the component in the same YAML
  file, because scripts can add it at run time.

### 11. Audio output

Game code must ask `Desktop/AudioOutput.cs` for playback and playback state.
The checker builds a Roslyn semantic model (scripts plus a minimal
`UnityEngine.AudioSource`/`AudioListener` stub) and rejects direct
`AudioSource.Play`/`PlayOneShot`/`PlayDelayed`/`PlayScheduled`/`Stop`/`Pause`/
`UnPause`/`isPlaying`/`time`/`timeSamples` and `AudioListener.pause`/`volume`
outside `Desktop/AudioOutput.cs` and `Desktop/SilentAudioWatcher.cs`. A
`GetComponent<AudioSource>().Play()` fallback covers the case where the
component call does not bind. Tests, `TestSupport` and Editor code are exempt.
`ParticleSystem.Play` and `Animation.Play` do not bind to the stub and pass.
