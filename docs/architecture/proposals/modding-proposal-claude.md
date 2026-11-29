# Modding architecture: proposal (Claude)

Status: proposal for GOAL.md phase I, written independently of the GPT proposal. Paths below are relative to `Assets/Scripts/Assembly-CSharp/` unless they start with `Assets/`.

## Principles

1. **Vanilla behaviour is the reference.** Each milestone below has to reproduce the strict physics replay hashes and the screenshot diffs of the milestone before it. The only exception is the scripting backend switch, which is judged with the statistical tests.
2. **No integer is persisted for content.** IDs are strings. Legacy integers exist only in one frozen compatibility table.
3. **Two tiers.** `RiseAndSwine.Modding` is the stable, SemVer-versioned API. Everything else is "patch it with Harmony at your own risk", but its names stay stable after the rename phase (H), and every release publishes a diff of patchable signatures.
4. **Prefer what Unity already gives us.** Use ScriptableObjects, prefabs and AssetBundles. Avoid new frameworks (Addressables, DI containers, JSON schemas) unless they remove more code than they add.

## I2. Open registries

### IDs
`ResourceId` is a readonly struct `namespace:path`. The namespace matches `[a-z0-9_]+` and the path `[a-z0-9_./-]+`. Vanilla uses the namespace `rs`; a mod uses its manifest ID. Examples: `rs:balloon`, `rs:episode_1/level_05`, `rs:achievement/well_grounded`.

`ResourceId` parses once, compares ordinally and serializes as its string. A `[ResourceIdField]` property drawer edits it in the Inspector.

### Registry
`Registry<T> where T : ContentDefinition` is a `ScriptableObject`-based definition keyed by `ResourceId`. Its lifecycle:

1. **Bootstrap:** before the first scene, a `RuntimeInitializeOnLoadMethod(BeforeSceneLoad)` hook builds the registries.
2. **Vanilla:** register in the order of the vanilla catalog asset, which keeps today's order (`GameData.m_parts`, `PartOrder.bytes`).
3. **Mods:** register in the mod load order (topological by dependency, ties broken by mod ID).
4. **Freeze:** after freezing, the registry is read-only. Lookups go through a dictionary; enumeration keeps registration order. Runtime indices are never persisted or sent anywhere.

The registries are `Parts`, `Levels`, `Episodes`, `Achievements`, `LocalizationTables` and `Backgrounds`. Today these are found by `Resources.Load` paths (`GameManager.cs:917`, `Environment/Background/<name>`).

### Parts and the legacy enum
`BasePart.PartType` (`BasePart.cs:1023-1075`) has implicit values 0..49. Inserting a value today would silently renumber saves.

1. Freeze it as `LegacyPartType` with explicit values (`Balloon = 1`, …, `TimeBomb = 48`). Its only consumers are the compatibility table and the readers of old data.
2. Each `PartDefinition` carries `legacyType` (nullable) and `legacyName` (the enum spelling that save keys use: `part_Balloon`, `IsPartTutorialShown_Balloon`, `LastUsed_Balloon`; see `GameProgress.cs:676-725`, `PartBox.cs:13`, `CustomizationManager.cs:333`).
3. The 154 hard-coded uses (top files: `Contraption.cs` 62, `PartListing.cs` 37, `ConstructionUI.cs` 15) become one of three things:
   - comparisons against `PartIds.Balloon` constants (`static readonly ResourceId`);
   - capability flags on the definition. Many `switch`es ask "is this an engine/wheel/balloon-like part"; those become `PartDefinition.Category` and tags. This is what lets a modded part behave like a vanilla one without patching every switch;
   - polymorphism on the part's component, where a switch really dispatches behaviour.

### Persistence
- **Contraption XML** (`ContraptionDataset.cs:39-40`, written in `Contraption.cs:597`, `GameMode.cs:400`): add attribute `part="rs:balloon"` and keep writing `partType="1"` for vanilla parts.
  - An old build can still read a new vanilla save. Readers prefer `part` and fall back to `partType`.
  - Units whose part is not registered (a mod was removed) are kept as opaque XML and written back unchanged. The contraption shows a "missing parts" badge instead of losing them.
  - The 608 + 31 bundled blueprint `.bytes` stay as they are. They contain vanilla ints only, read through the table.
