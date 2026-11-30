# Phase H — make the game code readable

Baseline: `main` at `8e3512d9731f0c8318371a0fca7230d574a089f7`, Unity `6000.7.0b11` (`ProjectSettings/ProjectVersion.txt:1`). Keep the same gameplay, save formats, serialized data, and player-visible behavior. Land standalone PRs for H1 mechanical cleanup, H2 local names, H3 member and type names, and H4 control flow and namespaces. The assembly migration is designed in H4 and lands at the first Phase I boundary, following the decided milestone order. (`AGENTS.md:27–53`, `docs/architecture/modding.md:100–116,208–222`.)

## Baseline measurement

A temporary .NET 8 tool used Roslyn 4.12 syntax trees, the same Roslyn version as Namecheck (`tools/namecheck/NameCheck.csproj:14–16`). Its input was the tracked C# paths from `git ls-files` at the baseline. The Phase H inventory covers every first-party file under `Assets/Scripts/Assembly-CSharp/`, including Desktop, CakeRace, Ui and two test adapters. The separate rows show vendored code and the already extracted Messages assembly. Physical line counts include blank and comment lines and exclude the synthetic empty line after a final newline. Game C# citations without a directory prefix are relative to `Assets/Scripts/Assembly-CSharp/`.

- Counted member-access receivers for `this.` and `base.` (excluding constructor initializers) and `UnityEngine.Object.` (excluding type references and alias-based calls). Counted explicit `Delegate.Combine` and `Delegate.Remove` invocations, including fully qualified spellings. These are syntactic inventories.
- Local candidates are declarations in blocks, loops, resource and fixed statements, catches, patterns, and deconstruction. Their exact stems, with optional trailing digits, are `num flag array text obj list dictionary vector quaternion transform gameObject component enumerator result value type methodInfo fieldInfo propertyInfo enumerable hashSet action func keyValuePair`. The narrow column uses `num flag array`. There are 6,665 local declarations under that definition and 961 broad candidates have a numeric suffix. Candidate names need judgment in context.
- The float count is a proxy for unnamed values. It counts Roslyn `float` literal tokens outside `const` declarations, including arguments and field initializers. The second float column removes values 0 and 1, including spellings such as `0.0f`. Unary sign is separate syntax, so the literal token in `-1f` has value 1. There are 4,522 float tokens before excluding `const` initializers.
- Each file was parsed for every assignment of the symbols used by its preprocessor conditions. Counts are the union of syntax kinds and source positions. This includes inactive platform branches without double-counting shared source. Indentation uses the first C# token on lines with a nonempty whitespace prefix. Each file is classified by its predominant leading character, plus neither for ties or files without indented code. There are 62 first-party files with both styles.
- The original figures were approximate and came without a file roster or matching predicates. The current first-party result is 558 files and 100,441 lines (from about 639 and 104,000), 15,676 `this.` and 915 `base.` (23,305 and 2,696), 2,630 local candidates (about 4,600), 4,453 inline floats (about 4,700), 187 delegate calls (192), 546 Unity qualifiers (590), and 523 tab-majority / 21 space-majority files (596 / 43). The old `goto`/`IL_` metric still gives 31, from 24 jumps and seven `IL_` labels. The eighth label is `Block_4`. Dead-code removal and the PlayFab SDK replacement predate this scan (merges `2296a89f` and `8070c593`). The 681-file row is the full `Assembly-CSharp` tree on this revision.

| Subsystem | Files | Lines | `this.` | `base.` | Local candidates | `num/flag/array` | Inline float | Float other than 0/1 | Combine | Remove | `UnityEngine.Object.` | `goto` | Labels | Tab/space/neither |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Parts & contraption | 63 | 11,916 | 2,053 | 222 | 362 | 216 | 833 | 515 | 10 | 2 | 63 | 0 | 0 | 56/2/5 |
| Construction & tutorials | 30 | 7,521 | 1,484 | 55 | 192 | 70 | 275 | 162 | 10 | 6 | 64 | 1 | 1 | 30/0/0 |
| Level loading & world | 48 | 7,908 | 1,020 | 70 | 250 | 79 | 271 | 148 | 1 | 1 | 70 | 2 | 1 | 46/2/0 |
| Game modes & campaign | 52 | 7,139 | 776 | 84 | 189 | 95 | 261 | 132 | 5 | 5 | 35 | 0 | 0 | 47/3/2 |
| Progress, saves & achievements | 18 | 3,358 | 318 | 6 | 91 | 61 | 30 | 14 | 3 | 2 | 3 | 0 | 0 | 15/2/1 |
| Cake Race & online | 36 | 7,186 | 976 | 78 | 138 | 65 | 160 | 100 | 5 | 3 | 25 | 11 | 1 | 34/2/0 |
| Rewards, customization & shop | 99 | 22,103 | 3,082 | 178 | 438 | 171 | 611 | 325 | 68 | 27 | 144 | 4 | 1 | 95/4/0 |
| UI, menus & localization | 90 | 15,502 | 2,937 | 82 | 552 | 357 | 1,043 | 632 | 16 | 15 | 76 | 0 | 0 | 85/2/3 |
| Audio | 11 | 2,526 | 676 | 15 | 29 | 8 | 60 | 34 | 0 | 0 | 11 | 0 | 0 | 10/1/0 |
| Camera, graphics & presentation | 67 | 8,272 | 1,674 | 107 | 264 | 149 | 701 | 426 | 1 | 1 | 33 | 2 | 1 | 66/1/0 |
| Core & platform | 34 | 3,995 | 471 | 17 | 83 | 45 | 59 | 27 | 5 | 1 | 16 | 4 | 3 | 29/2/3 |
| Test adapters | 2 | 917 | 3 | 0 | 3 | 0 | 4 | 3 | 0 | 0 | 2 | 0 | 0 | 2/0/0 |
| Desktop | 8 | 2,098 | 206 | 1 | 39 | 31 | 145 | 95 | 0 | 0 | 4 | 0 | 0 | 8/0/0 |
| **Phase H inventory** | 558 | 100,441 | 15,676 | 915 | 2,630 | 1,347 | 4,453 | 2,613 | 124 | 63 | 546 | 24 | 8 | 523/21/14 |
| Assembly-CSharp-firstpass | 1 | 581 | 0 | 0 | 31 | 22 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 1/0/0 |
| MentalTools | 7 | 733 | 43 | 4 | 33 | 15 | 30 | 9 | 0 | 0 | 1 | 0 | 0 | 7/0/0 |
| Messages | 3 | 174 | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 3/0/0 |
| Pathfinding.JsonFx | 12 | 1,557 | 291 | 0 | 66 | 20 | 0 | 0 | 0 | 0 | 0 | 9 | 8 | 12/0/0 |
| SharpJson | 2 | 493 | 80 | 0 | 13 | 6 | 1 | 0 | 0 | 0 | 0 | 6 | 6 | 2/0/0 |
| Spine | 88 | 13,736 | 1,567 | 31 | 790 | 665 | 474 | 182 | 1 | 2 | 0 | 10 | 7 | 87/1/0 |
| e2dTerrain | 26 | 3,015 | 249 | 21 | 202 | 142 | 311 | 167 | 0 | 0 | 14 | 0 | 0 | 25/0/1 |
| Entire `Assembly-CSharp` tree | 681 | 118,418 | 17,615 | 971 | 3,668 | 2,175 | 5,269 | 2,971 | 125 | 65 | 561 | 40 | 21 | 644/22/15 |

## PR sequence and ownership

Use the file roster below for assignment. The review budget for H2 and H3 is **1,500 added plus deleted lines per PR**, measured from the actual diff, including callers, tests, and asset edits. File sizes in the roster measure reading scope. For large files, take method families or one logical rename, preview references, and cut the PR before the budget. Separate first-party scripted renames from any bulk asset reserialization. Keep the integration Editor serialized across PRs. (`AGENTS.md:66–81,95–102`.)

