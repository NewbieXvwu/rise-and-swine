# Phase H — make the game code readable

Base implementation PRs on current `main`. The source citations below use [`ad5eeebf`](https://github.com/NewbieXvwu/rise-and-swine/tree/ad5eeebf), Unity `6000.7.0b11` (`ProjectSettings/ProjectVersion.txt:1`). The [original inventory](https://github.com/NewbieXvwu/rise-and-swine/blob/729a1ae77a42e8433af56f2aa4b3e8d8c0f393fd/docs/plans/phase-h.md#appendix-a--subsystem-file-roster) is a starting point for file ownership. Refresh each slice against current callers, especially Desktop, UI and shop. C# paths without a prefix start at `Assets/Scripts/Assembly-CSharp/`.

## Starting point

Input System [#36](https://github.com/NewbieXvwu/rise-and-swine/pull/36), typed messages and event enums [#39](https://github.com/NewbieXvwu/rise-and-swine/pull/39), URP [#32](https://github.com/NewbieXvwu/rise-and-swine/pull/32), level teardown [#49](https://github.com/NewbieXvwu/rise-and-swine/pull/49) and the product/save-folder change [#51](https://github.com/NewbieXvwu/rise-and-swine/pull/51) have landed. Preserve the new input paths, typed dispatch order and enum values, camera stacks and RCAS, teardown ordering and macOS bundle-ID save path. The separately proposed timestep and dynamic-object order fixes change behaviour and have their own acceptance criteria. [Decision notes](../../.agents/notes/)

As of 2026-11-30, [#48](https://github.com/NewbieXvwu/rise-and-swine/pull/48) is open and conflicts with `main`. H1 and H2 can start using the checked-in strict baseline. If #48 lands during H, rebase code PRs and use the baseline and recipe from the merged revision. The candidate isolates each attempt in a fresh physics scene and covers 277 levels and 607 blueprints in about 2.5 minutes. Confirm the merged coverage before quoting it. The `chore/guard-names-before-h` work was local when checked and gates the relevant H3 renames below.

## PR order and acceptance

Use one PR per slice, with roughly 1,500 added plus deleted lines as the review limit for H2 and H3. Assign shared declarations and their callers to one PR at a time. Parallel work requires disjoint files and serialized data. Schedule repository-wide formatter, API updater and reserialization passes one at a time with all other source/asset work paused. Keep each mechanical commit separate, then record its final landed SHA in `.git-blame-ignore-revs` in a follow-up commit. Use the single integration Editor for validation.

Every implementation PR runs `python3 -I tools/check.py` with .NET 8 available and the CI Namecheck self-test. The maintainer runs `tools/ci/local-unity-check.sh <pr>` for compile, EditMode, PlayMode and splash → main menu → 1-1 smoke. It posts `local-unity-tests`. Use the strict replay included in PlayMode when it matches the checked-in recipe. On the pre-#48 baseline, use the fresh batch comparison in the [replay README](../../tools/physics-replay/README.md) when resident results differ. That baseline covers 142 levels and 314 blueprints in episodes 1–3. Hold Unity version, architecture, staged bundles, seed and timestep fixed. Compare exact trajectory hashes, step count and completion. Resolve mismatches before merging and keep the accepted baseline fixed for refactors. Use targeted screenshots for a changed rendered path, with matching capture settings and noise calibration. Capture a new URP reference on the post-teardown base when needed. [Local script:62–115](../../tools/ci/local-unity-check.sh#L62) · [Screenshot procedure](../../tools/screenshots/README.md)

| Order | Scope and owner | Additional evidence |
|---|---|---|
| H1.1–H1.4 | Claude runs the tools. Land `.editorconfig` and whitespace first, then redundant `this.`, then safe `base.` / Unity qualifiers, then proven delegate assignments. Start each pass in Audio or a comparably small subsystem before widening. | Compare compiler output as described below. Exercise touched delegate subscriptions. |
| H2 | DeepSeek renames locals by subsystem. Start separate Audio, Desktop and Progress pilots. Then Parts and Construction, Levels and Campaign, Cake Race, UI, Rewards, Camera and Core. Slice `Contraption` into grid/build, assembly and running/physics, and `LevelManager` into loading/preview and runtime. Split UI into widgets, menus and localization, and Rewards into daily, wheel/crates and shop/customization. | Roslyn symbol rename with strings/comments off, plus review of `nameof`, inferred anonymous/tuple names and caller-argument expressions. Keep any externally observed spelling explicit. Parameters, members and labels belong to later PRs. |
| H3 | Claude lands or approves the guard and alias foundations with cross-provider review. DeepSeek can take private batches clear of the seven name contracts. Start Audio/desktop, then UI, Rewards, Campaign, Camera and Cake Race in separate PRs. Do shared Parts, Construction, Levels and Core names with their callers after local batches on those files. | Review references and data bindings. Load affected old assets or levels and exercise the real receiver. Save changes use SaveCompat fixtures. Use targeted visual comparisons when an animation binding or rendered path changes. |
| H4 | DeepSeek takes bounded control-flow and constant PRs. Claude owns WPF cache migration, namespace moves and assembly preparation, with cross-provider review for the data contracts and other high-risk changes. Split related changes by owning subsystem. | Targeted Play smoke for control flow outside replay coverage. Use screenshot comparisons for camera, UI and renderer work. Check real imports, bundle loads and player builds for changed script identities. |
| H → I | Claude lands vendor isolation and the Game/Desktop/Modding split as separate PRs at the first Phase I milestone, per the agreed architecture. | Run script binding/import checks, restage bundles, boot the packaged macOS player, compile iOS and report the Unity 7 canary in an isolated copy. |

## H1 — formatter and mechanical rewrites

**Status: complete.** Whitespace (H1.1, [#75](https://github.com/NewbieXvwu/rise-and-swine/pull/75)), redundant `this.` (H1.2, [#79](https://github.com/NewbieXvwu/rise-and-swine/pull/79)), `base.` and `UnityEngine.Object.` (H1.3, [#80](https://github.com/NewbieXvwu/rise-and-swine/pull/80)) and `Delegate.Combine/Remove` (H1.4, `chore/h1-delegate-assignment`) have landed, each as one tool-output commit listed in `.git-blame-ignore-revs`, with the proof tooling fixes of [#76](https://github.com/NewbieXvwu/rise-and-swine/pull/76). The tools, the exact command of each pass and its acceptance check are in [`tools/format/README.md`](../../tools/format/README.md); the sites each pass left alone are listed in its PR. The rest of this section is the plan the passes followed.

Scope `.editorconfig` and the formatter's `--include` list to tracked first-party C#. Use `indent_style = tab`, `indent_size = tab` and `tab_width = 4`. Preserve BOM, line endings, strings, comments and directives. Leave `charset` and `end_of_line` unset for the mixed legacy tree. Exclude generated sources, `Spine/`, `SharpJson/`, `MentalTools/`, `e2d*.cs`, `Assembly-CSharp-firstpass/` and any remaining vendored source. The PlayFab REST client is first-party. Limit whitespace edits to code trivia with no line moves. For `this.`, configure `dotnet_style_qualification_for_field`, `_property`, `_method` and `_event` as `false:suggestion` (full prefix on each key). Enable only the selected rule in each invocation.

Generate Unity IDE project files from External Tools in the maintainer's existing Unity worktree using its configured C# editor integration, or use `UnityEditor.SyncVS.SyncSolution` there in batch mode with the resident Editor closed. Keep generated projects out of Git. If the IDE workspace lacks valid bindings, export the actual Unity compiler inputs in the integration worktree (`CompilationPipeline.GetAssemblies` and Bee compiler response files). Build a temporary SDK project per assembly with the same exact sources, references, defines, language version, framework and compiler switches, including player defines for touched conditional branches. Use explicit compile items and reference paths and disable SDK-generated assembly attributes and implicit usings. A source-only Linux CI checkout runs the existing checks and needs no Unity solution. A temporary project on another host needs access to those exported references and inputs before running semantic fixes. [Unity compilation inputs](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Compilation.CompilationPipeline.html) · [Formatter command](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format)

```sh
dotnet format whitespace "$solution" --include "${first_party_files[@]}"
dotnet format style "$solution" --diagnostics IDE0003 --severity info --include "${first_party_files[@]}"
dotnet format style "$solution" --diagnostics IDE0002 --severity info --include "${first_party_files[@]}"
```

`--severity` is the lowest severity that gets fixed, and a diagnostic below it is skipped without a message. IDE0003 is a `suggestion` through `.editorconfig`. IDE0002 defaults to `hidden`, and .NET 8's `dotnet format` rejects `--severity hidden`, so `tools/format/run_format.py` gives its generated projects a rule set that reports the pass's `--diagnostics` as info; both passes then run with `--severity info` on .NET 8 and 10. IDE0002 also drops type qualifiers of static members and inferable type arguments; `run_format.py --allow-prefix` keeps only the intended qualifier drops and reverts the rest. The script reports how many files each pass changed.

| Pass | Boundary |
|---|---|
| Whitespace and `this.` | Keep qualifications that disambiguate a declaration, such as `PartPlacedEvent.cs:9`. Review active and inactive branches and reject token changes in the whitespace commit. |
| `base.` and `UnityEngine.Object.` | Keep only simplifications with unchanged binding and dispatch. `CakeRaceMode.cs:231` and `NotificationPopup.cs:31` intentionally call base implementations. `ConstructionUI.cs:1133` needs an unambiguous Unity receiver. Take only the intended IDE0002 edits. |
| `Delegate.Combine/Remove` | Use a narrow Roslyn rewrite for a local or concrete delegate field with the same stable read/write receiver and overload. Preserve invocation order, duplicate removal and reset semantics. Keep saved-delegate, property/event-accessor or repeated receiver cases for separate review (`AlienCustomizationManager.cs:13`). |

Compile base and candidate with the same Unity managed compiler inputs for Editor and affected player configurations. Compare normalized IL and declaration metadata in affected assemblies using ILSpy IL output or Mono.Cecil. Ignore build identity/debug-path noise and resolve metadata tokens to their targets. Compare opcode/operand sequences, branches, exception regions, signatures and attributes, and retain the comparison with the PR. Leave a rewrite for separate review if emitted code or binding differs. In particular, forbid blanket null and boolean simplification on Unity objects (`WPFMonoBehaviour.cs:7–69`).

## H3 — names stored in data

Land the guard work before any batch that touches its targets. That work covers Unity animation events and curve bindings, `InactiveButton`'s private field reflection, unknown `ObjectDeserializer` component types, `MethodCaller.SetMethod` call sites (`nameof` plus Roslyn rule), `XmlAttribute` short-name handling and the `PartType` snapshot, `Progress.dat` key families, and MonoScript bindings. Confirm the merged checks against their targets before relying on them. Until then, private batches with no affected data contract can proceed.

| Lookup | H3 boundary |
|---|---|
| CLR names used by reflection, animation callbacks/field curves, serializers and tests | Guard before renaming the affected symbol. Cover any remaining typed config DTO field names (for example the explicit `BuildConfiguration` name switch in `BuildConfigurationReader.cs`), XML names inferred from types (`SettingsData.cs:138`), and strings built from a symbol or enum. Preserve the old wire name explicitly and exercise old input in the owning PR. |
| `Transform.Find` / `GameObject.Find` (inventory: 444 / 77), Resources and AssetBundle paths | Keep GameObject names, hierarchy, scene names and asset paths fixed throughout H. A future hierarchy or asset rename owns the corresponding path guard, including binary child names (`ObjectDeserializer.cs:12,61`), animation transform paths, scene-derived save keys and dynamic bundle paths. |
| Spine animation/skin/event strings, localization keys, sprite IDs, config keys, tags/layers and `Shader.Find` | Keep existing strings and producer data fixed. Guard them in a content migration that changes the lookup key. If a planned C# rename changes a derived string, apply the first row for that site before merging. Keep the Spine event string even when renaming the C# callback that consumes it. |

For `MethodCaller` and `PullButton`, retain legacy names or migrate every stored target and matching caller together. Preserve the public `GetMethod` overload/parameter contract and the PullButton receiver set and order. Keep the typed Messages entry points and dispatch semantics. Freeze numeric values and persisted names for `EventProperty.EventType`, `UIEvent.Type` and `BasePart.PartType`. Preserve XML tags, save key families and the save directory. Add `[FormerlySerializedAs]` for renamed Unity fields and migrate affected clip property paths explicitly. Keep script GUIDs, and preserve the filename/class pairing if a script type moves. Use `[MovedFrom]` when Unity persists the old qualified type identity. Follow the [seven repository contracts](../../AGENTS.md#names-are-data-read-this-before-you-rename-anything) and [Namecheck procedure](../../tools/namecheck/README.md).

### Legacy level member names

1. **Foundation PR.** Define `[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = true, Inherited = false)]` on a sealed `LevelDataNameAttribute(string name)` with a read-only `Name`. Each attribute literal is an ordinal, case-sensitive name in the legacy payload and the single source for project-member aliases. `ObjectDeserializer` reads the attribute on the eligible reflected member. Namecheck's Roslyn type model reads the same syntax and feeds it into the binary checker only, separate from its Unity YAML model. Reject empty/duplicate aliases, alias collisions with another member's real name or alias, and properties the scalar loader cannot write. Check collisions on the effective inherited type, using the same instance binding and inherited visibility as reflection.
2. **Match each read path.** Resolve directly by the existing CLR rules first. Scalar lookup keeps direct field before direct property, then legacy field before legacy property. Generic/struct, array and animation curve paths accept fields only, including nested element reads and struct write-back. Keep preexisting engine-specific dispatch and precedence, skips, missing-member reports and order. Unity-owned members cannot carry this attribute. Keep their remaps with the engine handlers, including Keyframe native fields, Rigidbody/Behaviour, Camera, BoxCollider and Transform. The five known unresolved binary names must still be ignored. Sources: `ObjectDeserializer.cs:70–186,240–311,469–654`, `tools/namecheck/ObjectData.cs:453–579`.
3. **Pilot before batches.** Add both `[LevelDataName("m_targetTime")]` and `[FormerlySerializedAs("m_targetTime")]` when renaming the public field in `TimeChallenge.cs:24`. Compile and load a shipped old level to confirm the limit. Extend Namecheck's existing negative fixture to fail without the attribute and pass with it. Exercise old nested/array data before its first rename. Keep data-facing component short names in the initial pass. If a later rename needs a component alias, give it a separate PR that resolves both the attached-component and add-component paths together, preserving attached-first resolution and `OnDataLoaded`/joint initialization order. Keep known-miss keys stable too (`ObjectDeserializer.cs:21–65,295–309`, `ComponentHelper.cs:8–29`).

### Member batches for DeepSeek

The member rename tool and its guards are in place (`tools/format/README.md`, "Renaming members"; [H3 member rename guards](../../.agents/notes/implemented/process/2026-12-01-h3-member-rename-guards.md)). The Audio pilot is merged. A batch is one PR of at most about 1,500 changed lines. It follows the README workflow: `RenameMembers list`, a mapping, `apply`, three commits, the token proof and `compare_il.py --member-renames`.

**The goal (rewritten 2026-12-03).** When H ends, no first-party file reads like decompiler output. The earlier rule (move each class's fields to that class's majority style, and leave serialized fields alone) is withdrawn: 104 of the 617 classes with instance fields mix styles, and a per-class rule keeps the mix across the repository forever. The decision and the reasons are in the [H3 uniform naming note](../../.agents/notes/proposed/process/2026-12-03-h3-uniform-naming.md).

**One convention for all first-party code.**

- Private and protected instance fields: `m_camelCase`. Private static fields: `s_camelCase`. Constants and every other member: `PascalCase`. Locals and parameters: `camelCase`.
- A MonoBehaviour or ScriptableObject has no public fields. Inspector data is `[SerializeField] private` with a read-only property. Run-time state that other classes change becomes a property or a method. Plain data structs and DTOs may keep `PascalCase` public fields.
- Leading underscores (`_IsMusicPlaying`), misleading names and typos (`HandleKeyListenerkeyPressed`) are renamed as before.

**Serialized fields are renamed too.** The tool adds `[FormerlySerializedAs]`. The attribute is temporary:

1. Rename the serialized fields subsystem by subsystem. A field that an `.anim` curve binds needs its curve paths rewritten in the same PR, because curves ignore `[FormerlySerializedAs]`.
2. When every serialized field has its final name, run one Reserialize All in the 6.7 integration Editor, with all other work paused, and rebuild the AssetBundles.
3. A check confirms that no prefab, scene or asset still holds an old key, including the `propertyPath` of prefab overrides.
4. One separate commit then deletes every `[FormerlySerializedAs]`.

`[LevelDataName]` is used as described above. The level baker (Phase I, `docs/architecture/modding.md` milestone 4) writes the new field names into the baked prefabs, so the attribute is deleted together with `ObjectDeserializer`. Renames therefore do not wait for the baker, and the two can run in parallel.

**Fewer names in data.** `MethodCaller` and `PullButton.methodToCall` move to typed calls: an interface, or one small component per action, with an Editor script that migrates the prefabs. Not `UnityEvent`: it also stores the method name as a string (`m_MethodName`). Save files are read and written only through DTOs whose keys and XML tags are written explicitly on the DTO, so game classes can rename freely. Enum members that end up in save keys (`BasePart.PartType`) wait for the string IDs of I2.

**Rewrites that compile but change behaviour.** The style check rejects them:

- `?.`, `??` and `is null` on a `UnityEngine.Object`: they skip Unity's destroyed-object check.
- A mutating call (`Bounds.Encapsulate`, `Vector3.Normalize()`, `Set(...)`) on a struct property that used to be a public field: it changes a copy.
- A named physics constant as `static readonly`: use `const`, so the IL stays the same and `compare_il.py` proves it.

**A measurable finish.** A style check in `tools/namecheck` counts these marks of decompiled code: field names outside the convention, `num`/`flag` style locals, types without a namespace, public mutable fields on MonoBehaviour and ScriptableObject, public types without a summary comment, and the remaining `[FormerlySerializedAs]` and `[LevelDataName]`. Today's violations go into an allowlist, and `tools/check.py` lets the allowlist only shrink. H3 is done when the allowlist is empty.

**One subsystem at a time, completely.** Names are only part of it. Measured on `main` at `b7cbbcf3` (third-party code excluded): the 518 files at the root of `Assembly-CSharp/` have 692 comment lines in 92,000 lines (about 0.75 %, against about 10 % in `Desktop/`), none has a namespace, `num`/`flag` locals still have about 2,600 references, and old forms outnumber new ones (`get { return ... }` 529 against `=>` 183, `string.Format` 187 against `$""` 77, 207 anonymous `delegate`s, about 1,250 unnamed float literals). So a subsystem batch does, in order: locals, members, serialized fields, IL-neutral syntax modernisation, named constants, and summary comments on its types and non-trivial methods. Then the subsystem leaves the allowlist.

**Order.**

1. This rule, the style check and its allowlist.
2. Finish the migrations in progress (13 legacy Animation components in 10 files and TextMesh in 2 files at the H3 inventory). Spine batch 9 converted the remaining 18 prefabs and one scene; batch 10 removed the legacy runtime and SharpJson. Do not rename code that is about to be deleted.
3. Folder layout and namespaces (the H4 "Namespaces" row) as one serial mechanical pass before the large batches. Unity 6.7 has C# 9 and no file-scoped namespaces, so a namespace re-indents the whole file; later batches should start on the final layout. `internal` is decided with the asmdefs and the Modding API, because inside one assembly it changes nothing.
4. Subsystem batches. In parallel: level baking and typed `MethodCaller`.
5. Reserialize All, then delete `[FormerlySerializedAs]`.
6. Split the large classes and gather the global state as the I1 architecture decides.

Leave alone:

- every entry `list` gives a `note`, until its data contract is removed or guarded;
- names in the seven lists of `AGENTS.md` that the rename tool cannot protect.

Never add a line to `reflection-sites.txt` to get a rename through.

**The first three slices.** The counts come from `RenameMembers list` at `b5fd6cc2`: members the tool accepts, of which Unity serializes the second number. H2 already renamed the locals in these files.

1. **Rewards: shop and customization.** `Shop`, `CustomizationManager`, `AlienCustomizationManager`, `CustomizePartUI`, `CustomizePartWidget`, `CustomSpritePanel`, `CustomizationsFullCheck`. 78 accepted, 7 serialized. This slice touches the least data, and its names are mostly constants such as `ALIEN_CRAFT_CONFIG_NAME` and `NEW_PARTS_KEY`, plus inconsistent fields.
2. **Rewards: loot wheel.** `LootWheel`, `LootWheelPopup`, `LootWheelRewardingRoutine`, `LootWheelRewards`, `LootWheelSpinner`, `LootRewardElement`. 169 accepted, 49 serialized. Rename the non-serialized members.
3. **Rewards: daily challenge.** `DailyChallenge`, `DailyChallengeButton`, `DailyChallengeDialog`, `DailyChallengeLoader`, `DailyChallengeNextCrates`, `DailyChallengeProgram`, `DailyChallengeRevealAd`, `DailyRewardBundle`. 175 accepted, 51 serialized. It saves challenges under `GameProgress` keys that are string constants, not member names, so the tool does not refuse them. The reviewer checks that the local Unity check's SaveCompat fixtures pass.

**After these.** Loot crates (209 accepted, 77 serialized) and Cake Race (293 accepted, 84 serialized) are larger and have more string refusals. Split them like their H2 slices. Save and progress (`GameProgress`, `PlayerProgress`, `CryptoUtility`, `WPFPrefs`) touch the save format and need SaveCompat review on every rename. The plan's Desktop slice is written for this fork in .NET style already, so it has nothing worth a batch. Parts, Construction, Levels and Core wait for their callers, as the H3 row says.

## H4 — structure and assembly preparation

| PR | Behaviour to preserve |
|---|---|
| Cake Race, daily rewards, presentation and core in separate owner PRs | Replace `goto` in `CakeRaceComplete.OnAnimationEvent`, `DailyChallengeLoader.SetState`, `AncestorPig.Update` and `CoroutineRunner.DeltaAction`. Keep animation/audio event order, daily reset and callback order, the exact blink RNG draws and the coroutine's yield/terminal callback order. |
| Levels and Construction separately | Flatten `LevelManager.Update` while keeping the pointer event and mode update last. Replace the inner skip in `ConstructionUI.ClearCollidingParts` while preserving traversal and the later chassis/enclosed-part sweep. Name constants only where they carry domain meaning. Keep numeric type, bits, evaluation order, physics settings, update phase and RNG draws. |
| WPF cache migration | Migrate `WPFMonoBehaviour.animation`, `collider`, `renderer`, `rigidbody` by bound symbol to explicit `Cached*` names before removing the shadows. Preserve lazy/retry lookup and Unity destroyed-object semantics, the default `MeshRenderer` lookup, writable cache slots and the existing body assignment order (`WPFMonoBehaviour.cs:7–69`, `Pig.cs:100–109`, `Wings.cs:75–83`). Keep `GetActiveComponents<T>` loop cleanup separate and preserve its selection and ordering. |
| Namespaces | Start Audio/Progress, then Parts, Levels, UI and the shared core in compilable slices. Check short-name collisions such as `Sprite`, `Button`, `GridLayout` and `InputEvent`. Preserve GUIDs, typed message references, reflection roots and persisted identities. |

### Assembly dependency cuts

| Current edge | Cut before adding asmdefs |
|---|---|
| Game ↔ Desktop settings/UI | `GuiManager.cs:334–351` and `KeyListener.cs:64` use `DesktopSettingsPanel`; it uses Game's `SettingsPopup`, `RuntimeUi` and `Localizer` (`Desktop/DesktopSettingsPanel.cs:49,79,252–255`). Put the overlay capture contract in Game with the existing closed/default result and register the UI implementation at the existing bootstrap boundary. |
| Game ↔ Desktop input | `InputManager.cs:15`, `IngameCamera.cs:763–837` and `PageSelector.cs:488–490` consume `TrackpadInput`, `ScrollPager` and `TrackpadSwipe`. The trackpad polls Game's `InputManager.MouseScroll` (`Desktop/TrackpadInput.cs:184`) and swipe reads Game's pointer state and settings panel (`Desktop/TrackpadSwipe.cs:28`). Keep shared scrolling/paging and display metrics in Game. Isolate the macOS native poll (`Desktop/TrackpadInput.cs:243–245`) behind the input seam. Preserve gesture arbitration and platform fallbacks. |
| Game ↔ Desktop graphics/preferences | `BasePart.cs:773` and `MusicManager.cs:12–25` consume `GraphicsOptions`, which reads Game's `DeviceInfo` and `UserSettings` (`Desktop/GraphicsOptions.cs:68,125,280–316`). Keep shared settings in Game. `TextMeshLocale.cs:56` uses `TextSharpener.BaseCharacterSize`. Keep the equivalent read available to Game while preserving sharpening's stored base size (`Desktop/TextSharpener.cs:23–30`), or keep that shared implementation in Game. Keep the URP bootstrap available to mobile too: `Desktop/DesktopGraphicsPipeline.cs:50–61` spawns the pipeline, panel and sharpener without a desktop filter. Keep `RcasRendererFeature` bound to the renderer asset and reachable by `Assets/Editor/UrpMigration.cs:100–103`. The directory name alone does not establish a platform constraint. |
| Game → other vendors | `LevelLoader.cs:203–224` invokes MentalTools and reads e2d terrain. Neither has an observed Game dependency. Move e2d's 26 scripts with existing `.meta` files into a read-only runtime asmdef, preserving collider meshes, code and the original Zlib notice. Isolate MentalTools without edits. Game no longer uses MiniJSON or the predefined firstpass assembly: F4 deleted both. |

Land seam changes while the code still shares an assembly. Then move vendors one dependency at a time. Put shared gameplay and platform-neutral services in Game, keep the existing Messages reference, give Game a minimal Modding dependency and let Desktop reference Game and Modding. Retarget `Assets/link.xml`, test entry points (`Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs:19–24`, `Assets/Tests/SaveCompat/SaveCompatFixture.cs:19–20`) and smoke-script snippets (`tools/ci/local-unity-check.sh:98–104`) as identities move. Restage bundles for the new identities and use the [Phase I order](../architecture/modding.md#milestones-each-is-one-or-more-prs-each-must-keep-the-replay-hashes).

### Spine source decision

The matching official release is [tag `3.4.02` at `ef5013143178918ddfc7cabfbddeae7aec7cf84e`](https://github.com/EsotericSoftware/spine-runtimes/tree/ef5013143178918ddfc7cabfbddeae7aec7cf84e), dated 2016-10-13, with both `spine-csharp` and `spine-unity`. It is a closer match than the later `3.5` branch. The exports contain 31 skeletons at 3.4.02 and three older ones. The prior structural comparison matched all 101 surviving types and parsed all 34 exports with both cores. That establishes the release family and parser compatibility, with no original runtime revision stamp. [Provenance and comparison](../research/third-party-and-ci.md#spine)

| Observed difference from the tag | Impact of an upstream import |
|---|---|
| `Spine/AnimationState.cs:72–89` has a fork WebGL overflow path added in [`4863be07`](https://github.com/NewbieXvwu/rise-and-swine/commit/4863be07). Upstream `spine-csharp/src/AnimationState.cs:80` uses a direct cast. | A drop-in import changes completion loop counts on WebGL and removes the overflow handling. |
| `Spine/Unity/SkeletonRenderer.cs:218,387` compares materials with `GetEntityId()`, from [`3938e6f4`](https://github.com/NewbieXvwu/rise-and-swine/commit/3938e6f4). The tag uses `GetInstanceID()` and contains Unity/TK2D branches pruned from the local build. | Review Unity 6.7/7 compilation, mesh/submesh material grouping and URP output. Preserve pruning and live mesh extensions. |
| `Spine/Unity/SkeletonDataAsset.cs:23–93` omits non-quiet diagnostics from tag lines 64–149. Local SharpJson is split out of `Spine/Json.cs`; both use float parsing. | Invalid-input diagnostics would change. The successful parser comparison leaves real playback, mixes, events and rendering unverified. |

The tag's [Spine Runtimes Software License v2.5](https://github.com/EsotericSoftware/spine-runtimes/blob/3.4.02/LICENSE#L1-L16) grants personal/internal use by default, restricts adaptation and new applications without permission under the applicable agreement, and requires the license and terms in source or binary redistribution. Resolve the grant for public source and downstream modification before any replacement. Confirm rights to distribute baked outputs separately. [License analysis](../research/third-party-and-ci.md#licensing)

The [completed bake](../../.agents/notes/implemented/architecture/2026-11-30-bake-spine-to-native.md) replaced the legacy runtime and its parser. The comparisons above record the old import alternative; no Spine vendor assembly is needed for Phase H. [Bake evidence and acceptance](../research/spine-baking.md#verification-and-pr-sequence)