- **GameProgress:** vanilla keeps its existing key strings exactly. `PartDefinition.LegacySaveName` produces `Balloon` for vanilla and the full ID for mod parts. Mod parts' progress lives in a separate file (I5), so a vanilla build reading `Progress.dat` never meets an unknown key.
- **Level data:** `m_partTypeCounts`, `m_partsToUnlockOnCompletion` and `m_extraPartsForSecondStar` (`LevelManager.cs:1546,1619,1625`) store enum ints inside `.bytes`. They are converted to `ResourceId` lists during level baking (I3), so after I3 no level contains a part integer.
- **Skins:** custom parts are keyed by prefab name (`CustomizationManager.cs:6-75`). They become `SkinDefinition`s (`rs:balloon/gold`) with `legacySaveName` = today's prefab name, so unlock state carries over unchanged.

The same pattern applies to levels (`Level_05` scene names are save keys: `<scene>_stars`, `<scene>_completed`, `GameProgress.cs:145-387`; `LevelDefinition.legacySaveName = "Level_05"`), achievements (`Achievements.xml` ids) and localization keys.

## I3. Content as data

### Part definitions
`PartDefinition : ScriptableObject` holds:
- the ID, the legacy fields, the prefab reference and its skins;
- the tier, the category and tags, and the construction-grid icon;
- the build-menu order (from `PartOrder.bytes`) and the pig reactions (from `PartReactions.bytes`);
- unlock rules and loot-crate eligibility.

Physics parameters stay on the prefab's components. Moving them would change serialization and risk behaviour for no gain. This replaces `GameData.m_parts` (a linear scan, `GameData.cs:208`), `GameData.m_customParts`, `PartOrder.bytes`, `PartReactions.bytes`, and the `ValidPart` exclusions in `PartListing.cs:363`.

### Levels: bake to prefabs, keep the scene flow
Today a level is a `*_loader.prefab` in `Resources/levels/`. Its `LevelLoader` reads a `.bytes` blob from an episode bundle, instantiates prefabs by index, builds e2d terrain meshes and applies reflection-based overrides through `ObjectDeserializer` (`LevelLoader.cs:65-258`, `ObjectDeserializer.cs`). The `LevelStub` scene instantiates the loader (`LevelStub.cs:5-10`).

**Bake each level into a level prefab**, not a scene:
- The `LevelStub` scene and its loading flow stay, so the singleton, loading-screen and `GameState` logic is untouched (`Loader.cs:31-113`).
- Prefabs are what the game already instantiates per level, so ordering and `Awake` timing stay close to today.
- 277 prefabs are diffable YAML, editable in Prefab Mode, and can go into AssetBundles one per episode as now.

The baker is an Editor tool that runs the real `LevelLoader` and `ObjectDeserializer` in the Editor and saves the result with `PrefabUtility.SaveAsPrefabAsset`:
- e2d terrain meshes become `Mesh` assets next to the prefab.
- Control textures become texture assets.
- References resolve to the same assets.
- Two runtime behaviours must survive the conversion. First, the deserializer activates objects in a specific order and `LevelManager` receives `OnDataLoaded` by `SendMessage` (`LevelLoader.cs:197`). The baked prefab keeps the same hierarchy order and a `LevelRuntimeInit` component calls the same initialisation explicitly. Second, `LevelManager` fields that held `TextAsset` contraptions keep them as asset references.

`LevelDefinition : ScriptableObject` holds the ID, the episode, the label (`1-5`, `1-I`), the legacy scene name, the prefab reference, the star limits (today on `Episode` components, `Episode.cs`), the bundled contraptions (`m_oneStarContraption`, …) and the unlock rule. `EpisodeDefinition` replaces the six `Episode*Levels.prefab` and the hand-written index map in `Bundle.GetAssetBundleID` (`Bundle.cs:184-201`).