| Order | PRs and conflicts |
|---|---|
| H1.1 | Land scoped `.editorconfig` and a whitespace-only commit, with the blame-ignore update in a follow-up. Run this before the other mechanical PRs. |
| H1.2–H1.4 | In sequence, remove proven redundant `this.`, simplify proven redundant `base.` and Unity qualifiers, then rewrite matching delegate assignments. Give each a separate mechanical commit and follow-up blame-ignore entry. Game-wide mechanical edits use one active branch at a time. |
| H2 pilots | Start with Audio, Desktop and Progress as separate local-only PRs. Then run Parts and Construction in parallel with Levels, Cake Race and UI on disjoint files. Within Parts, give `Contraption` its own build/grid, assembly and running/physics slices. Within Levels, give `LevelManager` its own loading/preview and runtime slices. Split UI into widgets/layout, menus/selectors and localization. Split Rewards into daily challenges, loot wheel/crates, customization and shop/IAP. Run Camera/graphics, Campaign and Core when their files are free. The two test adapters can go with their owning test suites. |
| H3 foundation | Land level-data aliases and the matching checker changes first. Keep their first rename small enough to demonstrate a real old-data load. Assign shared types such as `BasePart`, `LevelManager`, `Button`, `GameManager` and `WPFMonoBehaviour` to a single owner per rename batch. |
| H3 subsystem PRs | Start with private Audio and Desktop names, then private UI/localization, Rewards, Campaign, Camera and Cake Race groups. Land cross-subsystem Parts and Level names in separate PRs with their callers. Serialize PRs that touch common callers, reflection maps, snapshot files, prefabs or scenes. Use Roslyn Find References and the data inventory to establish disjoint edit sets before starting any parallel pair. H2 and H3 can overlap only on disjoint files. |
| H4 | Pair related control-flow changes by owner. Run Cake Race, Rewards, presentation and Core work in parallel when their files are free. Schedule `LevelManager.Update` and `ConstructionUI.ClearCollidingParts` separately from edits to those files. Land the cached-property migration as its own cross-cutting change, then namespaces in dependency order. Isolate vendors and split assemblies at the Phase I boundary described below. |

## H1 — mechanical cleanup with Roslyn

### Buildable workspace

The checkout has no tracked Unity game project or solution. `tools/namecheck/NameCheck.csproj` parses syntax and cannot supply Unity binding information. The package manifest includes Input System and uGUI and has no Visual Studio integration package. Configure a supported external C# editor integration in the maintainer's existing `6000.7.0b11` integration worktree and regenerate project files from External Tools. If the integration can generate in batch mode, `UnityEditor.SyncVS.SyncSolution` refreshes assets and calls the selected editor's `SyncAll`. Use the normal project generation path first and leave generated files and local integration settings out of the PR. (`.gitignore:40–52`, `Packages/manifest.json:1–15`, `tools/namecheck/README.md:8–15`.) [Unity Visual Studio integration](https://docs.unity3d.com/6000.0/Documentation/Manual/com.unity.ide.visualstudio.html), [Unity SyncVS source](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Editor/Mono/CodeEditor/SyncVS.cs#L11-L21).

For an already configured project, use the Editor executable with `-batchmode -projectPath <integration-worktree> -executeMethod UnityEditor.SyncVS.SyncSolution -quit -logFile <log>` after closing any Editor using that project. Run generation in the existing integration worktree because a fresh import is expensive. If the generated IDE solution fails under the .NET SDK or a platform defines the code differently, export the inputs from Unity's `CompilationPipeline.GetAssemblies(AssembliesType.Editor)` and the equivalent player assembly data. A temporary SDK solution can link the exact source lists, recreate project references and reference the Editor's Unity modules, package assemblies and matching managed framework/reference assemblies. Use the real language version, defines, unsafe option and reference profile. Do not compile an approximate folder against .NET 8's default framework and partial Unity stubs to decide game edits. Load the Unity inputs with zero unresolved references and C# errors before applying semantic fixes. Check Editor, desktop player and iOS player configurations for shared edits, and leave unbound or unvalidated platform-only sites for targeted review. (`AGENTS.md:73–81`.) [Unity CLI arguments](https://docs.unity3d.com/6000.7/Documentation/Manual/EditorCommandLineArguments.html), [Unity CompilationPipeline](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Compilation.CompilationPipeline.html).

| Rewrite | Applicator and boundary |
|---|---|
| Indentation | Scope `.editorconfig` to first-party C# and use `indent_style = tab`, `indent_size = tab`, `tab_width = 4`. Run `dotnet format whitespace <solution> --include <first-party paths>` (IDE0055), reviewing its other formatting edits before commit. Where the goal is just tabs, take only leading indentation trivia changes. Preserve each file's BOM and line endings and exclude generated/vendor code. |
| Redundant `this.` | Set `dotnet_style_qualification_for_field`, `_property`, `_method` and `_event` to `false:suggestion` (using the full `dotnet_style_qualification_for_*` key each time). Run `dotnet format style <solution> --diagnostics IDE0003 --severity info --include <first-party paths> --report <dir>`. Keep qualifications needed for binding. For example, `PartPlacedEvent.cs:9` assigns the `position` parameter to a field of the same name. |
| Redundant `base.` | IDE0002 handles safe member-access cases. Use `dotnet format style ... --diagnostics IDE0002 --severity info` on a candidate worktree, taking only the intended receiver changes. For any custom pass, require the same declaration and a nonvirtual target. `WPFMonoBehaviour.cs:267–269` shows member-access candidates. `CakeRaceMode.cs:231–252` calls a base implementation from its override, and `NotificationPopup.cs:31–34` calls a hidden base method from a `new` method. Dropping `base.` recurses in both examples. A local with the same name can also capture an unqualified access. |
| `UnityEngine.Object.` | IDE0002 applies to static call receivers. IDE0001 is the companion for qualified type names, useful at explicitly selected sites if types are also in scope. Keep the same symbol and overload. `ConstructionUI.cs:1–5,1133` imports both `System` and `UnityEngine` and uses `UnityEngine.Object.Destroy`. Keep qualification at ambiguous sites or use a scoped `using UObject = UnityEngine.Object;` and review all replacements. Prefer retaining an explicit receiver wherever an inherited method, local function, namespace, alias or type could capture the name. |
| `Delegate.Combine/Remove` | Use a focused Roslyn rewrite for a simple assignment with a matching read and write, the same concrete delegate type, and a stable receiver. These calls have no in-box style fix for this pattern. A local or delegate field can use `+=` or `-=` without changing its declaration. Keep handler conversion explicit when it pins an overload, and preserve invocation-list order, duplicate removal, resets and evaluation count. `GameProgress.cs:27,34` and `CakeRaceHUD.cs:30–32,179–181` provide representative cases. |

A small standalone SDK 8.0.428 experiment reproduced IDE0003's shadowing behavior and IDE0002's simplification of a nonvirtual base field and an unambiguous Unity-shaped static receiver. It also retained the virtual base call and ambiguous object name. This confirmed the fix IDs and the use of `--severity info`. Apply the fixes to the real Unity-bound workspace before judging individual game sites. [Microsoft dotnet format](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format), [qualification preferences](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/ide0003-ide0009), [language rules](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/language-rules), [IDE0055](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/ide0055).

Review these cases before approving any broader fix:

