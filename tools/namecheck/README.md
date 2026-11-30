# Name checker

`Namecheck` is a .NET 8 console app that verifies the names stored in data and
Unity YAML still exist in the C# code. Those names are looked up by string at
run time, so a rename compiles but silently breaks the game. See "Names are
data" in `AGENTS.md`.

`python3 -I tools/check.py` runs it when `dotnet` is available and prints
`Namecheck skipped: dotnet was not found...` when it is not. CI always installs
.NET 8, so a pull request is always checked.

The C# is parsed with Roslyn syntax trees, not regexes. No semantic model or
Unity references are needed: the game does not compile outside Unity, and the
checker only needs declared names and types. The binary and YAML readers live
in the same app so there is one type model.

## What is checked

### 1. `ObjectDeserializer` level data

`Assets/BundledAssets/**/*_data.bytes` (277 files) contain `LevelLoader` binary
streams. Some objects have a `PrefabOverrides` payload: a length-prefixed UTF-8
copy of the text format `ObjectDeserializer.ObjectReader` reads. The checker
finds those payloads, parses them with the same indentation and property rules
as `ObjectDeserializer`, and verifies every name assigned with
`GetField`/`GetProperty`:

- the component class exists and is a `Component`;
- scalar, string, enum, object-reference and bounds names resolve;
- generic/struct blocks recurse into the declared field type;
- arrays recurse into their element type, including `List<T>` and `T[]`;
- `AnimationCurve` recurses into its keyframes;
- the hand-written aliases are mirrored: `time`/`inSlope`/`outSlope` on
  `Keyframe`, `m_IsKinematic`, `orthographic size`, `m_BackGroundColor`,
  `m_Center`/`m_Size`, and Transform's `m_Local*`;
- the deserializer's hard-coded ignore list is exempt (`m_Name`, `m_Script`,
  `m_GameObject`, `m_Mass`, ...).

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
| `expected/gameprogress.txt` | `GameProgress` get/set/has/delete keys |
| `expected/usersettings.txt` | `UserSettings` (`Settings.xml`) keys |
| `expected/xml-names.txt` | `Settings.xml` and `Achievements.xml` element/attribute names |
| `expected/wpf-names.txt` | `WPFPrefs` path/format names and `XmlSerializer` names for contraptions and ghosts |
| `expected/event-enums.txt` | `EventProperty.EventType` (`event`) and `UIEvent.Type` (`ui-event`) members as `Name = number`, because prefabs store the numbers (see 4) |

Adding or removing a name changes the set and fails the check, so the snapshot
diff is reviewed. Message and coroutine names must also have a method with that
name somewhere. `nameof(...)` is compiler-checked and is deliberately not
snapshotted.

Only string literals are collected. A name built with string concatenation or
an interpolated string is not in the snapshot; the list documents the names
that can be checked statically. `PlayerPrefs` keys are the exception: they are
resolved through `const string` fields too (`Const` in the same or an outer
type, or `Type.Const`), so `PlayerPrefs.GetString(HatchManager.InstallIdKey)`
is in the snapshot.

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

## Files to update deliberately

- `unity-members.txt`: Unity engine members that the data genuinely uses.
  Roslyn cannot see `UnityEngine.dll`. Add a line only when the member really
  exists on the Unity type; never use this file to hide a stale data name.
  ObjectDeserializer's hand-written special cases are already exempt and do not
  belong here.
- `known-unresolved.txt`: data names that resolve to nothing today, with a
  reason. These are existing behaviour and often real bugs. Remove a line when
  the data or code is fixed. A new unresolved name fails.
- `known-methodcallers.txt`: existing broken or stale `MethodCaller` entries,
  with a reason. Same rule: remove when fixed; a new entry fails.
- `expected/*.txt`: sorted snapshots. After an intended code change, run:
  ```sh
  dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --update-snapshots
  ```
  and review the diff before committing. Do not regenerate them to hide an
  accidental rename.

## Self-test

```sh
dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test
```

It copies the game scripts, one level, `Shop.prefab`, `InGameFlightMenu.prefab`,
`EpisodeSandboxLevels.prefab` and `Workshop.unity` to a temporary directory and
asserts that the copy passes. It then checks that three harmless changes still
pass: moving `UIEvent` into a namespace, declaring a `ulong` enum with the
high bit set, and mentioning `Physics` queries only in comments, strings and
`Physics2D` calls. Then it applies one deliberate breakage at a time and asserts
the expected problem:

1. renames `LevelManager.m_constructionGridRows`, which a level uses;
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
9. renames `WorkshopMenu.ChainPulled`, a `PullButton` receiver;
10. adds `SendMessage("X")`, which is not in the snapshot and has no receiver;
11. adds a `PlayerPrefs` key through a `const`, which is not in the snapshot;
12. reads `Application.persistentDataPath` directly (split across two lines);
13. changes a `GamePhysics.OverlapSphere` call in `TNT.cs` back to `Physics`;
14. queries through `using static UnityEngine.Physics`;
15. queries through an alias of `UnityEngine.Physics`;
16. queries `Physics.defaultPhysicsScene`;
17. queries `Physics` inside `#if UNITY_EDITOR && !UNITY_IOS`.

CI runs it on every pull request.

## Limits

- Only `Assets/Scripts/**/*.cs` is modelled. Package and precompiled scripts
  have no source and are skipped for YAML field checks; all current
  `m_Script` GUIDs resolve, so nothing is skipped on `main` today.
- `ObjectDeserializer`'s binary container is parsed only far enough to find the
  UTF-8 payloads. Terrain and mesh binary data is not inspected.
- Enum values stored as integers (`WPFPrefs` `partType`) cannot be checked by
  name. Do not renumber `BasePart.PartType`; see `AGENTS.md`.
- Runtime strings built from variables, constants, or interpolated strings are
  outside the snapshots. The game code should prefer `nameof` where it can.
- `GetComponent(string)` for `MethodCaller` is checked against the class name.
  The target object is not required to have the component in the same YAML
  file, because scripts can add it at run time.