**Proof of equivalence:** for all 277 levels × both reference contraptions, the strict replay hash of the baked prefab must equal the hash of the `.bytes` path on the same backend, and the screenshot diff must be empty. Only then are `ObjectDeserializer`, `LevelLoader`'s reader, the `.bytes` files and the "names are data" level-field rule removed. After that, `m_targetTime`-style names are ordinary serialized fields protected by `[FormerlySerializedAs]` and the E1 YAML check.

### Bundles
Keep AssetBundles. One bundle per episode (definitions, level prefabs, comics), plus audio and music as today. A mod ships its own bundle(s) with its definitions, and the loader registers every `ContentDefinition` found in a mod bundle's catalog asset.

I rejected Addressables. Its catalog and label system duplicates the registries, adds a package and build step, and does not solve the hard part (IDs, ordering, save compatibility).

### Overriding content
A mod may add content freely. Replacing a vanilla definition is explicit: `ctx.Parts.Override(PartIds.Balloon, myDefinition)`.
- The override is recorded, and two mods overriding the same ID is a load-time conflict shown in the mods screen. The later one in load order wins, with a warning.
- Level replacement uses the same rule.
- Patching behaviour is Harmony's job, not the registry's.

## I4. Public API and assemblies

### Assembly split (asmdefs, after phase H adds namespaces)
| Assembly | Contents | References |
|---|---|---|
| `RiseAndSwine.ThirdParty.Spine`, `.E2d`, `.MentalTools` | upstream or untouched third-party code | Unity |
| `RiseAndSwine.Modding` | public API: `ResourceId`, definitions, registries, events, service interfaces, mod context, `[ModApi]` attribute | Unity only |
| `RiseAndSwine.Game` | all game code (namespaces `RiseAndSwine.Parts`, `.Levels`, `.Ui`, `.Progress`, …) | Modding, ThirdParty |
| `RiseAndSwine.Desktop` | trackpad, graphics pipeline, settings panel | Game, Modding |
| `RiseAndSwine.ModLoader` | discovery, manifests, assembly loading, Harmony | Modding, Game, `0Harmony` |
| `*.Editor`, `*.Tests` | baker, tools, tests | as needed |

The Game assembly references Modding, not the other way round: the API defines the contracts and Game implements them. A mod references `RiseAndSwine.Modding` (stable) and, if it patches, `RiseAndSwine.Game` (unstable).

### Events
`EventManager` already has typed events: marker interface, `Connect<T>`/`Send<T>`, 38 event types, 363 call sites (`EventManager.cs`). Keep the mechanism and move a curated set of event types into `RiseAndSwine.Modding.Events`:
- `LevelLoaded`, `LevelCompleted`, `ContraptionStarted`, `PartPlaced`, `PartRemoved`, `GameStateChanged`, `LocalizationReloaded`.
- Each gets a documented payload of IDs and read-only views, not raw `GameObject`s where avoidable.

Mod handlers are wrapped in try/catch with per-mod attribution, so one mod's exception does not break the game's own handlers. Game-internal events stay internal. A few cancelable "before" events are added only where a mod needs to veto something (`PartPlacing`), never in physics code.

### Services
`ModServices.Get<T>()` / `Replace<T>(T impl)` covers a short list of interfaces whose replacement makes sense: `IContraptionStorage`, `ILevelCatalog` (read-only), `IOnlineService` (the read-only REST client from phase C), `IAudioService`, `ISettingsUi` (for adding sections to the desktop settings panel and the cheats menu, which are list-driven today but private: `DesktopSettingsPanel.cs:239-244`, `CheatsUtility.cs:1340`).

Replacement is only allowed before the freeze, and two replacements conflict as with overrides.