- Delegate compound assignment evaluates one receiver. The old assignment can evaluate a receiver twice, read a saved delegate, or write a different receiver. `AlienCustomizationManager.cs:13–16` reads `OnHasData` into a local first. Leave that form unless the equivalence is proved at that site. `DoubleRewardManager.cs:105–111` wraps a capturing anonymous delegate. Keep the same closure and subscription lifetime. Property/delegate accessors can have side effects and true event accessors can synchronize or do additional work. Restrict the pass to proven fields or locals. `GameConfigurationManager.cs:131` is a field, as are the callbacks reset in `DailyChallengeLoader.cs:129–159`. Preserve that assignability. [C# event semantics](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/classes#1582-field-like-events).
- Keep Unity's object equality and existence operators. `WPFMonoBehaviour.cs:7–69` relies on a destroyed native object comparing equal to `null` to rebuild a cache. `CakeRaceComplete.cs:116–119` uses the same operator to decide whether to play audio. Do not apply IDE0041, IDE0031 or a general null simplifier as part of H1. Pattern null checks, null coalescing, null propagation, reference equality and casting to `object` can change Unity semantics. [Unity Object equality](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Object-operator_eq.html).
- Keep binding-sensitive declarations and trivia. A replacement in a multiline string can change data (for example, the replay JSON writer in `CakeRace/CakeRaceReplay.cs:292–322` builds specific text). Leave preprocessor bodies, comments, literal text, token spelling, attributes and serialized initializer values alone. Restrict any IDE0002 Fix All output to the allowed syntax forms and review each platform-specific hunk. A solution that fails to resolve a Unity reference cannot distinguish an ambiguous name from a seemingly redundant qualifier.

## H2 — local names

Rename declarations and references with Roslyn symbol rename, with string and comment rename options off. Name by purpose once the surrounding flow is clear. For example, in `WPFMonoBehaviour.ClipAgainstViewport` the initial `num` is a maximum segment fraction and each `num2` through `num5` is one boundary's candidate fraction. Use a consistent name in equivalent short scopes. Leave conventional indices and names that already tell the reader what the value is. Keep method bodies, parameters, members and file layout otherwise as they were. (`WPFMonoBehaviour.cs:222–261`.)

Check local references in `nameof`, anonymous-type property inference and inferred tuple element names before accepting the rename. Keep any consumed spelling explicit. Inspect caller-argument-expression capture if a changed local is passed to such an API. Keep labels and explicit member/parameter names for their own phases. A Play smoke and strict replay together cover actual execution as described below.

## H3 — member and type names used by data

Appendix B gives the measured data vocabulary and all checked MethodCaller pairs. Namecheck reads C# syntax, so use its data checks alongside Unity compilation, reflection and asset loading. Apply the project owner's approval and an independent provider review to changes involving the six data contracts. (`AGENTS.md:27–43`, `tools/namecheck/README.md:8–15,180–193`.)

| Contract | Rename procedure |
|---|---|
| Level binary member names | Add a field/property-only `[LevelDataName("oldName")]` and teach both the runtime and Namecheck to read it. Pilot with `TimeChallenge.m_targetTime` or another small measured field, adding `[FormerlySerializedAs("m_targetTime")]` too if the Unity field is serialized. Rename the C# field and its callers while retaining the binary token. `LevelManager.m_constructionGridRows`, its star contraptions and nested part counts need the same protection. (`TimeChallenge.cs:13–24`, `LevelManager.cs:1546–1625`, `tools/namecheck/SelfTest.cs`.) |
| Level binary component types | `ReadObject` strips the namespace, searches attached components by short name, then resolves/adds through `ComponentHelper`. Keep short names in the first namespace pass. For a later simple-name rename, migrate both lookup paths together with a checked legacy type alias scoped to that lookup. Preserve lookup of already attached components before addition, and the joint initialization and callback order. Resolve collisions explicitly, including any same short name in two new namespaces. A `[MovedFrom]` attribute alone does not update these game lookups. (`ObjectDeserializer.cs:21–65`, `ComponentHelper.cs:8–39`, `LevelLoader.cs:106–198`.) |
| `MethodCaller` strings | Keep each serialized pair and parameter contract until a dedicated migration. For a method rename, update every serialized caller and code literal atomically, or retain a public forwarding method with the exact old parameter types. Keep one public member per looked-up name. `Type.GetMethod(name)` is ambiguous with overloads. Parameter type and name are regenerated from reflection, and enum text is parsed from `stringValue`. For a target type's short-name rename, migrate `m_targetComponent` or provide a tested type map in the caller. Namespace-only moves require an audit of stored parameter full names. Examples are `Shop.ChangeShopPage` and the cutscene methods dynamically installed by `LevelSelector`. (`MethodCaller.cs:59–75,144–178,185–232`, `Shop.cs:662`, `LevelSelector.cs:410–414`, `tools/namecheck/YamlChecks.cs:249–349`.) |
| `PullButton` and typed messages | Retain `WorkshopMenu.ChainPulled` and `WorkshopMenu.CraftSelectedPart` or migrate both receiver and matching `methodToCall` values atomically. The dispatch can invoke private receivers, and a scene object can have more than one matching component. Preserve the exact receiver set, order and payload for the typed messages in `Assets/Scripts/Messages/` (`Lit`, `TextUpdated`, `OnDataLoaded`, `VerticalScrollButtonActivate`, and button Show/Hide/Enable/Disable callbacks). The checker currently selects PullButton by simple type name, so switching that type's name requires changing the recognizer too. (`PullButton.cs`, `WorkshopMenu.cs:353,635`, `tools/namecheck/YamlChecks.cs:352–443`, `Assets/Tests/Messages/MessageDispatchTests.cs:29–189`.) |
| Event and part enums | Keep `EventProperty.EventType` and `UIEvent.Type` numeric assignments, and preserve names accepted via `Enum.Parse`. `UIEvent` and `TimeBombExplodeEvent` classes can move because event dispatch is typed. Keep both numeric values and member spellings of `BasePart.PartType` (including `MAX`). Contraption XML and level quantities use integers, and progress keys include enum text. Check other persisted enum spellings and values when encountered, such as crate/XP keys and MethodCaller enum arguments. Begin the explicit legacy part table with Phase I. (`EventSender.cs:1–72`, `BasePart.cs:998–1050`, `ContraptionDataset.cs:27–49`, `GameProgress.cs:676–725,1084–1116`, `tools/namecheck/expected/event-enums.txt:1–71`, `docs/architecture/modding.md:29–48`.) |
| Save keys and wire names | Keep the bytes, encryption/integrity framing, filenames, XML tags and data-facing identifiers. Preserve explicit `XmlRoot`, `XmlArray`, `XmlArrayItem` and `XmlAttribute` strings on renamed C# members, and add explicit names where the serializer currently infers them. Preserve scene-derived keys, part names, customization prefab names, achievement IDs, localization keys and replay JSON keys. Review dynamic settings keys like `rs_gfx_rcas` and `SettingsData`'s `GetType().Name` XML tags outside the literal snapshots. (`GameProgress.cs:145–387,676–725`, `ContraptionDataset.cs:4–49`, `GhostPlayer.cs:4–37`, `WPFPrefs.cs:21–89`, `SettingsData.cs:138`, `Desktop/GraphicsOptions.cs:197,280–316`, `CakeRace/CakeRaceReplay.cs:259–322`.) |
| Unity fields, classes and callbacks | Use `[FormerlySerializedAs("oldName")]` on renamed Unity-serialized fields, including inside serializable nested types. Preserve the script's `.meta` GUID and filename/class pairing. For an assembly, namespace or type move, add `[MovedFrom]` with the original assembly, namespace and type wherever Unity persists the qualified identity, especially managed references. Inspect prefab overrides and actual imports alongside the YAML checker. Keep engine lifecycle names such as `Awake`, `Update` and `FixedUpdate`. Preserve animation callback and binding paths unless converted with matching asset changes. (`AGENTS.md:31–36,79–80`, `tools/namecheck/YamlChecks.cs:89–196`, `docs/architecture/modding.md:114–116`.) [Unity field aliases](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Serialization.FormerlySerializedAsAttribute.html), [Unity managed-reference serialization](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/SerializeReference.html). |

The level alias must be shared by the scalar path, the generic/struct field path, arrays and animation curves, including recursive assignments. Preserve direct-match priority, field-before-property behavior, inherited public/protected members and the exclusion of private base fields. Check alias collisions against real names and other aliases in the same effective lookup. Maintain the reader's skips, order, reference resolution, struct write-back and legacy miss reporting. The existing scalar and generic special cases target Unity-owned classes, which cannot carry the game's attribute. Move those into explicit engine mappings or special handlers in the same loader, preserving the native Keyframe field writes, `m_IsKinematic`, `m_Enabled`, camera color/size, collider center/size and Transform behavior. Leave the five deliberately unresolved binary names unresolved. A new alias must never start applying an override that the current game ignores. (`ObjectDeserializer.cs:70–195,240–311,489–513,579–624`, `tools/namecheck/ObjectData.cs:254–409,453–579`, `tools/namecheck/known-unresolved.txt:13–18`.)

For each rename, read the applicable snapshots in [`tools/namecheck/expected/`](../../tools/namecheck/expected/). There are 101 GameProgress keys, four UserSettings keys, eight XML names, 13 WPF path/XML names and 71 event enum entries. The Invoke, PlayerPrefs and SendMessage snapshots are empty under the current scanner. Keep spelling changes in data deliberate and review `--update-snapshots` output only when an intentional data change calls for it. Do not regenerate snapshots to make a code-only rename pass. The 19 MethodCaller exceptions include nine missing methods and ten stale parameter lists. The unresolved baseline contains five binary names and one YAML field. Preserve their current effect during H. (`tools/namecheck/README.md:92–149,187–193`, `tools/namecheck/known-methodcallers.txt:12–30`, `tools/namecheck/known-unresolved.txt:13–18`.)

Three gaps need targeted attention before affected names move:

- `InactiveButton` reflects the private `Button.animate` field, so a YAML alias alone misses a runtime call. Use a typed route in the owning PR or retain the name. `DraggableButton` has its own string lookup. The temporary inventory found no nonempty direct mapping on documents with that script, but the current MethodCaller check only recognizes the `m_*` keys. Check inherited/prefab override values if those types or fields move. (`InactiveButton.cs:32–35`, `Button.cs:199–200`, `DraggableButton.cs:178–189,313–321`, `tools/namecheck/YamlChecks.cs:249–275`.)
- Unity animation event strings `LoadLevel` and `DismissDialog` bypass Namecheck's asset extension filter. Keep or migrate their bindings together with `StarLevelTransition.LoadLevel` and `CrossPromotionOverlay.DismissDialog`. The runtime Spine event strings in `CakeRaceComplete.OnAnimationEvent` come from animation data and also keep their spelling. (`Assets/AnimationClip/StarLevelMapTransition.anim:463`, `Assets/AnimationClip/CrossPromotionOverlayFadeOut.anim:89`, `StarLevelTransition.cs:5`, `CrossPromotionOverlay.cs:27`, `CakeRaceComplete.cs:62–112`, `tools/namecheck/YamlChecks.cs:45–48`.)
- Assembly-qualified fixture reflection and local smoke script snippets are outside the C# game model. Locate those call sites and update them in the same move. Prefer typed references once the test assembly can reference the game assembly. (`Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs:19–24`, `Assets/Tests/SaveCompat/SaveCompatFixture.cs:10–20`, `tools/ci/local-unity-check.sh:98–104`.)

## H4 — structure with behavior preserved

### Jumps

| Method | Current flow and proposed rewrite |
|---|---|
| `CakeRaceComplete.OnAnimationEvent` (`CakeRaceComplete.cs:62–121`) | Each named case selects audio or creates a confetti object and then reaches the final Unity-null guard. Replace each goto with a switch break. Keep unknown names silent, the two confetti positions and side-effect order, and one random selection only in `win_trumpet`. |
| `WPFMonoBehaviour.GetActiveComponents<T>` (`WPFMonoBehaviour.cs:274–303`) | The two rejection paths remove at the current index. The decrement/increment pair holds the index so the next item is still visited. Use a single short-circuit rejection test followed by remove or increment. Keep the initial inclusion of inactive objects, reflective boolean `enabled` check, `activeSelf` semantics, and enumeration order. |
| `DailyChallengeLoader.SetState` (`DailyChallengeLoader.cs:110–181`) | Loading, Error, Ready and unknown values bypass the shared reset. None and TimeOut run it, with TimeOut starting Retry only if active. Keep `loading` assignment last for every state, after callbacks, and keep the Ready callback cleared afterward. Use a local reset routine shared by None and TimeOut, with ordinary breaks and the same activation and callback order. |
| `LevelManager.Update` (`LevelManager.cs:1124–1162`) | Flatten the nested switches. `AutoBuilding` and `SuperAutoBuilding` both run `UpdateAutoBuild`. `ShowingUnlockedParts` only runs its own handler. Preview, PreviewMoving and Running keep their handlers. Every state reaches the pointer event check and then `m_gameMode.Update()`. |
| `AncestorPig.Update` (`AncestorPig.cs:36–83`) | Move the Normal animation and random interval into the switch default. Cases 1 and 2 keep their Fast/Slow animations and exact intervals. All expired-timer paths advance and wrap the blink index once. The nonexpired branch keeps playing Normal, and pupil tracking stays afterward. |
| `ConstructionUI.ClearCollidingParts` (`ConstructionUI.cs:1152–1196`) | The jump only skips clearing a rope or spring in the inner loop when placing a golden pig. Replace it with inner-loop `continue`. Preserve origin skipping, lookup count, coordinate traversal and the later chassis/enclosed-part sweep. |
| `CoroutineRunner.DeltaAction` (`CoroutineRunner.cs:95–122`) | Both exits finish the iterator. Replace the final jump with a break to the existing `yield break`. Keep the initial and per-tick `yield return null`, the time-source choice, no call for a null handler, and exactly one terminal `action(0f)`. Preserve current behavior on nonpositive, nonfinite and ordinary durations by keeping the two comparisons and arithmetic unchanged. |

Name numeric values only where the name adds domain meaning. Keep literal type and exact value, including float bits and unary signs. Leave evaluation order, cast/overload choice, per-frame timing and Unity operator binding intact. Naming the Fast/Slow blink intervals is a suitable presentation pilot. A general replacement of degree conversion literals or interpolation expressions can alter exact physics and belongs outside this mechanical work. Keep each RNG stream's draw order and count, including global cosmetic draws and the isolated gameplay stream. (`AncestorPig.cs:48–65`, `LevelManager.cs:1102–1119`, `GameplayRandom.cs:4–39,42–59`, `AGENTS.md:45–53`.)

### WPFMonoBehaviour cache names

Rename the four public shadows to explicit names such as `CachedAnimation`, `CachedCollider`, `CachedRenderer` and `CachedRigidbody`, migrating use sites by their old symbol through derived types and external callers. After migration, remove the four old shadow names. Keep the existing lazy getters and writable cache slots. For the renderer, preserve the default `GetComponent<MeshRenderer>()` even though the property type is `Renderer` and existing callers can inject a different renderer. Keep `Pig` and `Wings` assigning a newly added body into the cache at the same point. Leave explicit `GetComponent<T>()` sites alone. A destroyed object must re-trigger lookup under Unity null semantics, and a missing object must remain retryable on the next getter call. Maintain the cached-read/set behavior per property. If a reflected or serialized consumer of an old spelling is found, migrate or keep a compatibility path before deleting it. (`WPFMonoBehaviour.cs:7–69,306–312`, `Pig.cs:100–109`, `Wings.cs:75–83`, `MaterialAnimation.cs:9–10`, `TextMeshLocaleShader.cs:11–13`.)

### Namespaces and the assembly boundary

Move namespaces in small compilable batches while scripts are still in their existing assemblies. Start with leaves such as Audio and Progress, then Parts, Levels, UI and the shared core. Use explicit qualification or local aliases where a game's simple name collides with a Unity type. The list below was produced by comparing Roslyn top-level declarations with public Unity type definitions in the installed 6000.7.0b11 managed modules and bundled package assemblies. The actual project workspace should validate edition/package availability and resolved use sites when making changes.

| Game declaration | Unity type with the same short name |
|---|---|
| `Sprite.cs:6` | `UnityEngine.Sprite` |
| `GridLayout.cs:5` | `UnityEngine.GridLayout` |
| `Button.cs:6` | `UnityEngine.UI.Button`, `UnityEngine.UIElements.Button` |
| `InputEvent.cs:3` | `UnityEngine.InputSystem.LowLevel.InputEvent`, `UnityEngine.UIElements.InputEvent` |
| `PointLight.cs:4` | `UnityEngine.Experimental.GlobalIllumination.PointLight` |
| `SpotLight.cs:4` | `UnityEngine.Experimental.GlobalIllumination.SpotLight` |
| `RenderQueue.cs:4` | `UnityEngine.Rendering.RenderQueue` |

For the assembly migration, follow the agreed dependency direction. The Game assembly depends on Modding and the vendor assemblies, Desktop depends on Game and Modding, and existing typed Messages stays available to its callers and tests. Start by isolating the current Spine, e2dTerrain and MentalTools source without changing it, preserving all script GUIDs and maintaining references. Keep the PlayFab REST client in Cake Race/online. Spine data and event behavior must match the exported skeleton/runtime version before any upstream replacement. Compare animation events and representative rendering. Use the current e2d runtime as the default because its rebuilt collider mesh feeds physics. Consider upstream replacement in a separate PR only after matching the loader APIs, terrain vertices/triangles, collider output and strict replays. Phase I level baking has its own equivalence work. (`AGENTS.md:70–71`, `CakeRaceComplete.cs:13–17,62–119`, `LevelLoader.cs:106–198`, `docs/architecture/modding.md:61–87,100–116,208–216`.) [Spine runtime export compatibility](https://github.com/EsotericSoftware/spine-runtimes/blob/4.3/spine-unity/README.md#spine-version).

The Desktop split still has an actual cycle. Install the small overlay/input seam described in the architecture before moving the settings panel. In addition to its `GuiManager` and `KeyListener` callers, account for camera and paging code that reads `TrackpadInput`, parts and audio code that reads `GraphicsOptions`, and localization that reads `TextSharpener`. Keep genuinely shared options and platform-neutral input/helpers on the Game side until the Desktop implementation can supply only the platform behavior through the seam. Preserve registration timing, mobile defaults, scroll arbitration and rigidbody interpolation. Move Desktop-only UI/rendering/native integration once Game has no compile-time Desktop references. Keep Modding a minimal assembly at this boundary, with registry and loader behavior in later Phase I milestones. (`GuiManager.cs:334–351`, `KeyListener.cs:60–65,104`, `IngameCamera.cs:763–835`, `PageSelector.cs:409,488–490`, `BasePart.cs:773`, `MusicManager.cs:12–25`, `TextMeshLocale.cs:56`, `Desktop/TrackpadSwipe.cs:28`, `Desktop/TrackpadInput.cs:184,244`, `docs/architecture/modding.md:100–116,208–219`.)

Keep Unity asset references stable through each move. Update the linker preserve list before IL2CPP builds, adapt fixture and smoke reflection, restage bundles from the same revision, and boot a packaged macOS player with its rebuilt bundles. Check changed serialized components in prefab/scene imports and at their real load paths. Run the iOS compile and the Unity 7.0 canary using their existing isolated jobs/worktrees. The Phase I signature baseline records the final H names after the agreed assembly split. (`Assets/link.xml:1–9`, `Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs:19–24`, `Assets/Tests/SaveCompat/SaveCompatFixture.cs:19–20`, `AGENTS.md:75–81`, `docs/architecture/modding.md:114–116,130–133,208–222`.) [Unity asmdefs](https://docs.unity3d.com/6000.0/Documentation/Manual/assembly-definitions-intro.html), [AssetBundle script identity](https://docs.unity3d.com/2023.1/Documentation/Manual/AssetBundlesIntro.html).

## Verification by layer

Every implementation PR runs `python3 -I tools/check.py` with .NET 8 available and the CI Namecheck self-test. Use the maintainer integration worktree for Unity compilation, EditMode and PlayMode tests and the splash → main menu → level 1-1 construction smoke. `tools/ci/local-unity-check.sh <pr>` posts `local-unity-tests`. Its PlayMode pass includes the strict replay test, so run the fresh batch strict comparison only when needed to distinguish a resident-session mismatch or when the regular integration run cannot supply equivalent evidence. Keep same Unity version, architecture, startup bundles, seed, timestep and expected hashes. Do not update a baseline to accept a refactor's mismatch. (`.github/workflows/checks.yml:25–34`, `tools/ci/local-unity-check.sh:37–83,85–115`, `tools/physics-replay/README.md:3–14,22–42`, `Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs:9–17`.)

| Layer | Evidence beyond the shared run |
|---|---|
| H1 | Review the per-ID formatter report and scope, compare C# symbol binding where a receiver changes, and use a whitespace-only diff for the indentation commit. Run the affected subscription path when changing delegate assignments. |
| H2 | Review a symbol-level rename diff and observable name-bearing syntax. The common strict replay and smoke cover execution. |
| H3 | Inspect changed YAML bindings and run the edited lookup with its old data. Use SaveCompat settings, achievement and contraption fixtures for persistence changes, including existing encrypted progress coverage in the settings fixture. Check real MethodCaller and PullButton receivers on affected assets and run the typed Messages EditMode suite when its callers move. |
| H4 | Use the strict replay for unchanged physics, plus a targeted smoke for modified behavior outside its fixture: daily transitions and Retry, Cake Race end-screen animation/audio, blink flow and golden-pig placements. For namespaces and asmdefs, also check imported script identities, packaged bundle loading, linker preservation, and a clean release-player boot. |

The checked-in strict baseline covers 142 levels and 314 blueprints in episodes 1–3. It checks bit-exact rigidbody positions, rotations and velocities per step and compares step count and completion. The fixture disables daily challenges, live pointer/account input and rewards. Use targeted Play smoke for those paths. Replay counts and approved baselines for later episodes are currently incomplete due to unresolved divergence. Keep the whole-campaign diagnostic separate from per-PR checks. The statistical alternative is for backend/platform changes, as specified for Phase I. (`tools/physics-replay/README.md:9–24,34–54`, `docs/architecture/modding.md:185–189`.)

Add focused coverage at the first change that needs it. The alias pilot should extend the existing negative Namecheck fixture so a rename fails without the alias and passes with it, and prove real Unity loading for an old scalar and a nested/array field if that path changes. Freeze the observed part enum number/name contract when changing it, extending Namecheck's enum snapshot mechanism and keeping an old contraption fixture. If an animation receiver is renamed, add a scoped Unity EditMode assertion for the changed clip binding. For undocumented branches such as DailyChallenge callbacks, prefer a targeted exercise of the changed behavior over a new broad static gate. Reuse the existing integration run for replay and save checks. (`tools/namecheck/README.md:151–178`, `tools/physics-replay/README.md:34–44`, `Assets/Tests/SaveCompat/SaveCompatContraptionTests.cs:20–66`.)

## Appendix A — subsystem file roster

Entries are paths relative to `Assets/Scripts/Assembly-CSharp/` with the `.cs` suffix omitted, followed by physical lines. Each first-party file appears once.

### Parts & contraption

- `ActivatedHingeDoor` 143, `AlienEgg` 13, `AlienPointLight` 19, `AlienTNT` 68, `Balloon` 253, `BalloonBalancer` 61
- `BasePart` 1,111, `BasePropulsion` 22, `Bellows` 170, `BoxingGlove` 7, `CartWheel` 175, `Contraption` 2,459
- `Cork` 35, `DisjointSet` 28, `DynamicObject` 5, `DynamicTNTBox` 123, `Effector` 180, `Egg` 9
- `Engine` 160, `ExplodingGrapplingHook` 123, `ExplodingGrapplingHookProjectile` 179, `Fan` 523, `FanPropeller` 273, `Frame` 55
- `Gearbox` 61, `Glue` 215, `GoldenPig` 41, `GrapplingHook` 456, `Hook` 164, `JetEngine` 5
- `JointBreakEvent` 16, `JointDefaults` 19, `Kicker` 83, `Lantern` 73, `LevelBalloon` 188, `Levitation` 32
- `MetallicObject` 5, `MotorWheel` 362, `PartLevitation` 27, `PointLight` 66, `PoweredUmbrella` 209, `Pumpkin` 9
- `RigidbodyFreezer` 112, `RigidbodyRotationConstraints` 22, `Rocket` 429, `Rope` 513, `RopeVisualization` 58, `Sandbag` 202
- `Slingshot` 102, `SpotLight` 159, `Spring` 156, `SpringBoxingGlove` 391, `SpringJointValues` 24, `StickyWheel` 316
- `SuperMagnet` 80, `Tail` 79, `TimeBomb` 246, `TimeBombExplodeEvent` 3, `TNT` 233, `TNTBox` 143
- `Umbrella` 206, `WindArea` 107, `Wings` 110

### Construction & tutorials

- `ConstructionUI` 1,457, `DontUsePartChallenge` 25, `Draggable` 141, `DraggableButton` 345, `DraggingPartEvent` 14, `DragStartedEvent` 9
- `GadgetButton` 195, `GadgetButtonList` 211, `GadgetControlEvent` 12, `InGameBuildMenu` 423, `InGameTutorialMenu` 35, `PartBox` 161
- `PartButtonLock` 23, `PartCountChanged` 12, `PartCounter` 81, `PartListing` 1,425, `PartListingScrollbar` 131, `PartListingScrollbutton` 73
- `PartPlacedEvent` 17, `PartRemovedEvent` 14, `PartSelectedEvent` 9, `PartSelector` 454, `RotationTutorial` 481, `SchematicButton` 266
- `ToolboxButton` 139, `Tutorial` 650, `TutorialBook` 355, `UnavailablePartButton` 45, `UnlockRoadHogsParts` 60, `WorkshopTutorial` 258

### Level loading & world

- `AreaAchievement` 11, `AssetTextureLoader` 41, `BackgroundMask` 302, `BackgroundMaskPosition` 17, `BackgroundScaler` 16, `Bridge` 325
- `BridgeStep` 119, `Bundle` 395, `BundleDataObject` 66, `BundleSelector` 30, `BundleTexture` 36, `Collectable` 101
- `CollectableType` 5, `CollectBoxAchievement` 11, `ComponentHelper` 43, `Goal` 92, `GoalBox` 124, `LevelEndPig` 27
- `LevelLoadedEvent` 9, `LevelLoader` 416, `LevelLoaderMask` 18, `LevelManager` 1,749, `LevelRigidbody` 490, `LevelStart` 9
- `LevelStub` 11, `LevelUnloadNotifier` 20, `LightManager` 243, `LightTrigger` 76, `Loader` 125, `LoadLevelEvent` 15
- `LoadObject` 9, `MeshCombine` 346, `Mushroom` 40, `ObjectDeserializer` 912, `OneTimeCollectable` 285, `PointLightContainer` 280
- `PointLightMask` 140, `PointLightSource` 342, `PointLightUpdate` 12, `PositionSerializer` 64, `PressureButton` 121, `PressureButtonPressed` 9
- `PressureButtonReleased` 9, `ReplaceWithPrefab` 20, `SecretPlace` 86, `SecretStatue` 122, `StarBox` 88, `TransformCategory` 81

### Game modes & campaign

- `BaseGameMode` 605, `BirdCompass` 47, `BirdCompassIndicator` 156, `CakeCompass` 48, `CakeCompassIndicator` 155, `Challenge` 107
- `CrateCompass` 47, `CrateCompassIndicator` 157, `DailyLevel` 84, `Episode` 154, `EpisodeLevelInfo` 11, `GameLevelLoaded` 12
- `GameMode` 519, `GameplayRandom` 61, `GameStateChanged` 12, `GameTime` 106, `GameTimePaused` 9, `GhostPlayer` 39
- `GoalChallenge` 26, `InGameFlightMenu` 152, `InGameGUI` 237, `KingPigFeedLevel` 85, `LevelComplete` 1,304, `LevelInfo` 266
- `LevelRewardData` 16, `LevelRewardVideoButton` 5, `LevelRowUnlockDialog` 178, `LevelsUnlockDialog` 101, `ObjectiveAchieved` 3, `ObjectiveSlot` 127
- `PerfectFlightChallenge` 15, `PreviewMenu` 129, `RaceLevelButton` 181, `RaceLevels` 144, `RaceLevelSelector` 97, `RaceTimeCounter` 144
- `SandboxLevelButton` 309, `SandboxLevels` 122, `SandboxLevelSpecialButton` 71, `SandboxSelector` 77, `SandboxSkullLevelButton` 178, `SandboxUnlockDialog` 136
- `ScoreCounters` 112, `SpecialSandboxUnlockDialog` 169, `StarCountInfo` 29, `StarLevelTransition` 35, `StarsCounter` 55, `TimeChallenge` 25
- `TransportChallenge` 17, `UnlockLevelRowPanel` 146, `UnlockSandboxSequence` 102, `WaypointChallenge` 17

### Progress, saves & achievements

- `AchievementData` 276, `AchievementPopup` 86, `Achievements` 37, `ContraptionDataset` 51, `CryptoUtility` 98, `GameProgress` 1,153
- `LevelUpEvent` 9, `PlayerChangedEvent` 9, `PlayerLevelRequirement` 102, `PlayerProgress` 302, `PlayerProgressBar` 405, `PlayerProgressEvent` 18
- `PredefinedRewards` 201, `ProgressResetButton` 8, `SecureJsonManager` 27, `SettingsData` 347, `UserSettings` 101, `WPFPrefs` 128

### Cake Race & online

- `CakeRace/Cake` 79, `CakeRace/CakeRaceData` 111, `CakeRace/CakeRaceInfo` 281, `CakeRace/CakeRaceReplay` 337, `CakeRace/ObjectLocation` 42, `CakeRace/OfflineCakeRace` 329
- `CakeRace/OnCakeCollectedHandler` 4, `CakeRace/StartInfo` 50, `CakeRaceComplete` 382, `CakeRaceHUD` 302, `CakeRaceKingsFavorite` 85, `CakeRaceLockedDialog` 33
- `CakeRaceMenu` 1,225, `CakeRaceMeter` 106, `CakeRaceMode` 994, `CakeRacePersonalBestDialog` 73, `CakeRaceReplayEntry` 80, `CakeRaceTutorial` 198
- `CakeRaceTutorialBook` 70, `CakeRaceUnlockedDialog` 75, `ConnectToFacebookDialog` 33, `FacebookLoginButton` 36, `LeaderboardButton` 23, `LeaderboardCupInfo` 154
- `LeaderboardDialog` 661, `LeaderboardEntry` 214, `LeaderboardPlayerInfo` 201, `LeaderboardSeasonEndDialog` 119, `NetworkManager` 134, `OnlineNotice` 46
- `PlayFabLeaderboard` 65, `PlayFabManager` 88, `PlayFabMatchMaking` 86, `PlayFabRest` 406, `PlayFabUserHandling` 22, `PlayFabWorkingIcon` 42

### Rewards, customization & shop

- `AdReward` 275, `AdvertisementHandler` 199, `AlienCraftingMachineConverter` 199, `AlienCustomizationManager` 115, `BetterOffer` 80, `CheatsToggle` 30
- `CheatsUtility` 1,368, `ContentLock` 32, `CurrencyParticleBurst` 73, `CurrencyParticleEffect` 286, `CustomizationManager` 362, `CustomizationsFullCheck` 90
- `CustomizePartUI` 110, `CustomizePartWidget` 196, `CustomPartInfo` 29, `DailyChallenge` 964, `DailyChallengeButton` 376, `DailyChallengeData` 46
- `DailyChallengeDialog` 320, `DailyChallengeLoader` 285, `DailyChallengeNextCrates` 147, `DailyChallengeProgram` 185, `DailyChallengeRevealAd` 354, `DailyReward` 12
- `DailyRewardBundle` 28, `Dessert` 62, `DessertFood` 37, `DessertPlace` 20, `DessertsCounter` 50, `DessertSelector` 702
- `DoubleRewardButton` 371, `DoubleRewardIcon` 104, `DoubleRewardManager` 248, `ExtraCoinsRewardButton` 194, `FeedingPrize` 30, `FreeCrateAdReward` 179
- `FreeLootCrate` 84, `GetMoreScrapDialog` 64, `HatchManager` 189, `IAPInterface` 43, `IapManager` 1,403, `IapPriceButton` 196
- `IAPProductInfo` 45, `ICurrencyParticleEffectTarget` 12, `InGameInAppPurchaseMenu` 128, `InGameMechanicGift` 155, `JunkPrize` 16, `KingPigFeedButton` 93
- `KingPigFeedBuyButton` 13, `KingsFavoriteBubble` 77, `KingsFavoriteDialog` 85, `LootCrate` 199, `LootCrateButton` 454, `LootCrateGraphicSpawner` 200
- `LootCrateOpenDialog` 473, `LootCrateRewards` 550, `LootCrateSlot` 444, `LootCrateSlots` 268, `LootCrateType` 11, `LootRewardElement` 193
- `LootWheel` 898, `LootWheelPopup` 173, `LootWheelRewardingRoutine` 328, `LootWheelRewards` 332, `LootWheelSpinner` 229, `MenuLootCrateSlotIndicator` 124
- `NullIAP` 77, `OnPurchaseSucceeded` 45, `PartSecret` 105, `PowerupButton` 48, `PrizeType` 8, `PurchaseInfo` 326
- `PurchaseProductConfirmDialog` 234, `ResourceBar` 201, `ResourceBarItem` 100, `ResourceBarVisibilityConditions` 100, `Reward` 158, `RewardDataHolder` 114
- `RewardDialog` 651, `RewardIcon` 65, `RewardPigRescuePopup` 175, `RewardSystem` 450, `RewardTimeCounter` 195, `RewardVideoButton` 196
- `RewardVideoManager` 10, `RewardView` 170, `ScrapButton` 119, `Shop` 1,253, `ShopOpener` 20, `ShopRibbon` 20
- `ShopTabIndicator` 25, `SnoutButton` 96, `SnoutCoinAdRewardDialog` 254, `SnoutCoinShopPopup` 279, `SnoutCoinSingle` 56, `SoftCurrencyButton` 345
- `UnlockLootCrateSlotDialog` 234, `VirtualCatalogManager` 250, `VirtualProductInfo` 87

### UI, menus & localization

- `AnimatedButton` 173, `Button` 238, `ButtonAnimation` 160, `ButtonCallback` 25, `ButtonGrid` 76, `ButtonList` 115
- `ButtonLock` 102, `ButtonPulse` 85, `ButtonSwipe` 53, `CjkFontFallback` 96, `ComicPlayer` 343, `CompactEpisodeSelector` 852
- `CompactEpisodeTarget` 25, `ConfirmationPopup` 22, `CreditsCluster` 68, `CreditsMenu` 9, `CreditsScroller` 193, `CrossPromoButton` 120
- `CrossPromotionOverlay` 45, `CustomSpritePanel` 150, `Dialog` 52, `EpisodeButton` 206, `EpisodeSelector` 483, `EventProperty` 22
- `EventSender` 73, `ExtendedScrollList` 711, `FlowLayout` 91, `GridAnchor` 47, `GridLayout` 119, `GuiManager` 719
- `GUITextureAspectFix` 102, `HUD` 21, `HUDLayer` 34, `InactiveButton` 39, `InputEvent` 24, `LevelSelector` 1,114
- `LevelSelectorUnlockButton` 22, `LocalizationEntry` 22, `LocalizationReloaded` 9, `Localizer` 350, `MainMenu` 617, `MainMenuPromoPopup` 217
- `NeatLayout` 148, `NoiseLevel` 22, `NotificationButton` 8, `NotificationPopup` 38, `NotificationQueryDialog` 3, `PageDot` 26
- `PageScroller` 175, `PageSelector` 491, `Panel` 189, `PausePage` 13, `PullButton` 231, `PulseButtonEvent` 12
- `RefreshLocalizer` 98, `ScaleFixForSmallAspectRatio` 5, `ScreenPlacement` 137, `ScrollList` 703, `SettingsPopup` 67, `SkullPopup` 79
- `SliderButton` 55, `SliderToggle` 186, `SplashPlayer` 36, `SplashScreenSequence` 75, `SpriteFont` 64, `SpriteLocalizer` 114
- `SpriteText` 164, `TextDialog` 418, `TextMeshFormattedLocale` 47, `TextMeshHelper` 286, `TextMeshLocale` 86, `TextMeshLocaleShader` 33
- `TextMeshSpriteIcons` 150, `Tooltip` 127, `TooltipInfo` 45, `Ui/RuntimeUi` 531, `Ui/UiControls` 441, `UIEvent` 81
- `UserInputEvent` 3, `VerticalScrollButton` 48, `VerticalScroller` 190, `VisibilityCondition` 140, `VisibilityConditionManager` 148, `VisibilityMultiCondition` 123
- `VisibilityToggle` 52, `Widget` 60, `WidgetListener` 12, `WorkshopButton` 68, `WorkshopIntro` 86, `WorkshopMenu` 1,144

### Audio

- `AudioButton` 48, `AudioFX` 37, `AudioManager` 635, `AudioTimeRandomizer` 49, `AudioVolumeFader` 86, `CommonAudio` 1,250
- `ListenerPosition` 18, `MusicManager` 350, `PigExpressionSound` 10, `PitchRandomizer` 16, `PlayBundleAudio` 27

### Camera, graphics & presentation

- `AncestorPig` 339, `AnimateColor` 51, `AnimationHandler` 115, `AnimationLoop` 44, `AnimationStateRestore` 30, `ArtScale` 166
- `AtlasMaterials` 404, `AutoChildActivator` 48, `BeamLightMask` 170, `Billboard` 18, `Bird` 667, `BirdWakeUpEvent` 9
- `CameraPreview` 144, `CameraSystem` 20, `CloudCollider` 82, `CloudGenerator` 62, `CloudMover` 24, `ComplexVisibilityManager` 278
- `CustomShaderSprite` 45, `Cutscene` 148, `DecorationBalloon` 78, `DisableAfterAnimation` 29, `EffectManager` 140, `FaceRotation` 147
- `FixedRotation` 9, `IComplexVisibilityObject` 10, `IngameCamera` 1,040, `InstantiateOnStart` 26, `KingPig` 296, `KingPigMouth` 24
- `LayerHelper` 48, `MaterialAnimation` 131, `MaterialTexturePair` 10, `MenuCameraScroller` 9, `MenuContraptionController` 145, `MenuContraptionManager` 230
- `ParallaxCloudMover` 18, `ParallaxManager` 133, `Pig` 782, `PigHat` 142, `PigMask` 60, `PigMechanic` 60
- `PlayOnEnable` 24, `PlayParticlesOnCollision` 129, `PositionAnimator` 91, `RandomAnimPlay` 29, `RandomChildActivator` 37, `RandomRotation` 26
- `RealtimeParticles` 39, `RealtimeSkeletonAnimation` 9, `RenderQueue` 26, `RotateAnimation` 16, `RuntimeSpriteDatabase` 128, `SetRendererSortingLayer` 17
- `SimpleFloatingAnimation` 34, `Sprite` 285, `SpriteAnimation` 258, `SpriteData` 62, `SpriteIconData` 87, `SpriteManager` 107
- `SpriteMeshGenerator` 4, `SpriteReference` 7, `SpriteShineEffect` 119, `TimedHide` 26, `UnmanagedSprite` 233, `UnscaledAnimation` 25
- `UnscaledParticles` 23

### Core & platform

- `BaseTransform` 17, `BuildConfiguration` 43, `BuildCustomizationLoader` 118, `BuildCustomizationSpecificObject` 44, `CameraExportAction` 19, `ConfigData` 146
- `CoroutineRunner` 123, `DeviceInfo` 21, `Empty` 3, `EventManager` 48, `ExportAction` 12, `FPSCounter` 83
- `GameBuildCustomization` 13, `GameConfigurationManager` 138, `GameData` 344, `GameManager` 1,055, `GameObjectEvents` 41, `GizmoUtils` 18
- `InputManager` 54, `KeyListener` 149, `MathsUtil` 37, `MethodCaller` 313, `OnInitializeHandler` 1, `OnTimedOut` 1
- `ResponseCurve` 53, `Singleton` 29, `SingletonSpawner` 54, `State` 8, `TimeFormatter` 133, `TimeManager` 426
- `Tuple` 42, `URLManager` 63, `WaitForRealSeconds` 19, `WPFMonoBehaviour` 327

### Test adapters

- `PhysicsReplay` 555, `TestSupport/SaveCompatTestSupport` 362

### Desktop

- `Desktop/DesktopGraphicsPipeline` 325, `Desktop/DesktopSettingsPanel` 661, `Desktop/DisplayMetrics` 37, `Desktop/GraphicsOptions` 328, `Desktop/ScrollPager` 96, `Desktop/TextSharpener` 291
- `Desktop/TrackpadInput` 271, `Desktop/TrackpadSwipe` 89

## Appendix B — data-referenced names

This inventory used temporary logging in Namecheck's existing binary and Unity YAML parsers. The model found 31 component spellings in structured level payloads, 99 distinct resolved field bindings by declaring type (95 distinct field spellings), 33 engine-member lookup pairs, 161 MethodCaller component/method pairs across 81 target names, and 3,589 serialized YAML owner/key pairs across 395 owner names. The YAML total is an index of pairs seen by the checker, including recorded exceptions. Look up the original asset whenever migrating a serialized value. (`tools/namecheck/ObjectData.cs:209–250,453–545`, `tools/namecheck/YamlChecks.cs:89–179,249–331`.)

### Binary level data

Component names as stored. Namespace-qualified entries retain their original wire spelling.

- `ActivatedHingeDoor`, `AncestorPig`, `AreaAchievement`, `Bridge`, `CameraExportAction`, `CameraPreview`
- `CollectBoxAchievement`, `Collectable`, `DontUsePartChallenge`, `Fan`, `LevelBalloon`, `LevelManager`
- `LevelRigidbody`, `MentalTools.BezierCurve`, `MentalTools.BezierMesh`, `PartBox`, `PointLightSource`, `PositionSerializer`
- `PressureButton`, `RotationTutorial`, `StarBox`, `TimeChallenge`, `UnityEngine.BoxCollider`, `UnityEngine.Camera`
- `UnityEngine.HingeJoint`, `UnityEngine.MeshRenderer`, `UnityEngine.ParticleSystem`, `UnityEngine.Rigidbody`, `UnityEngine.Transform`, `UnmanagedSprite`
- `WindArea`

Fields grouped by the declaring C# type, including fields reached through inheritance. Engine-owned spellings and known misses are listed separately.

| Declaring type | Stored field names |
|---|---|
| `ActivatedHingeDoor` | `m_activatedAngle`, `m_inverted`, `m_pressureID`, `m_torque` |
| `AncestorPig` | `childObject`, `childPrefab` |
| `AreaAchievement` | `achievementId` |
| `Bridge` | `stepBreakForces`, `stepRopes`, `steps` |
| `CameraPreview` | `m_animationTime`, `m_controlPoints`, `m_easing` |
| `CameraPreview+CameraControlPoint` | `easing`, `position`, `zoom` |
| `CollectBoxAchievement` | `boxToCollect` |
| `DontUsePartChallenge` | `m_partType` |
| `ExportAction` | `forceEnd` |
| `Fan` | `alwaysOn`, `delayedStart`, `horizontalRamp`, `offTime`, `onTime`, `spinupRamp`, `startTime`, `targetForce`, `verticalRamp` |
| `Goal` | `m_extraTargetPart` |
| `LevelBalloon` | `useTargetAltitude` |
| `LevelManager` | `m_DessertsCount`, `m_SuperGlueAllowed`, `m_SuperMagnetAllowed`, `m_TurboChargeAllowed`, `m_autoBuildUnlocked`, `m_cameraLimits`, `m_cameraOffset`, `m_collectPartBoxesSandbox`, `m_constructionGridRows`, `m_constructionOffset`, `m_darkLevel`, `m_disablePigCollisions`, `m_extraPartsForSecondStar`, `m_gridCellPrefab`, `m_gridForSecondStar`, `m_oneStarContraption`, `m_partTypeCounts`, `m_partsToUnlockOnCompletion`, `m_prebuiltContraption`, `m_predictionOffset`, `m_previewDragging`, `m_previewMoveTime`, `m_previewOffset`, `m_previewTime`, `m_previewWaitTime`, `m_previewZoomOut`, `m_raceLevel`, `m_sandbox`, `m_secondStarConstructionGridRows`, `m_showOnlyEngineButton`, `m_threeStarContraption`, `m_tutorialBookPagePrefab` |
| `LevelManager+CameraLimits` | `size`, `topLeft` |
| `LevelManager+PartCount` | `count`, `type` |
| `LevelRigidbody` | `breakOnlyByBird`, `breakOnlyByGoldenPig`, `lockPosition` |
| `MentalTools.Bezier` | `nodes` |
| `MentalTools.BezierCurve` | `bezierCurve`, `bezierPointCount`, `loop` |
| `MentalTools.BezierMesh` | `borderPolygon`, `borderWidth`, `polygon` |
| `MentalTools.BezierNode` | `position`, `tangent0`, `tangent1`, `tangetType0`, `tangetType1` |
| `OneTimeCollectable` | `collected` |
| `PartBox` | `count`, `partType`, `tutoPage` |
| `PointLightSource` | `minColliderSize`, `size` |
| `PositionSerializer` | `childLocalPositions`, `prefab`, `prefabCache` |
| `PressureButton` | `m_oneTimer`, `m_pressureID` |
| `RotationTutorial` | `m_originalTargetRotation` |
| `TimeChallenge` | `m_targetTime` |
| `UnmanagedSprite` | `m_textureHeight`, `m_textureWidth` |
| `WindArea` | `m_calculateParticleValues`, `m_windPowerFactor`, `windDirectionHandle` |

Engine vocabulary includes special cases and observed unresolved lookups. ParticleSystem modules use separate typed logic (`ObjectDeserializer.cs:228–237`).

| Engine owner | Stored member names |
|---|---|
| `UnityEngine.BoxCollider` | `m_Center`, `m_Size` |
| `UnityEngine.Camera` | `m_BackGroundColor`, `orthographic size` |
| `UnityEngine.Color` | `a`, `b`, `g`, `r` |
| `UnityEngine.HingeJoint` | `m_AutoConfigureConnectedAnchor`, `m_Axis`, `m_ConnectedAnchor`, `m_ConnectedBody` |
| `UnityEngine.Keyframe` | `inSlope`, `outSlope`, `tangentMode`, `time`, `value` |
| `UnityEngine.MeshRenderer` | `m_Enabled` |
| `UnityEngine.Quaternion` | `w`, `x`, `y`, `z` |
| `UnityEngine.Rigidbody` | `m_IsKinematic`, `m_Mass` |
| `UnityEngine.Transform` | `m_LocalPosition`, `m_LocalRotation`, `m_LocalScale`, `m_RootOrder` |
| `UnityEngine.Vector2` | `x`, `y` |
| `UnityEngine.Vector3` | `x`, `y`, `z` |

`LevelManager.m_currentContraptionIndex` remains a known miss. Behaviour `m_Enabled` uses the special handler, and object header names are intentionally skipped. See the engine resolution notes above and [the known-unresolved list](../../tools/namecheck/known-unresolved.txt).

### MethodCaller and PullButton

Existing MethodCaller pairs, including the [19 tracked exceptions](../../tools/namecheck/known-methodcallers.txt). The two direct PullButton receivers are `WorkshopMenu.ChainPulled` and `WorkshopMenu.CraftSelectedPart` (`Assets/Scene/Scenes/UI/Workshop.unity:16060,16427`).

| Target component | Method names |
|---|---|
| `AudioButton` | `ToggleAudio` |
| `ButtonCallback` | `OkButtonPressed` |
| `CakeRaceMenu` | `GoToMainMenu`, `OpenLeaderboardDialog`, `StartRace` |
| `CakeRaceTutorialBook` | `TurnPageLeft`, `TurnPageRight` |
| `CakeRaceUnlockedDialog` | `Close`, `TryNow` |
| `CheatsToggle` | `Toggle` |
| `ComicPlayer` | `Continue`, `CrossPromoLink`, `ShowConfirmationPopup` |
| `CompactEpisodeSelector` | `GoToMainMenu`, `ReleaseRotation` |
| `ConfirmationPopup` | `DismissDialog`, `ExitGame` |
| `ConnectToFacebookDialog` | `Close`, `Login` |
| `CreditsMenu` | `CloseCredits` |
| `CreditsScroller` | `LaunchPrivacyPolicy` |
| `CrossPromoButton` | `OnPressed` |
| `CrossPromotionOverlay` | `CloseDialog`, `OpenUrl` |
| `CustomizePartUI` | `Close` |
| `CustomizePartWidget` | `OpenPartList` |
| `Cutscene` | `Continue` |
| `DailyChallengeButton` | `CreateNewChallenge`, `OnPress` |
| `DailyChallengeDialog` | `ChangeDays`, `ChangeLootCrate`, `Close`, `OpenChallengeLevel`, `OpenLootCrateShop` |
| `DailyChallengeRevealAd` | `WatchAd` |
| `Dialog` | `Close`, `Open` |
| `DoubleRewardButton` | `UnlockUI`, `WatchDoubleRewardAd` |
| `EpisodeButton` | `GoToLevelSelection` |
| `EpisodeSelector` | `NextPage`, `PreviousPage` |
| `ExtendedScrollList` | `ScrollLeft`, `ScrollRight` |
| `ExtraCoinsRewardButton` | `OnPress` |
| `FacebookLoginButton` | `ButtonPressed` |
| `FreeCrateAdReward` | `PlayVideo` |
| `FreeLootCrate` | `GiveReward` |
| `IapPriceButton` | `Purchase` |
| `InGameBuildMenu` | `NextTrack`, `PreviousTrack` |
| `InGameFlightMenu` | `CompleteLevelWithOneStar`, `CompleteLevelWithThreeStars`, `SetContraptionAsBluePrint`, `SetContraptionAsSuperBluePrint`, `SetSuperContraptionIndex` |
| `InGameMechanicGift` | `OnGiftButtonPressed` |
| `KingPigFeedLevel` | `GoBack`, `OpenShop`, `ShowTutorialScreen` |
| `KingsFavoriteBubble` | `OpenDialog` |
| `KingsFavoriteDialog` | `Close` |
| `LeaderboardDialog` | `Close`, `OpenCupView` |
| `LeaderboardSeasonEndDialog` | `Close` |
| `LevelComplete` | `LoadEndingCutscene`, `LoadRaceLevel`, `LoadSandboxLevelSelection`, `OpenObjectiveTutorial` |
| `LevelSelector` | `GoToEpisodeSelection`, `LoadEndingCutscene`, `LoadMidCutscene`, `LoadOpeningCutscene`, `NextPage`, `PreviousPage` |
| `LevelsUnlockDialog` | `DismissDialog` |
| `LootCrateOpenDialog` | `Close` |
| `LootCrateSlot` | `OnSlotPressed` |
| `LootWheel` | `Spin` |
| `LootWheelPopup` | `Close` |
| `LootWheelRewardingRoutine` | `OnPressed` |
| `MainMenu` | `LaunchFacebook`, `LaunchTwitter`, `LaunchYoutubeFilm`, `OpenCakeRaceMenu`, `OpenConfirmationPopup`, `OpenCredits`, `OpenGameCenter`, `OpenLevelMenu`, `OpenRovioProductsOverlay`, `OpenSandboxIAP`, `OpenShop`, `OpenToons`, `OpenUnlockFullVersionIAP`, `SetFullscreen`, `SocialButtonpressed` |
| `MainMenuPromoPopup` | `OnPressed` |
| `NotificationButton` | `ToggleNotifications` |
| `NotificationPopup` | `Close` |
| `NotificationQueryDialog` | `AcceptNotifications`, `DeclineNotifications`, `Discard` |
| `PageSelector` | `NextPage`, `PreviousPage` |
| `PartListing` | `Close`, `OpenShop`, `ToggleScope` |
| `PlayerProgressBar` | `LevelUp` |
| `PreviewMenu` | `OpenObjectiveTutorial` |
| `PurchaseInfo` | `Purchase` |
| `PurchaseProductConfirmDialog` | `Close`, `Confirm` |
| `RaceLevelSelector` | `GoToEpisodeSelection`, `OpenLeaderboard` |
| `RewardDialog` | `ClaimReward`, `Close`, `Open` |
| `RewardPigRescuePopup` | `ClaimReward` |
| `RewardVideoButton` | `AddRewardOnRetryLevel`, `StartRewardVideo` |
| `SandboxSelector` | `GoToEpisodeSelection` |
| `SandboxUnlockDialog` | `Close`, `Confirm` |
| `SchematicButton` | `OnPressed` |
| `ScrapButton` | `OpenWorkshop` |
| `ScrollList` | `ScrollLeft`, `ScrollRight` |
| `SettingsPopup` | `Close`, `Open` |
| `Shop` | `ChangeShopPage`, `Close`, `ConfirmLootCratePurchase`, `ConfirmPurchase`, `ConfirmRestorePurchasedItems`, `PurchaseItem`, `RestorePurchasedItems` |
| `ShopOpener` | `OpenShop` |
| `SnoutButton` | `OpenSnoutCoinPopup` |
| `SnoutCoinAdRewardDialog` | `Close` |
| `SnoutCoinShopPopup` | `Close` |
| `SpecialSandboxUnlockDialog` | `Close`, `Confirm` |
| `TextDialog` | `Close`, `Confirm`, `OpenShopPageAndClose` |
| `ToolboxButton` | `OnPressed` |
| `TooltipInfo` | `Show` |
| `TutorialBook` | `TurnPageLeft`, `TurnPageRight` |
| `UnlockLevelRowPanel` | `OpenUnlockDialog` |
| `UnlockLootCrateSlotDialog` | `Close`, `DiscardCrate`, `StartUnlockingNow`, `TryToUnlock` |
| `UnlockRoadHogsParts` | `Close`, `Confirm` |
| `WorkshopMenu` | `CollectReward`, `GoBack`, `OpenPartList`, `OpenShop`, `ResetScrap` |
