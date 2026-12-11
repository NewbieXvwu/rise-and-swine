# Modding architecture

Status: **decided** (GOAL.md phase I1, 2026-11-29). This is the target architecture contributors work towards. It merges two independent proposals, kept in [`proposals/`](proposals/); the [decision record](#decision-record) at the end says which choice came from where and why. Paths are relative to `Assets/Scripts/Assembly-CSharp/` unless they start with `Assets/`. Line numbers refer to commit `9819157d` and will drift after phase H.

## Principles

1. **Vanilla behaviour is the reference.** Each milestone below has to reproduce the strict physics replay hashes and the screenshot diffs of the milestone before it. The only exception is the scripting backend switch, which is judged with the statistical tests.
2. **No integer is persisted for content.** IDs are strings. Legacy integers exist only in one frozen compatibility table.
3. **Two tiers.** `RiseAndSwine.Modding` is the stable, SemVer-versioned API. Everything else is "patch it with Harmony at your own risk", but its names stay stable after the rename phase (H), and from the public mod launch (milestone 10) every release publishes a diff of patchable signatures.
4. **Prefer what Unity already gives us.** Use ScriptableObjects, prefabs and AssetBundles. Avoid new frameworks (Addressables, DI containers, JSON schemas) unless they remove more code than they add.

## I2. Open registries

### IDs
`ResourceId` is a mutable `[Serializable]` struct spelling `namespace:path`. The namespace matches `[a-z0-9_]+` and the path `[a-z0-9_]+(/[a-z0-9_]+)*`, at most 128 characters. Vanilla uses the namespace `rs`; a mod uses its manifest ID. Examples: `rs:balloon`, `rs:episode_1/level_05`.

`ResourceId.Parse` validates the format and interns the string; equality compares the reference first and then ordinally, and `GetHashCode` is the string's, so no ordering may depend on it. A value that came from Unity serialization is compared ordinally and is interned as the registry key when it is registered. The default value is `ResourceId.None`, is invalid, and is the same value as the empty string Unity writes for a missing ID. There is no Inspector drawer yet; a `[ResourceIdField]` attribute is deferred.

### Registry
`Registry<T> where T : ContentDefinition` is a plain class (not a `ScriptableObject`) that holds definitions keyed by `ResourceId`. `Register` logs an error and throws for a null definition, an invalid or duplicate ID, or a call after `Freeze`; `Get` logs and throws when the ID is absent; `TryGet` is the silent probe. Lookups go through a dictionary; `All` keeps registration order. Runtime indices are never persisted or sent anywhere.

Its lifecycle:

1. **Vanilla:** `PartRegistry` builds `PartDefinition`s in memory from `GameData.m_parts`, in the same order, after `GameManager` has `gameData` and before the first lookup (I2-4). In I2 the definitions carry only `Id` and `Prefab`.
2. **Mods:** mod definitions register after the vanilla ones, in mod load order (topological by dependency, ties broken by mod ID).
3. **Freeze:** the game freezes the registry after registration; `Register` throws from then on. `Registry.Override` arrives with I5.

In I2 the only registry is `Parts`. `Levels` and `Episodes` come with the I3 definitions, and `Backgrounds` with its own definition; there is no `Achievements` registry.

### Parts and the legacy enum
Before I2-6 the enum was the nested `BasePart.PartType`, with implicit values 0..49 (`Unknown = 0` … `TimeBomb = 48`, `MAX = 49`), so inserting a value would have silently renumbered saves.

1. I2-6 froze it as the top-level `LegacyPartType` (at the end of `BasePart.cs`) with explicit values (`Unknown = 0`, `Balloon = 1`, …, `TimeBomb = 48`, `MAX = 49`). Its only consumers are the compatibility table and the readers of old data; `tools/namecheck/known-part-type-uses.txt` lists the files that may name it, and that list does not grow.
2. The legacy integers and member names live only in `LegacyPartIds` (in `RiseAndSwine.Parts`): 48 rows, with `ToId(int)`, `TryToLegacy(ResourceId, out LegacyPartType)`, `SaveName(ResourceId)` and `FromSaveName(string)`. `PartDefinition` carries no legacy fields. Save keys such as `part_Balloon`, `IsPartTutorialShown_Balloon` and `LastUsed_Balloon` are built with `LegacyPartIds.SaveName` (`GameProgress.cs:727-776`, `PartBox.cs:13`, `CustomizationManager.cs:333`).
3. The 343 lines that use the enum (411 occurrences; 160 `PartType.<member>` literals in 38 members) become one of three things:
   - comparisons against `PartIds.Balloon` constants (`static readonly ResourceId`);
   - capability flags on the definition. The five if-chains that ask "is this an engine/wheel/balloon-like part" (`BasePart.BaseType`, `CartWheel`, `Engine`, `FanPropeller`, `InGameFlightMenu`) become `PartDefinition.Category` and tags. This is what lets a modded part behave like a vanilla one without patching every if-chain;
   - polymorphism on the part's component, where an if-chain really dispatches behaviour.
4. `BasePart.Id` is the instance's runtime identity, not the definition it came from. `Balloons2/3` and `Sandbag2/3` rewrite their own type during `Initialize` (`Balloon` before counting, `Sandbag` after counting, both before `Instantiate` copies the extra parts), and comparisons follow the rewritten ID. A definition reference added in I3 answers "which prefab"; it must never replace `Id` in a comparison.

### Persistence
- **Contraption XML** (`ContraptionDataset.cs:39-40`, written in `Contraption.cs:597`, `GameMode.cs:400`): the `partType` integer stays for I2 and is read and written through `LegacyPartIds` (`ToId`/`TryToLegacy`). An undefined integer logs an error and keeps today's control flow. The `part="rs:…"` attribute and `variant` are deferred to I5, when only mod parts need them.
  - **Validate every unit before building.** If any part is not registered (a mod was removed), the contraption is not built and the file is not touched. Building a partial contraption that autosave would then overwrite is the failure mode to avoid. The player gets "missing parts: …" with the option to discard.
  - The 608 + 31 bundled blueprint `.bytes` stay as they are. They contain vanilla ints only, read through the table.
- **GameProgress:** vanilla keeps its existing key strings exactly; the part keys use `LegacyPartIds.SaveName(Id)` and produce the same `part_Balloon` spelling. Modded play uses its own save profile (I5), so a vanilla save never meets a mod ID.
- **Level data:** `m_partTypeCounts`, `m_partsToUnlockOnCompletion` and `m_extraPartsForSecondStar` (`LevelManager`) store enum ints as prefab overrides in the baked level prefabs, which are the level data since I3 step (d) deleted Rovio's `.bytes` and `ObjectDeserializer`. I2-7b changes the serialized fields to `ResourceId` and rewrites the baked levels' overrides with the same migration script as every other prefab's: `PartFields.txt` (#453, which records the baked levels too) proves the values, and namecheck's `BakedLevelOverrides` that every override still resolves ([note](../../.agents/notes/implemented/architecture/2026-12-10-delete-binary-level-path.md)).
- **Skins:** custom parts are keyed by prefab name (`CustomizationManager.cs:6-75`). I2 leaves this unchanged; I3's `SkinDefinition`s (`rs:balloon/gold`) keep the vanilla unlock keys as today's prefab names, so unlock state carries over unchanged.

The same pattern applies to levels (`Level_05` scene names are save keys: `<scene>_stars`, `<scene>_completed`, `GameProgress.cs:145-387`; I3's `LevelDefinition` records the legacy name while the vanilla key stays the scene name), to localization keys (the 559 keys are literals, none built from a part name), and to achievements (there is no achievement data or registry; the unused achievement IDs are dead code).

## I3. Content as data

### Part definitions
In I2 `PartDefinition : ContentDefinition` is built in memory from each `GameData.m_parts` entry and carries only `Id` and `Prefab`. I3 turns it into an asset that adds:
- the tier, the category and tags, and the construction-grid icon;
- the skins (`SkinDefinition`);
- the build-menu order (from `PartOrder.bytes`) and the pig reactions (from `PartReactions.bytes`);
- unlock rules and loot-crate eligibility.

Physics parameters stay on the prefab's components. Moving them would change serialization and risk behaviour for no gain. I2 keeps `GameData.m_parts` as the source; I3 replaces it (a linear scan, `GameData.cs:208`), `GameData.m_customParts`, `PartOrder.bytes`, `PartReactions.bytes`, and the `ValidPart` exclusions in `PartListing.cs:363`.

### Levels: bake to prefabs, keep the scene flow
A level is a `*_loader.prefab` in `Resources/levels/`. Before I3 its `LevelLoader` read a `.bytes` blob from an episode bundle, instantiated prefabs by index, built e2d terrain meshes and applied reflection-based overrides through `ObjectDeserializer`; since I3 step (d) the loader only refers to its baked level, and the binary data and its reader are deleted. The `LevelStub` scene instantiates the loader (`LevelStub.cs:5-10`).

**Bake each level into a level prefab**, not a scene:
- The `LevelStub` scene and its loading flow stay, so the singleton, loading-screen and `GameState` logic is untouched (`Loader.cs:31-113`).
- Prefabs are what the game already instantiates per level, so ordering and `Awake` timing stay close to today.
- 277 prefabs are diffable YAML whose prefab overrides are editable in Prefab Mode.

The baker was an Editor tool that ran the real `LevelLoader` and `ObjectDeserializer` in the Editor and saved the result with `PrefabUtility.SaveAsPrefabAsset`. It baked every level and was deleted with the binary data in I3 step (d): the baked prefabs are now the level data, edited in Unity like any other prefab, and `BakedLevelLoader.Validate` (`LevelBakeTests.EveryBakedLevelValidates`) and namecheck's `BakedLevelOverrides` check them. The format it wrote:
- A table on the prefab's root lists every record in the loader's order (name, template, place, data type).
- Only a record with prefab overrides is a nested instance of its template, with the level's values as prefab overrides. A record without them is a table row, which `BakedLevelLoader` makes with `LevelLoader`'s own code; a nested instance per record would take about 3 KB of YAML each.
- e2d terrain stays in its binary form: each terrain record's section of the level data is copied unchanged into one file per level, which `LevelLoader`'s terrain reader turns into meshes at load. Saved as `Mesh`, material and texture assets the same terrain takes about eight times the bytes.
- References resolve to the same assets.
- It worked on copies, so it could not dirty the source prefabs, and wrote an import report per level that accounted for every source file, object and field (the reports were deleted with it).
- `LevelManager` fields that held `TextAsset` contraptions keep them as asset references.
- Rebaking an unchanged level wrote the same bytes: the prefab's file IDs are derived from the records instead of Unity's random ones.

All 277 levels baked this way, with no failure, into 12.3 MB in git (the deleted `.bytes`: 12.1 MB) and 40 MB on disk (24 MB).

**Initialization timing is the hard part.** The binary loader set a "loading" flag, instantiated each object, applied its overrides and sent it `OnDataLoaded` right after that object's block.
- `LevelManager.Awake` and `Bridge.Awake` branch on the loading flag (`LevelManager.cs:470-509`, `Bridge.cs:5-34`).
- `LevelManager.OnDataLoaded` scans objects that already exist.
- `LevelRigidbody.OnDataLoaded` captures rigidbody state (`LevelRigidbody.cs:9-32`).

Activating a whole baked hierarchy at once can change what each initializer sees, so a baked level does not wake as one hierarchy. `LevelLoader` hands the level to `BakedLevelLoader`, which makes the records one at a time in the binary loader's order under the same loading flag and sends the same `OnDataLoaded` to the same objects at the same points. Groups, records without prefab overrides and terrain come from the baked record table through `LevelLoader`'s own code; only a record with prefab overrides comes from a nested prefab instance in the baked prefab, woken as described below. A baked level that fails its checks before it makes anything loads nothing; one that fails after that stops with an error, since what its woken objects did cannot be undone. Since I3 step (d) every loader loads its baked level: the binary data, `ObjectDeserializer`, the loaders' binary readers and `LevelLoader.DataSource` are deleted.

**Baked levels reach the player with their loaders, not in the episode bundles yet.** Each loader refers to its baked level directly (`LevelLoader.BakedLevel`), so the baked prefab, its terrain sections and the templates and assets it refers to ship in Resources with the loader ([note](../../.agents/notes/proposed/architecture/2026-12-05-baked-levels-in-bundles.md)). The Editor and players load a baked level the same way. Every episode switched to `Baked` with the player and screenshot evidence that note lists; moving the baked levels into the episode bundles is still open (its section seven).

The conversion started with a pilot of three levels before all 277: one terrain-heavy level, one override-heavy level with late initialization, and one race or sandbox level. Both loaders stayed selectable until every unit had passed the proof below.

The pilot (`episode_6_level_iii`, `episode_6_level_24`, `level_race_02`, then `episode_6_level_17`, `episode_3/level_01` and the dark sandbox) matches the binary loader bit for bit in strict replay ([note](../../.agents/notes/implemented/architecture/2026-12-04-level-baker-pilot.md)). It showed that `Awake` timing is not the only thing to keep: PhysX keeps state from the place a body or collider is created at and how it is moved there (centre of mass, inertia and auto-configured joint anchors are computed from world-space poses). So a baked record's instance keeps its template's root pose and engine values bit for bit (some template rotations change in the last bit when set through `Transform`), `BakedLevelLoader` wakes a copy of it where the binary loader's copy of the template woke, repeats `LevelLoader`'s Transform calls, and then sets the level's engine values in the data's order (Transform, `BoxCollider`, `Rigidbody.isKinematic`, `Behaviour.enabled`, camera and particle values). Values on MonoBehaviour fields are baked, so `Awake` and `OnEnable` see the level's values; `tools/namecheck` lists every read of such a value in the initializers of the level components (`LevelInitReads`), and none happens while a level loads.

`LevelDefinition` and `EpisodeDefinition` are `ContentDefinition`s with `ResourceId`s (`rs:episode_1/level_05`, `rs:episode_1`, `rs:race`, `rs:sandbox`) ([note](../../.agents/notes/implemented/architecture/2026-12-09-level-and-episode-definitions.md)). An episode has a kind (normal, sandbox or race), its ordered levels, its label, its default content bundle (replacing the hand-written index map in `Bundle.GetAssetBundleID`; a level may name another, though none does since I3 step (d) deleted the race and sandbox bundles, which held only level data, so race and sandbox levels need no bundle) and its music overrides; it replaces the eight `Episode*Levels.prefab` and the `Episode`, `SandboxLevels` and `RaceLevels` components. A level has a deferred reference to its content (loaded only when the level is entered, as today's loader paths are) and the data that only some kinds use: the stars a star level needs (today `Episode.m_starLimits`), a sandbox's star box count, a race level's leaderboard and unlockable parts. Labels are derived from a level's position, as today. Contraptions, time targets and part counts stay in the level prefab, where the level data put them. The legacy names and indices that saves use (scene names, episode names, the episode index in `GameData`'s order of episodes 1, 3, 4, 2, 5, 6, level indices, sandbox and race identifiers, bundle names) live in frozen tables next to `LegacyPartIds`, not on the definitions.

**Proof of equivalence:** for all 277 levels × both reference contraptions (a borrowed one for the 14 sandboxes), the strict replay hash and the full physics trace of the baked prefab must equal those of the `.bytes` path on the same backend, and the screenshots must agree within the capture tool's own noise: two runs of the same binary give a noise mask (the pixels that changed between them), and every pixel that differs between the baked and binary runs must fall inside that mask, or the level fails. Two binary runs differ because physics state carries over from level to level in a Play session, dark levels flicker on the real clock, and tied translucent sprites draw in no fixed order; making every shot bit-exact (each level in its own Play session, lanterns on the game clock) is a later step. Every unit of levels passed this when it switched to `Baked`; then I3 step (d) removed `ObjectDeserializer`, `LevelLoader`'s reader, the `.bytes` files and the "names are data" level-field rule. `m_targetTime`-style names are now ordinary serialized fields protected by `[FormerlySerializedAs]`, and namecheck resolves every override of the baked levels (`BakedLevelOverrides`). I2-7b, which moves the part fields to `ResourceId`, rewrites the baked levels' overrides as it rewrites every other prefab's, instead of rebaking them from the deleted data ([note](../../.agents/notes/implemented/architecture/2026-12-10-delete-binary-level-path.md)).

### Bundles
Keep AssetBundles. One bundle per episode (definitions, level prefabs, comics), plus audio and music as today. A mod ships its own bundle(s) with its definitions, and the loader registers every `ContentDefinition` found in a mod bundle's catalog asset.

Addressables are not used. Its catalog and label system duplicates the registries, adds a package and build step, and does not solve the hard part (IDs, ordering, save compatibility).

### Overriding content
`Registry.Override` and `ctx.Parts` arrive with I5; I2 has no override. When they land:
A mod may add content freely. Replacing a vanilla definition is explicit: `ctx.Parts.Override(PartIds.Balloon, myDefinition)`.
- The override is recorded, and two mods overriding the same ID is a load-time conflict shown in the mods screen. The later one in load order wins, with a warning.
- Level replacement uses the same rule.
- Patching behaviour is Harmony's job, not the registry's.

## I4. Public API and assemblies

### Assembly split (asmdefs, after phase H adds namespaces)
| Assembly | Contents | References |
|---|---|---|
| `RiseAndSwine.ThirdParty.Spine`, `.E2d`, `.MentalTools` | upstream or untouched third-party code | Unity |
| `RiseAndSwine.Modding` | public API: `ResourceId`, definitions, registries, events, service interfaces, mod context | Unity only |
| `RiseAndSwine.Game` | all game code (namespaces `RiseAndSwine.Parts`, `.Levels`, `.Ui`, `.Progress`, …) | Modding, ThirdParty |
| `RiseAndSwine.Desktop` | trackpad, graphics pipeline, settings panel | Game, Modding |
| `RiseAndSwine.ModLoader` | discovery, manifests, profiles, assembly loading | Modding, `Newtonsoft.Json` |
| `*.Editor`, `*.Tests` | baker, tools, tests | as needed |

The Game assembly references Modding, not the other way round: the API defines the contracts (public event types, service interfaces, `Mod`, `ModContext`), Game implements them and hands the implementations to Modding when a session starts, and Modding never calls Game. Modding grants `InternalsVisibleTo` to Game, ModLoader and its own tests, so only the game can raise events and freeze the service table; Game grants it to Desktop only, never to a mod. A mod references `RiseAndSwine.Modding` (stable) and, if it patches, `RiseAndSwine.Game` (unstable) and `0Harmony`. `0Harmony` ships only in the desktop JIT player (I5 C2), so Modding cannot reference it. `RiseAndSwine.Modding` may use UnityEngine types that both 6.7 and 7.0 have: every useful mod is built against Unity anyway.

Before the Desktop asmdef can exist, a dependency cycle has to go. Game code calls the desktop settings panel directly (`GuiManager.cs:352-360`, `KeyListener.cs:63`), and the panel calls game singletons. Game gets a small overlay/input seam (an interface such as `IOverlayInput` with `IsOpen` and `CapturesPointer`) that Desktop implements and registers at startup.

Moving scripts between assemblies keeps their `.meta` GUIDs, so prefab references survive. `[MovedFrom]` covers serialized references by type name (`SerializeReference`), and `Assets/link.xml` must list the new assemblies before the IL2CPP players are tested.

### Entry point and lifecycle
A code mod has exactly one non-abstract subclass of the abstract class `Mod`, with two virtual callbacks that do nothing by default, `OnRegister(ModContext)` and `OnLoaded(ModContext)`. It is an abstract class rather than an `IMod` interface because adding a member to an interface breaks every implementer, while adding a virtual method with an empty body to a class is an addition. `ModContext` (its constructor is `internal`, so only the loader creates one) carries `Id`, a `Logger` that prefixes the mod ID, `DataDirectory` (`<profile>/modsave/<id>/`, a path the mod reads and writes itself), `Events` and `Services`. It has no `Harmony` property: a mod that patches writes `new Harmony(ctx.Id)`. `ModdingApi.Version` is a property, not a `const`, so a mod reads the running game's version rather than the one it was compiled against.

The callbacks run at the **service-ready point**: the moment `SingletonSpawner.Initialize` has spawned every common singleton, so `Localizer` and the rest have run `Awake`. Before that, the loader only loads assemblies and validates the `Mod` type; no mod code runs and no mod can see the service table. At the service-ready point, in load order and within the same call, the loader builds the service table, runs every `OnRegister` (register content; services are readable), freezes the content registries, runs every `OnLoaded` (subscribe events, apply patches) and installs the event bridge, all before the first level. In a session without code mods the call returns at once.

### Events
The game's `EventManager` typed events stay in Game and are not part of the public Modding API; `EventManager.Event` is not the public API. `RiseAndSwine.Modding.Events` declares its own `readonly struct` events implementing `IModEvent`:
- `LevelLoaded`, `LevelPhaseChanged`, `PartPlaced`, `PartRemoved`, `LocaleChanged`.

Payloads are IDs and value copies, never game objects, and the constructors are `internal` so only Game can send them. `LevelPhaseChanged` carries `LevelPhase` (`None`, `Building`, `Running`, `Completed`), Modding's own enum with explicit values, mapped from the 20 internal `LevelManager.GameState` values; level completion and contraption start are its transitions, not separate events. `PartPlaced` and `PartRemoved` are the building screen's own notifications, not a full record of the contraption (the API documentation lists their sources).

`ctx.Events.Subscribe<T>(Action<T>)` returns an `IDisposable` that unsubscribes. Delivery is synchronous: `EventManager.Send<T>` calls an internal `ModEventHook<T>` after all of the game's own handlers have run, then the mods run in load order, and within a mod in subscription order, so a mod never runs in the middle of the game's multicast delegate. `ModEventBridge` converts the five game events only in a session that has code mods; elsewhere the hook stays `null` and costs one static read per `Send`. A per-mod try/catch logs with the mod ID and disables that mod for the session; it never stops the game's handlers or the other mods. `LevelPhaseChanged(Completed)` can be raised inside `OnTriggerEnter`; a handler that calls `UnityEngine.Random` or moves bodies there changes the vanilla result, which is the mod author's choice and is documented on the event. No other event is public in the first version.

### Services
`ModServices` exposes typed query services, not a type lookup: `ILocalization` (`CurrentLocale`, `Resolve(key)`) and `ISettingsUi` (`AddSection(titleKey, Action<VisualElement>)`). The first version has no replaceable service.

Fixed replacement rules, applied when a real replaceable service appears:
- each replaceable service gets its own `Replace<Service>(Func<I, I> wrap)` method; the `OnRegister` phase is the only place to call it, and the service table is frozen afterwards;
- replacements wrap in mod load order, so the last-loaded mod is outermost;
- every game call site goes through one internal access point; a service boundary must not call `UnityEngine.Random`.

`IContraptionStorage`, `ILevelCatalog`, `IOnlineService` and `IAudioService` are not in the first version: storage would freeze the XML DTO into the stable API, the level catalog duplicates `Registry<T>`, online is read-only, and replacing the audio service would move a `Random` call across the boundary.

### After the first version
Each of these is an addition under the 0.x rules (a patch bump) and waits until code mods run (after I6), in this order:
1. a read-only contraption query service (parts and their positions);
2. replaceable services, under the rules above, chosen only when a real mod needs one;
3. vetoable "before" events such as `PartPlacing`, never raised from physics code;
4. more events on demand: economy events later, physics events only as read-only notifications with the risk documented, and `UIEvent` most likely never.

### Stability policy
- The stable tier is the public and protected surface of the `RiseAndSwine.Modding` assembly, the names and types of its serialized fields, and the values of its enum members. Everything else is the at-your-own-risk tier: `RiseAndSwine.Game`, `.Desktop`, `.Messages`, `.ModLoader`, the third-party assemblies and Modding's `internal` members. A public member of Game is public only because the decompiled code was; there is no `[ModApi]` marker. Game stays public, so a Harmony patch can name its target with `typeof` and `nameof` and take a typed `__instance`; it is not made `internal` to narrow the API, and its `internal` members are not made public for mods. From H5 step 4 its whole public surface is recorded in `tools/namecheck/expected/game-api.txt` (namecheck check 33), so every change to it is a reviewed diff; that snapshot is a record, not a promise. Before milestone 10 Game's names and shapes are reworked freely (H5 step 4d: queries and getter/setter pairs become properties, public fields on MonoBehaviours and ScriptableObjects become `[SerializeField] private` fields with properties, PascalCase names); the reasons are in the [Game API shaping note](../../.agents/notes/proposed/architecture/2026-12-11-game-api-shaping.md).
- `RiseAndSwine.Modding` follows SemVer, checked by `tools/namecheck` (check 19): it generates the public surface and serialized field names into `expected/modding-api.txt` and checks `ModdingApi.Version` against the merge base. In 0.x a minor bump means a possible breaking change and a patch bump only additions, matching the loader's `^0.x` ranges; after 1.0, breaking changes bump the major version and additions the minor. The API is frozen at `1.0.0` at the public mod launch (milestone 10). There is no separate API changelog file: the snapshot's history and the pull requests list every change.
- For patchers, `harmony-targets.txt` lists every non-compiler-generated method signature in `RiseAndSwine.Game`. The first one is published once the names settle after H5 step 4d; from the public mod launch (milestone 10) each release publishes it, CI diffs it against the previous release, and the release notes list removed or renamed targets. Before 4d Game's signatures change throughout H3, H5, I2 and I3, so a diff would be noise. Renames of patchable methods after the launch need a deprecation cycle: keep the old method as a forwarding stub for one minor version.

The reasoning, the alternatives and the order of the pull requests are in the [I4 public API note](../../.agents/notes/proposed/architecture/2026-12-06-modding-public-api.md).

## I5. Mod loader

**Discovery:** `<SaveRoot>/mods/<id>/mod.json` only (no `Mods/` next to the executable; `<SaveRoot>` is the vanilla save root, e.g. `~/Library/Application Support/com.newbiexvwu.riseandswine` on macOS). Folder names must match `id` ordinally (`[a-z0-9_]+`, 1–64 characters; `rs` is reserved for vanilla).

```json
{
  "format": 1,
  "id": "bigwheels",
  "version": "1.2.0",
  "name": "Big Wheels",
  "description": "Heavier wheels.",
  "authors": ["…"],
  "api": "^1.0.0",
  "game": ">=1.0.0 <2.0.0",
  "dependencies": { "otherlib": "^0.3.0" },
  "loadAfter": ["somemod"],
  "bundles": ["bigwheels"],
  "assemblies": []
}
```

- `format` is required (integer; values newer than the loader supports disable the mod and instruct the player to update the game). `game` is optional. `bundles` resolves per platform under `bundles/<BuildTarget>/<name>` (missing a bundle for the active platform disables the mod naming that platform). Non-empty `assemblies` (or any `.dll` inside the mod folder) marks a code mod.
- Version ranges support four forms only: exact (`1.2.0`), caret (`^1.2.0`, with `0.x` locking the minor version so `^0.3.0` means `>=0.3.0 <0.4.0`), lower bound (`>=1.2.0`), and bounded (`>=1.2.0 <2.0.0`).
- Manifests are parsed via `Newtonsoft.Json` (`JObject`) with bounds of 64 KiB and 8 nesting levels; unrecognized fields log warnings without failing, while wrong types, missing required fields, `..` traversal, absolute paths, or symlinks at any level inside `mods/<id>/` are rejected.

**Load sequence:**
1. Parse and validate every `mods/*/mod.json` (plus path/symlink checks).
2. Filter the profile's enabled mods for parse/format errors, `api`/`game` mismatches, missing platform bundles, and `ModLoaderCapabilities.CodeMods == false` code mods, then drop mods with unsatisfied `dependencies` to a fixpoint (recording the first disable reason).
3. Topologically sort by `dependencies` and present `loadAfter` edges, breaking ties ordinally by `id` so load order is independent of filesystem enumeration order; mods on a cycle are disabled. (No manual load-order UI.)
4. Once C1 lands on a desktop JIT backend: load `assemblies` with `Assembly.LoadFrom` (on CoreCLR, a collectible-free `AssemblyLoadContext.Default` load, because unloading is not supported; `AppDomain.AssemblyResolve` maps inter-mod references), instantiate the `Mod` entry type, run `OnRegister(ModContext)` at the service-ready point (see I4), freeze registries, and run `OnLoaded(ModContext)`.
   - `OnLoaded` subscribes events and applies Harmony patches; the mod creates `new Harmony(ctx.Id)` itself, because `ModContext` carries no Harmony instance.

**Session kind and startup:** `RuntimeInitializeOnLoadMethod(AfterAssembliesLoaded)` decides the session kind (vanilla, automation, mod profile, or blocked) before `BeforeSceneLoad` hooks and before any save opens. In the Editor, `profiles/active.json` never activates mods by default — only explicit `SessionState` keys (`Automation` / `Root`) opt out of vanilla. When `profiles/active.json` is absent (or `-rs-vanilla` is passed), the loader stays completely inert. Modded sessions run a two-stage check (read-only validation + bundle open, then registry/localization publish); the profile save directory is only selected after stage 1 succeeds and no `loading.marker` remains.

**Failure isolation:** any stage-1 failure, newer profile `format`, or leftover `loading.marker` blocks the session into a temporary `profiles/.blocked/` directory (cleared on blocked launch; vanilla and profile saves are never opened or rotated) and opens the Mods screen with the reason plus "Disable mods and restart" / "Retry". Any failure after reaching the main menu disables that mod for the session, logs it with the mod ID, and displays it in the UI Toolkit Mods page inside the settings panel. Enable/disable changes take effect on restart.

**Saves and install ID:**
- With no mods enabled, the game uses `<SaveRoot>` untouched.
- Mod profiles live under `<SaveRoot>/profiles/<name>/` and hold their own `Progress.dat`, `Settings.xml`, and `contraptions/`. A new profile starts blank or copies files (including `.bak` and `.bak2` backups) from vanilla without invoking `SettingsData` save/rotation.
- Per-mod private data goes to `<profile>/modsave/<mod id>/` via `ctx.DataDirectory`.
- Install ID (`hatch_install_id`) is stored per session kind: vanilla reads/writes `PlayerPrefs`, mod profiles store it in `profile.json` (copied from vanilla when duplicating a profile), and automation/blocked sessions keep an ephemeral in-memory ID.
- Online features remain read-only in every profile (phase C), and the version label shows `"modded"` in profile sessions.

**Mod workspace / SDK:** starts inside this repository under `Assets/Mods/<id>/` with an Editor menu (`Tools/Rise and Swine/Mods/Build Workspace Mods`, `ModWorkspaceBuilder`) outputting to `Library/ModBuilds/<id>/`; the standalone SDK template project is deferred to milestone 10 (public mod launch).

**Security:** be honest. A code mod runs with the game's full permissions (files, network), and there is no sandbox.
- The Mods screen says so, naming the mod and its version, the first time a code mod is enabled.
- It asks again when the mod's assemblies change (by hash).
- The loader rejects path traversal and symlinks anywhere inside mod folders, and parses manifests with size and depth bounds.
- No mod browser or auto-download is built.

## I6. Scripting backend

See [desktop scripting backend](../../.agents/notes/proposed/architecture/2026-12-05-desktop-scripting-backend.md): desktop releases stay on IL2CPP during Unity 6.7 (`6000.7.0b11`) and target Unity 7.0 CoreCLR for code mods (6.7 desktop Mono is only an optional fallback gated on statistical replay equivalence).

- **iOS, Android, Web** stay IL2CPP. The loader detects code mods (`assemblies` non-empty or `.dll` files in the mod folder) and shows a localized notice ("Code mods are not supported on this platform"); Web compiles as vanilla-only with a dedicated "Mods cannot be installed on the web build" notice.
- **CoreCLR (Unity 7.0):** run a spike as soon as I4 exists, on the 6.7 experimental CoreCLR player in a throwaway worktree. It builds the sample mod and checks that a Harmony prefix and postfix on a game method fire, including on a method inlined at the call site.
  - Harmony 2.3+ targets .NET Core through MonoMod.Core, so this is likely to work. The open questions are whether Unity's CoreCLR host allows dynamic code generation and how its tiered JIT handles inlining.
  - Fallbacks, in order:
    1. MonoMod.RuntimeDetour directly.
    2. Mark patch-worthy methods `[MethodImpl(NoInlining)]` (only the documented patch targets).
    3. Load-time IL weaving: a launcher step rewrites `RiseAndSwine.Game.dll` with Mono.Cecil before start, applying patches declared by mods. Mixin-style, slower to iterate, but independent of runtime detours.
  - If no rung works, 7.x ships with data mods and the SemVer API only (no Harmony), and the last 6.7 desktop build stays the supported target for patch mods.
  - The 7.0 canary CI job runs the spike's test so a regression is noticed early.
- **Qualify in the packaged player, not the Editor.** Check prefix, postfix and a transpiler; two mods patching one method with priorities; repeated calls after JIT warm-up; and a call through an inlining-prone caller. Run these in the signed release-format macOS app, because Editor-only success proves nothing about hardened-runtime restrictions.

## Data mods on IL2CPP, localization, UI, tests

Data-only mods (platform-scoped AssetBundles using existing game component types, plus JSON localization tables) are the only mods delivered during Unity 6.7 and land before code-mod assembly loading (which waits for I6):

- **Localization (I5 L4, implemented):** `localization/<locale>.json` holds a flat table of the mod's own keys (`bigwheels:part.name`) and explicit vanilla key overrides. Stage 1 validates every table (`ModLocalizationLoader`); stage 2 publishes them in load order (`ModLocalization`), and `Localizer` lays them over the vanilla texts. A new key falls back to the mod's `en-EN` text; an override applies only in the locales the mod translates; when two mods override the same text, the later one wins with a warning.
- **UI:** new screens (Mods page) use UI Toolkit inside the settings panel, with all player-facing text localized in all 8 languages.
- **Testing:** strict replay with no mods must equal the hashes from before the loader existed, proving the loader is inert when empty; a validation mod (`slice`) grows step by step across content types.

## Milestones (each is one or more PRs; each must keep the replay hashes)

1. **Phase H done:** names and namespaces stable.
2. **Assemblies:** asmdef split (H4d) and the `RiseAndSwine.Modding` skeleton. The Modding API snapshot and version check are done (namecheck check 19, `expected/modding-api.txt`); the Game API snapshot (check 33) comes with H5 step 4 and the first `harmony-targets.txt` after its step 4d; the release baseline comes with milestone 10.
3. **Registries:** `ResourceId`, `Registry<T>`, the `LegacyPartType` table, `PartDefinition` built in memory from `GameData.m_parts` (`Id` + `Prefab` only) and the call sites migrated; I3 turns the definitions into assets with order and reactions, and I5 adds the contraption `part` attribute.
4. **Level baking:**
   - Build the baker and run the pilot with both loaders selectable. Done: the baker, `LevelLoader.DataSource`, `PhysicsReplayTests.BakedPilotLevelsMatchBytes`, the compact format, deterministic rebakes and the initializer audit (`LevelInitReads`). I3 step (d) deleted the baker, the source switch, the pilot check and the rebake tests; the compact format and the audit (now against `tools/namecheck/level-set-members.txt`) stay.
   - Convert all 277 levels, add `LevelDefinition`/`EpisodeDefinition`, and prove hash and screenshot equality. Done: all 277 levels are baked and every unit switched to its baked levels after it loaded the same scene, PhysX state and strict replays from its baked prefab as from its binary data (`PhysicsReplayTests.BakedLevelsMatchBytes`, since deleted). Still to do: the bundle placement (section seven of the baked levels note).
   - Then delete `ObjectDeserializer` and the `.bytes` files. Done (I3 step (d)), with the baker, the level source checks and the race and sandbox bundles that held only level data.
5. **Public API (I4, after I6, merged together with loader step C1):** `Mod` and `ModContext`, the five public events with the `EventManager` hook and the bridge, and `ModServices` with `ILocalization` and `ISettingsUi` (a settings section). No replaceable service yet. Mod localization tables are loader step L4.
6. **Desktop JIT backend (I6):** CoreCLR verification on Unity 7.0 (or Mono if delivered earlier), statistical comparison.
7. **Loader (L1–L7, then C1–C2):**
   - **L1 (done):** `RiseAndSwine.ModLoader` (`ModManifest`, `ModManifestParser`, `SemVer`, `VersionRange`, `ModPathSafety`, `ModDiscovery`, `ModResolver`, `ModLoaderCapabilities`) and EditMode error/ordering tests (`RiseAndSwine.ModLoaderTests`).
   - **L2–L7 (IL2CPP mainline):** `WPFPrefs.SaveRoot` and mod profiles, `InstallId`, UI Toolkit Mods page, mod localization tables + in-repo mod workspace (`slice` steps 1–4), parts, levels/episodes/overrides, mobile file access.
   - **C1–C2 (after I6):** code-mod assembly loading, `Mod` lifecycle, Harmony, `RS_CODE_MODS`, `slice` step 5 in a release-format macOS player.
8. **In-repo mod workspace and validation slice:** `Assets/Mods/slice/` built by `ModWorkspaceBuilder` and tested in PlayMode checks.
9. **CoreCLR spike:** runs alongside 6–8 and feeds the 7.0 canary.
10. **Public mod launch:** export standalone SDK template project, freeze `ModdingApi` at `1.0.0`, and publish `harmony-targets.txt` baseline.

## Risks

| Risk | Mitigation |
|---|---|
| Baked levels differ subtly (activation order, `Awake` timing, float round-trips in transforms) | Equality gate on replay hashes for every level and solution. The baker reuses the real loader instead of reimplementing it. |
| Part capability flags miss a special case hidden in one of the five if-chains | Migrate the five if-chains with the replay tests. Keep concrete `PartIds` comparisons where a flag would be speculative. |
| Mono vs IL2CPP floating point changes feel | Statistical tests per level. If a level regresses, investigate before switching. Keep the IL2CPP desktop build available as a "vanilla" download if needed. |
| Harmony unusable on Unity CoreCLR | Fallback ladder in I6. 7.0 is not adopted for the main line until one rung works. |
| Mods depend on internals that later change | `harmony-targets.txt` diffs and deprecation stubs for renamed patch targets. |

## Decision record

Two architects wrote proposals independently: [Claude](proposals/modding-proposal-claude.md) and [GPT-6.2 Sol](proposals/modding-proposal-gpt.md). They agreed on most of the design:
- string IDs `namespace:path` with `rs` for vanilla and a frozen legacy table;
- vanilla progress keys left unchanged;
- part definitions as ScriptableObjects with physics left on the prefabs;
- levels baked to prefabs behind `LevelStub`;
- AssetBundles, not Addressables;
- the Modding/Game/Desktop/ThirdParty split;
- typed events on top of `EventManager`;
- SemVer for the API and an unstable Harmony tier;
- manifests with a topological load order, and changes applied on restart;
- Mono on desktop, gated by the statistical physics tests;
- an early CoreCLR spike.

Where they differed, this document takes:

| Topic | Decision | From | Why |
|---|---|---|---|
| Level bake initialization | Keep the original instantiation groups and `OnDataLoaded` boundaries; three-level pilot; both loaders selectable until parity | GPT | Verified: `LevelManager.Awake` and `Bridge.Awake` branch on `LevelLoader.IsLoadingLevel()`, and `OnDataLoaded` is sent per object. A single `LevelRuntimeInit` (Claude) would change what initializers see. |
| Mod saves | Separate mod profile chosen before saves open; vanilla save untouched | GPT | Claude's proposal let vanilla contraption files carry mod part IDs, contradicting its own "clean vanilla save" rule. |
| Missing parts in a contraption | Do not build and do not touch the file | GPT | Keeping opaque XML (Claude) still built a partial contraption that autosave could overwrite. |
| Desktop assembly | Overlay/input seam before the asmdef split | GPT | Verified cycle: `GuiManager.cs:352-360` and `KeyListener.cs:63` call `DesktopSettingsPanel`. |
| Trust prompt | Name the mod, re-ask when its assemblies change | GPT | Small cost, clearer consent. |
| Modding API and Unity types | `RiseAndSwine.Modding` may reference UnityEngine | Claude | Content definitions are ScriptableObjects and every mod is built against Unity; a Unity-free API (GPT) would need parallel DTOs for no gain. |
| Mod events | Synchronous, with per-handler exception isolation | Claude | Deferring delivery to the next update (GPT) makes vetoes impossible and surprises modders used to Minecraft/Forge-style buses. Mods that affect physics are the mod author's choice. |
| Competing overrides | Load order wins with a warning; the player can reorder | Claude | Simpler than a per-conflict selection UI (GPT), and it matches how players already think about load order. |
| Harmony targets | Publish the full signature diff of `RiseAndSwine.Game` each release, from the public mod launch | Claude | A short list of "common" targets (GPT) leaves most patchers without notice of breakage. Before the launch the diff is noise (I4 note). |
| Online in modded play | Unchanged (read-only everywhere) | Claude | Phase C already makes online read-only, so nothing a mod does can reach other players. |
| CoreCLR fallback | MonoMod.RuntimeDetour, `NoInlining` on the documented patch targets, Cecil load-time weaving; else 7.x without Harmony and 6.7 kept for patch mods | Both | GPT's "keep 6.7 for Harmony" is the final fallback after Claude's ladder. |
| Qualification | In the packaged, signed player, not the Editor | GPT | Hardened-runtime and JIT behaviour differ from the Editor. |