### Stability policy
- `RiseAndSwine.Modding` follows SemVer. Its public surface is snapshot-tested with a `PublicAPI.txt` file generated by a Roslyn tool in CI (the E1 tool already parses the code), and any change needs a version bump and a changelog entry.
- For patchers, each release publishes `harmony-targets.txt`: every non-compiler-generated method signature in `RiseAndSwine.Game`. CI diffs it against the previous release, and the release notes list removed or renamed targets. Renames of patchable methods after the public mod launch need a deprecation cycle: keep the old method as a forwarding stub for one minor version.
- `[ModApi]` marks members of Game that are effectively public (safe hooks), so modders know which internals the project tries to keep stable.

## I5. Mod loader

**Discovery:** `<persistentDataPath>/mods/<folder>/mod.json`, plus `Mods/` next to the executable for portable installs.

```json
{
  "id": "bigwheels",
  "version": "1.2.0",
  "name": "Big Wheels",
  "authors": ["…"],
  "game": ">=1.0.0 <2.0.0",
  "api": "^1.0.0",
  "dependencies": { "otherlib": "^0.3.0" },
  "loadAfter": ["somemod"],
  "assemblies": ["BigWheels.dll"],
  "bundles": ["bigwheels"]
}
```

**Load sequence:**
1. Parse every manifest and validate the ID, versions and API range.
2. Sort topologically. Cycles and missing dependencies disable the mods involved.
3. Load the assemblies. On Mono this is `Assembly.LoadFrom`; on CoreCLR it is a collectible-free `AssemblyLoadContext.Default` load, because unloading is not supported.
4. Instantiate the type implementing `IMod`. Then:
   - `OnRegister(ModContext)` registers content and services;
   - the registries freeze;
   - `OnLoaded(ModContext)` subscribes events and applies Harmony patches through `ctx.Harmony` (its ID is the mod ID).

The loader runs from the same `RuntimeInitializeOnLoadMethod(BeforeSceneLoad)` bootstrap that builds the vanilla registries. This is required because `ComponentHelper.GetComponentTypeByName` caches all assemblies on first use (`ComponentHelper.cs:8-30`) until `ObjectDeserializer` is removed.

**Failure isolation:** any exception during a mod's phase disables that mod for the session, logs it with the mod ID, and shows it on the Mods screen. A new UI Toolkit screen lists mods, their state, errors and conflicts, with enable/disable. Changes take effect on restart, because Harmony patches and loaded assemblies cannot be reliably removed.

**Saves:**
- Vanilla files (`Progress.dat`, `Settings.xml`, `Achievements.xml`, `contraptions/`) never contain mod-only data, so a vanilla build or an uninstall leaves a clean save.
- Mod data goes to `<persistentDataPath>/modsave/<mod id>/`, through `ctx.Storage` (a key-value store in the same `SettingsData` format, unencrypted).
- Contraptions with mod parts keep the vanilla file with `part` IDs, as in I2.
- The game shows "modded" in the version label when code mods are active.

**Mod SDK:** a template Unity project (`tools/mod-sdk/`, generated per game release) that contains the `RiseAndSwine.Modding` reference assembly, stripped reference assemblies of Game for patchers, a build menu that builds the mod's bundles for the target platform and writes `mod.json`, and a sample mod (a new part, a level, a Harmony patch). CI builds the sample mod and runs a PlayMode test that loads it, so the SDK cannot rot.

**Security:** be honest. A code mod runs with the game's full permissions, and there is no sandbox. The Mods screen says so the first time a code mod is enabled. No mod browser or auto-download is built.

## I6. Scripting backend

- **Desktop** (macOS, Windows, Linux) switches from IL2CPP to Mono on 6.7 once the loader exists. Harmony 2.x works on Unity Mono.
  - The IL2CPP native-cache machinery in CI goes away.
  - The statistical physics tests (N seeds per level) must show no significant pass-rate change between IL2CPP and Mono. Strict hashes are kept per backend from then on.
- **iOS, Android, Web** stay IL2CPP. The loader detects `mod.json` folders with assemblies and shows a localized notice ("Code mods are not supported on this platform"); it then loads nothing.
  - Data-only mods (bundles with definitions that use only existing component types) are technically loadable on IL2CPP. They come in a later phase, after the desktop path is proven, behind the same manifest with `"assemblies": []`.
- **CoreCLR (Unity 7.0):** run a spike as soon as I4 exists, on the 6.7 experimental CoreCLR player in a throwaway worktree. It builds the sample mod and checks that a Harmony prefix and postfix on a game method fire, including on a method inlined at the call site.
  - Harmony 2.3+ targets .NET Core through MonoMod.Core, so this is likely to work. The open questions are whether Unity's CoreCLR host allows dynamic code generation and how its tiered JIT handles inlining.
  - Fallbacks, in order:
    1. MonoMod.RuntimeDetour directly.
    2. Mark patch-worthy methods `[MethodImpl(NoInlining)]` (only the `[ModApi]` set).
    3. Load-time IL weaving: a launcher step rewrites `RiseAndSwine.Game.dll` with Mono.Cecil before start, applying patches declared by mods. Mixin-style, slower to iterate, but independent of runtime detours.
  - The 7.0 canary CI job runs the spike's test so a regression is noticed early.

## Data mods on IL2CPP, localization, UI, tests

- **Localization:** `Localizer` (`Localizer.cs:196-206`) gets `RegisterTable(locale, IReadOnlyDictionary<string,string>)` for namespaced keys (`bigwheels:part.name`). Mods ship CSV or JSON tables in their bundle. Vanilla keys stay as they are.
- **UI:** new screens (Mods list) use UI Toolkit like the settings panel. The desktop settings panel and the cheats menu get a registration hook (`ISettingsUi`) so mods can add a section; cheats stay available to everyone (GOAL.md §5.1).
- **Testing:** strict replay with no mods must equal the hashes from before the loader existed, which proves the loader is inert when empty. Each Modding API feature gets a PlayMode test driven by the sample mod.

## Milestones (each is one or more PRs; each must keep the replay hashes)

1. **Phase H done:** names and namespaces stable.
2. **Assemblies:** asmdef split, `RiseAndSwine.Modding` skeleton, `PublicAPI.txt` and `harmony-targets.txt` tooling.
3. **Registries:** `ResourceId`, `Registry<T>`, `LegacyPartType` table, `PartDefinition` assets generated from `GameData`/`PartOrder`/`PartReactions`, call sites migrated, contraption `part` attribute.
4. **Level baking:** baker, 277 level prefabs, `LevelDefinition`/`EpisodeDefinition`. Hash and screenshot equality is proven, then `ObjectDeserializer` and the `.bytes` files are deleted.
5. **Public API:** events, services, settings hooks, localization tables.
6. **Mono on desktop:** statistical comparison, then switch; drop the IL2CPP caches from CI.
7. **Loader:** manifests, ordering, assemblies, Harmony, Mods screen, mod storage, the IL2CPP notice.
8. **SDK and sample mod:** CI-built sample mod, documentation for modders.
9. **CoreCLR spike:** runs alongside 6–8 and feeds the 7.0 canary.
10. **Public mod launch:** freeze `harmony-targets.txt` as the baseline.

## Risks

| Risk | Mitigation |
|---|---|
| Baked levels differ subtly (activation order, `Awake` timing, float round-trips in transforms) | Equality gate on replay hashes for every level and solution. The baker reuses the real loader instead of reimplementing it. |
| Part capability flags miss a special case hidden in a `switch` | Migrate per switch with the replay tests. Keep `legacyType` comparisons where a flag would be speculative. |
| Mono vs IL2CPP floating point changes feel | Statistical tests per level. If a level regresses, investigate before switching. Keep the IL2CPP desktop build available as a "vanilla" download if needed. |
| Harmony unusable on Unity CoreCLR | Fallback ladder in I6. 7.0 is not adopted for the main line until one rung works. |
| Mods depend on internals that later change | `harmony-targets.txt` diffs, `[ModApi]` markers, deprecation stubs for renamed patch targets. |
