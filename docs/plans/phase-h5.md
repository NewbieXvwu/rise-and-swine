# Phase H5 — from readable to well-structured

H made the game code readable: one naming convention, namespaces and folders, no `goto`, named constants, typed messages and press actions. H5 makes it well-structured: fewer names looked up at run time, subsystems that own their state, event subscriptions that cannot outlive their owner, and a public surface that mods can bind to on purpose.

Base implementation PRs on current `main`. The counts below were measured on `origin/main` at `bd7ec065` (2026-12-10) with `rg` over `Assets/Scripts/Game` unless a step says otherwise; they are textual and only size the work. Every step measures its own sites with Roslyn when it starts.

## Why now, and why in this order

- **There is no release date.** The game ships when it is polished. Nothing below is cut for time.
- **The first public release freezes the API.** From the public mod launch ([modding.md](../architecture/modding.md), milestone 10) every release publishes `harmony-targets.txt`, and a renamed or moved method needs a forwarding stub for a minor version. Today there are no users, so changing a signature costs only our own work. After the release it costs every mod. Anything in H5 that changes signatures (steps 3 and 4) has to land before that release, or not at all.
- **The merge queue is the bottleneck.** About 50 PRs are open, most of them H3, H3g, I2 and I3 batches. A repository-wide rewrite conflicts with all of them. So H5 never runs two repository-wide passes at once, schedules each one for a short queue, and otherwise works one subsystem at a time, with one PR per file set in flight (CLAUDE.md: mechanical rewrites are separate tasks, one at a time).

## Rules for every H5 step

1. **Behaviour stays the same** unless a step says otherwise and has its own acceptance criteria (CLAUDE.md, "Behaviour must not change").
2. **One subsystem per PR**, about 1,500 changed lines at most, and never two open PRs on the same file. A step's batches follow the file ownership of the PRs already open.
3. **Mechanical passes are one tool-output commit** with nothing else in it, run on a fresh `origin/main` when the queue is short, then listed in `.git-blame-ignore-revs` in a follow-up commit.
4. **Pick the safety net that can actually see the change.**

   | Net | What it sees | What it does not see |
   |---|---|---|
   | `tools/format/compare_il.py` | Emitted IL, for the Editor and the macOS and iOS player configurations | Anything that is not code: prefabs, scenes, bundles |
   | Strict replay | Every active rigidbody's position, rotation and velocities at each of 120 steps, for 607 blueprints built from XML by `GameMode.BuildContraption` | Construction mode (grid edits, clear, auto-align, flip, blueprint save and load), menus, audio, rendering |
   | Statistical replay | Completion rates over 50 seeds × 1,000 steps | Bit-level differences |
   | I2 sample tests (`Assets/Tests/Samples`, `PlayModeSmoke/*SampleTests`) | Contraption queries, activation, `AutoAlign`, saved XML, 25 scripted grid edits, auto-build order, loot draws | Whatever a sample does not record |
   | PlayMode smoke | Splash → main menu → 1-1 | Every other screen |
   | NameGuards (EditMode) | Unity's own binding of prefab assets | Scenes (not opened in tests) |
   | Screenshots (`tools/screenshots/`) | A changed rendered path | Behaviour |

5. **"Why" comments travel with the refactor.** Whoever refactors a subsystem writes its "why" comments in the same PR. Every claim cites its evidence: a commit or PR, a decision note, or an experiment (for example a replay run showing that `FloatMath.Pow` is needed, as in the [CoreCLR float math note](../../.agents/notes/implemented/bug-fix/2026-12-07-coreclr-float-math.md)). A claim without evidence is written as a conjecture ("Probably …", "Not verified: …"). The reviewer checks every claim against its source.

## Order

| Step | Content | Starts when | Main safety net |
|---|---|---|---|
| 1a | Remove redundant same-type qualifiers | Tool now; pass when the queue is short | IL identical |
| 1b | Event topology document generated from code | Now | Generator self-test, staleness check |
| 1c | Owner-scoped `EventManager` subscriptions: design | Now (this PR's note) | Review |
| 2a | H4d assembly split; move test, replay and baking infrastructure out of Game | Queue drained | `AssemblySplit`, baked level checks, strict replay, player builds |
| 2b | I3: scene-level `GameObject.Find` chains become level data | After I3 D2 (#498) | Equality test over all 277 levels |
| 3 | Per subsystem: `transform.Find` → serialized references; owner-scoped subscriptions; `Contraption` composition; "why" comments | After 2a | NameGuards per batch; strict and statistical replay plus samples for `Contraption` |
| 4 | Public API shaping: Game stays public, a full-surface Game API snapshot, properties, fields and names per CLAUDE.md, an early `harmony-targets.txt` | After #441 and 2a (tools now) | Snapshot, IL proof with the rename map, strict replay |
| 5 | `LevelManager`: transition table (static page and recorder now, pinned table once seeded); no state objects | T0, T1 now; T2–T3 after 3 | Static page, transition recorder, strict replay |

## Step 1 — now, low conflict

### 1a. Redundant same-type qualifiers

Decompiled code qualifies a type's own members with the type name: `BasePart.Direction` inside `BasePart`, `EventManager.EventTypeManager<T>.handler` inside `EventManager` (`Core/EventManager.cs:12,21,26`). A rough textual count finds about 3,100 such qualifiers in 161 game files (`GameProgress` 311, `BasePart` 160, `CheatsUtility` 159, `ObjectDeserializer` 132). That is an upper bound: some qualifiers are needed.

1. **Tool PR.** `tools/format/SameTypeQualifiers/` ([note](../../.agents/notes/implemented/process/2026-12-10-same-type-qualifiers.md), `tools/format/README.md` "Same-type qualifiers (H5)"): drop `T.` when `T` is the containing type or an enclosing type of the use site and the shortened name binds to the same symbol, checked by recompiling every configuration that compiles the site rather than by speculative binding alone. It keeps the qualifier when a local, parameter, member or nested type of the same name would capture the shortened name, inside `nameof`, in attribute arguments and in `#if` branches that the given compile configurations do not compile. IDE0002 is not used: it also drops other qualifiers and type arguments, which H1.3 had to revert with `--allow-prefix`. Self-tests cover each refusal. Dry run at `dd653b58`: 3,341 qualifiers in 173 files, 16 left; IL identical in all five configurations.
2. **The pass.** Run on a fresh `origin/main` when few open PRs touch the 161 files. The tool lists the open PRs whose files it would change, so the timing can be chosen. Output is one commit, followed by the blame-ignore commit.

**Acceptance.** `compare_il.py` reports identical IL for the Editor, macOS IL2CPP and iOS IL2CPP configurations, plus the replay player's `RS_PLAYER_REPLAY` defines. The token proof (`SourceProof`, as in H1.2 and H1.3) shows that only qualifier tokens were removed. `tools/check.py` passes.

### 1b. Event topology document

A Roslyn generator (a `tools/analysis` subcommand) writes `docs/architecture/events.md`. For each of the 36 event types it lists every `Send` site (file, method), every `Connect` and `Disconnect` site (file, the lifecycle method it runs in, owner once 1c lands), and the types whose handlers can send further events. Current totals: `Send` 142 (134 in Game, 8 in `ScreenshotCapture`), `SendOnNextUpdate` 2, `Connect` 107 in 73 files, `Disconnect` 109 in 72 files. `tools/check.py` regenerates the document and fails when the checked-in copy is stale.

The document makes the 1c migration and step 5 reviewable. It does not change any code. It is a separate task from 1c.

**Acceptance.** The generator's self-test covers a method-group handler, a lambda handler, a generic `SubscribeTo<T>` site (`Replay/SimAttempt.cs:561`) and a handler that sends another event. The totals match the measurement above, adjusted for whatever has merged in between. The staleness check fails on a fixture that adds a `Connect`.

### 1c. Owner-scoped subscriptions: design

Design: [owner-scoped event subscriptions](../../.agents/notes/proposed/architecture/2026-12-10-owner-scoped-event-subscriptions.md). In short: `EventManager.Connect(owner, handler)` takes a `UnityEngine.Object`. The subscription stays in the same single multicast delegate, in the same slot a plain `Connect` would take, so dispatch order does not change. It is skipped and removed once the owner is destroyed, so a dead level's game mode can no longer answer the next level's `UIEvent` (the bug fixed by hand in [#49](https://github.com/NewbieXvwu/rise-and-swine/pull/49)). A namecheck ratchet reports an unowned `Connect` in a Unity type. The API PR and the `GameMode` pilot land when `Core/EventManager.cs` and `Levels/GameMode.cs` are free. The caller batches run in step 3.

## Step 2 — after the queue drains

### 2a. H4d assembly split, then infrastructure out of Game

1. **H4d S** as its [note](../../.agents/notes/proposed/architecture/2026-12-05-assembly-split.md) ("S 的 runbook" and "12-11 就绪检查") describes: one command (`tools/format/assembly_split.py`), run alone. It splits `Assembly-CSharp` into `RiseAndSwine.Game` and `RiseAndSwine.Desktop` only; it moves no file. Readiness at `a5c07fc9` (12-11): `plan.json` is valid (Game 702 files, Desktop 1, no `NOT ALLOWED` edge), `AssemblySplit compile` prints `no errors` with no define, `DEVELOPMENT_BUILD` and `RS_PLAYER_REPLAY`, the dry run (`compare_il.py --split … --synthesize-split … --player-define-sets`) finds 44 assemblies identical, and a full rehearsal of the command on a throwaway branch ended with "The split is committed and verified." (103 literals in 57 files, 114 IL string changes, 3,880 asset identifiers of 78 types in 427 prefabs, scenes and assets; 490 files in the split commit). The sequence:
   1. **Before the window.** Merge #532 (the binary level path) first: it conflicts with S in `link.xml` and three test files, and it removes two of S's run-time decisions (`ComponentHelper`'s `GetAssemblies`, `LevelDataNameTests`). After it, wait for main's local check to keep a compile-input snapshot of main: #532 deletes 11 C# files, and `AssemblySplit`, `compare_il.py --split` and `assembly_split.py` need a snapshot whose file list is the tree's. Merge or close #489 (test and Editor namespaces): S conflicts with it in 27 test files. PRs that add `"T, Assembly-CSharp"` strings (#517 and its stack #521–#524, #527, #528; #497, #469, #415, #398, #384) merge cleanly after S but name an assembly that no longer exists: merge them before S, or rewrite their strings to `RiseAndSwine.Game` after it.
   2. **The window.** Pause the merge queue and wait until no PR is merging. On a fresh `origin/main`: the rehearsal (note step 1), then `git switch -c refactor/assembly-split origin/main` and `python3 -I tools/format/assembly_split.py --work /private/tmp/rs-assembly-split` (about 8 minutes). It must end with "The split is committed and verified."
   3. **Unity checks.** S's own local check, under the Editor lock, from S's worktree with `RS_CAPTURE_INPUTS=1` (it keeps the head snapshot). It runs the compile, EditMode with NameGuards, PlayMode smoke and strict physics replay, restages bundles for the new script identities (T0) and checks the rewritten baked levels (`LevelBakeTests.EveryBakedLevelValidates` and namecheck's `BakedLevelOverrides`; the level data is not rebaked since I3 step (d)). Then the real IL proof with both snapshots and the allowlist (`--player-define-sets` too). On GitHub: `Checks`, `Linux Unity` (fresh bundles, players) and `iOS Release` builds, and `macOS Release` with `strict_replay` (Editor and IL2CPP, Mono and CoreCLR replay players, against a `strict_replay` run of the merge base). Review by a model from another provider.
   4. **After the merge.** The namecheck rule that rejects `Assembly-CSharp` in C# strings and asset identifiers; delete ModLoader's `InternalsVisibleTo("Assembly-CSharp")`; move the note to `implemented/`; resume the queue; open PRs that still name `Assembly-CSharp` rewrite their strings.
2. **Then, one PR per move**, measured first with `AssemblySplit graph --plan tools/analysis/AssemblySplit/plan-2a.json --place PhysicsReplay.cs=RiseAndSwine.Replay --place ReplayFixture.cs=RiseAndSwine.Game` (tools/analysis/README.md). At `a5c07fc9` it reports three edges to cut and nothing else that fails to compile once `InternalsVisibleTo` opens Game's internal members (26 members to Replay, 62 to TestSupport, one ModLoader member to TestSupport):
   - **Replay** (`Game/Replay/`, 10 files, about 4,000 lines; `Core/PhysicsReplay.cs`, 2,214 lines) moves to its own assembly. `ReplayFixture` stays in Game as the hook, and the harness that sets it moves out. Game still called `PhysicsReplay` itself in three Editor-only places, which move behind `ReplayFixture` first (done in `refactor/h5-2a-prep-cuts`, with the two cuts below; see the note): `BundleDataObject.cs:62,65` (`LoadEpisodeAsset<T>`, `ProfilePath`, `ReadsEpisodeAssets`, `UseStagedEpisodeBundles`), `Contraption.cs:577` (`AttemptSeed`) and `WPFPrefs.cs:61` (`ProfilePath`). After #532, Replay has 9 files (`LevelSceneSnapshot` is deleted) and `PhysicsReplay.cs` 1,785 lines; the edges are the same.
   - **TestSupport** (37 files, about 12,100 lines, Editor-only) moves to its own assembly. Game does not use it; only `PhysicsReplay.cs` does, through `TestTimeout` (`:972–992`). Replay ships in the replay player and TestSupport is Editor-only, so `TestTimeout` moves out of TestSupport rather than Replay referencing TestSupport (now `Game/Core/TestTimeout.cs`).
   - **SpineBake** (13 files, about 4,350 lines) becomes a runtime assembly that Game references (22 game files use it, and Desktop's `ScreenshotCapture`). It used Game once (`SpineCompactPlayback.cs:186` read `GameTime.RealTimeDelta`); that edge is cut first: `GameTime` now hands the getter to `SpineCompactPlayback.RealTimeDelta` at subsystem registration.
   - What must stay in Game becomes a thin `internal` hook with `InternalsVisibleTo`, in the pattern H4d already uses for `GameTime.CapturePinRealtime` (`Core/GameTime.cs:16–21`): the game exposes a switch, and the tool sets it.
   - `AssemblySplit` reads `Assembly-CSharp`, so it measures these moves only until S lands. The first move PR after S first gives `graph` and `compile` a source-assembly option (`RiseAndSwine.Game`), tested on S's head snapshot.
3. **Script identity changes are data changes.** Moving a type to another assembly changes its `m_EditorClassIdentifier` in every asset (`SpineBakedRenderer` alone has 1,647) and its MonoScript identity in bundles. Each move PR rewrites the identifiers with `namespace_pass.py`'s structured rewrite, in the baked levels (`Assets/LevelBaked/`) as in every other asset, and restages bundles. Since I3 step (d) deleted the binary level data and `LevelBaker`, the baked levels are the level data and nothing rebakes them: their diff may contain only identifier strings, and `LevelBakeTests.EveryBakedLevelValidates` and namecheck's `BakedLevelOverrides` must pass on it ([note](../../.agents/notes/implemented/architecture/2026-12-10-delete-binary-level-path.md)).

**Acceptance.** `AssemblySplit graph` shows no edge from Game to the moved assemblies. `compile-check.py` passes for every configuration, including `DEVELOPMENT_BUILD` and `RS_PLAYER_REPLAY`. The release player's Game IL changes only by the removed types and the hooks. Strict replay is identical. The baked levels still validate. The macOS replay player builds and matches. `StaticStateResetTests` lists the new assemblies.

### 2b. I3: scene `Find` chains become level data

`LevelManager.OnDataLoaded` chooses the ambient sound by probing the scene: eight `GameObject.Find("Background_…")` calls with `m_darkLevel` mixed into the chain (Jungle and Plateau are checked before darkness, `Levels/LevelManager.cs:754–785`). The names carry Unity's duplicate suffixes (`"Background_Cave_01_SET 1"`), and `GameObject.Find` skips inactive objects.

1. After I3 D2 (#498), `LevelDefinition` gets an ambient field. A level's ambient is its own property, and data mods already edit `LevelDefinition`. The alternative, a component on the background prefabs, would add a new MonoBehaviour to the background prefabs and change every bake that contains one.
2. An Editor script loaded every level the way the physics replay does, evaluated the old chain on the loaded scene (same order, same active-object rule, same `m_darkLevel` precedence) and wrote the result into the definition.
3. An EditMode test asserted that, for all 277 levels, the stored ambient equals what the old chain returns. I3 step (d) deleted the tool and the test with the binary data; namecheck's `level-definitions.txt` now pins the values.
4. The other 52 `GameObject.Find` sites (`LevelComplete` 22, `MainMenu` 5, `CreditsScroller` 4, …) are migrated in step 3. Only chains that encode per-level data move to I3.

**Acceptance.** All 277 levels are equal. Strict replay is identical. Screenshots of one level per ambient show no change. The audio source spawned at load is the same clip (smoke assertion).

## Step 3 — interleaved by subsystem

Each subsystem takes its step-3 PRs one after another, never two on the same files. Suggested order, from least to most physics: Ui and Menus → Rewards and Store → Online → CakeRace → Levels → Parts → Construction and `Contraption`.

### 3a. `transform.Find` → serialized references

There are 370 `transform.Find` calls in 102 files and 60 `GameObject.Find` calls in 16 files. H kept every GameObject name and path fixed. H5 removes these lookups **by hand, subsystem by subsystem, when a step-3 refactor touches that subsystem anyway** (the same rule as the "why" comments: the migration travels with the refactor). Each site is reviewed with evidence: the target exists at edit time in the same prefab as the script, in every prefab and scene that uses the script (found by script GUID, as #443 did); the path is unique (`Transform.Find` takes the first sibling of a name, and a serialized reference must not depend on that order); for a `GameObject.Find` site, the target and all its ancestors are active; and no code renames, re-parents, destroys, reorders or re-instantiates the target, or creates an object that the lookup would find first. A site that fails one of these, or whose miss is normal (#443's "(b)" class), stays in code with a comment, or gets its own change.

Classifying sites as provably safe ("Auto") and migrating those by tool was tried and [rejected](../../.agents/notes/rejected/architecture/2026-12-11-static-find-auto-migration.md): once the classifier was sound, none of the 486 sites was Auto, and making it both sound and useful would need full dataflow analysis. `tools/analysis/FindClassifier` stays as an **inventory**: it writes [every site with the hazards it found](../reports/find-inventory.md) (Roslyn for the code, the name checker's YAML reader for prefabs and scenes, no Unity), and its [note](../../.agents/notes/proposed/architecture/2026-12-10-transform-find-classifier.md) says what it sees and what it does not. An empty hazard list is not a proof. Changes to the hierarchy it cannot tie to a site are listed once, by folder.

The field holds the same type the old code used after the lookup (`Transform` or `GameObject`). A `GetComponent` after the `Find` becomes a typed field only when the component exists on the prefab at edit time.

Per batch (one subsystem, inside or next to its refactor PR):

- The inventory is regenerated, and its rows for the subsystem go in the PR description with the evidence for each site.
- A NameGuards EditMode test (as H3d does for press actions) asserts that every migrated field is set on every user asset and points at the object the old path finds; the scene-instance YAML check from the migration-tool work (`check-migrations`, parked in #526) covers what the Editor test cannot see.
- PlayMode smoke runs, plus screenshots for UI batches.
- Strict replay runs for Parts batches (`GrapplingHook` 10 sites, `ExplodingGrapplingHook` 8, `SpotLight` 8, `Rocket` 6).
- When a level-placed prefab changes, the baked levels that place it must still pass `LevelBakeTests.EveryBakedLevelValidates` and namecheck's `BakedLevelOverrides`, and strict replay runs (nothing rebakes them since I3 step (d)).

### 3b. Owner-scoped subscription batches

These follow the [1c note](../../.agents/notes/proposed/architecture/2026-12-10-owner-scoped-event-subscriptions.md): 95 unowned `Connect` sites in Unity types, batched by folder (Menus 30, Levels 17, Parts 10, Store 7, Construction 6, Ui 6, Rewards 5, CakeRace 4, Audio 4, …). Each batch only adds an owner, and the existing `Disconnect` calls stay. Proof: `compare_il.py` differs only in the methods containing the migrated calls; strict replay is identical; PlayMode smoke runs. The namecheck ratchet shrinks with each batch.

### 3c. `Contraption` composition

After the H3g `partial` slices (#434, #436, #440), the H3g X candidates become H5 work. `Contraption` (2,508 lines) gets three plain C# objects that it owns. The design, with the member-by-member assignment, the physics paths and the proof rules, is in the [Contraption composition note](../../.agents/notes/proposed/architecture/2026-12-11-contraption-composition.md):

- `ContraptionGrid`: the grid map, neighbour queries, `CanConnectTo`, auto-align, flip, placement checks and the validation cache.
- `ContraptionPower`: the three per-direction part counts, activation and engine switching.
- `ContraptionJoints`: the joint table, the ropes, the connected-component table (with each component's engine power, gearbox, motor wheels and ground-touch time) and the rope search.

Edits (`SetPartAt` and the `Remove…` methods), `StartContraption`, `Update` and `FinishConnectedComponentSearch` stay in `Contraption`: they are where the three tables meet the boosts, and their call order is the behaviour. The [H3g constraints](../../.agents/notes/proposed/architecture/2026-12-08-h3g-class-split.md) apply unchanged, and the note adds three rules. The helpers are created only in field initializers, take no reference to the owner, to each other or to `m_parts` (which `StartContraption` replaces), and get what they read as parameters on each call. `Contraption` keeps its public signatures as one-line forwarders until step 4.

**Order.** D (delete the dead members) → T (`compare_il.py --member-moves`, sample supports that reflect by field path, a 1,000-step strict replay compared with the merge base) and S (the construction samples below) → X1 joints → X2 power → X3 grid → R in step 4 (call sites go to the helpers, forwarders are deleted). One PR at a time on `Contraption*.cs`.

**Safety net.** These slices change IL on the physics path, so each one runs:

- `compare_il.py --member-moves`: differences only in `Contraption` and the new type, of the forms the note lists;
- strict replay, identical in the Editor, also at 1,000 steps against the merge base;
- the macOS replay player, every backend compared row by row with the merge base (H3g X);
- the five sample tests, byte for byte.

The statistical replay runs once after X3, against the checked-in Editor baseline, to confirm feel; it cannot see a bit-level regression, so it does not gate a single slice.

Strict replay hashes only rigidbody trajectories of contraptions built from XML. Construction mode is covered by the I2 samples: `ContraptionSampleTests` (queries, activation, `AutoAlign`, saved XML), `BuildUiSampleTests` (25 `SetPartAt` edits, `ClearCollidingParts` branches), `AutoBuildSampleTests` and `BalloonSandbagSampleTests`. Before the grid slice, a sample for clear, blueprint save and load and flip is recorded on the old code where the existing samples do not cover them. There is no undo in the construction code today (`rg -i undo Game/Construction` finds nothing), so there is nothing to sample there.

### 3d. "Why" comments

Each step-3 PR writes the "why" comments of the code it restructures, under rule 5 above.

## Step 4 — public API shaping

**Starts after** #441 (merged: prefabs no longer name the methods buttons call) and after 2a (the assembly boundary and the moved infrastructure fix what the Game surface is). Design: [Game API shaping](../../.agents/notes/proposed/architecture/2026-12-11-game-api-shaping.md), which re-examines the "do not narrow" point of the [I4 public API note](../../.agents/notes/proposed/architecture/2026-12-06-modding-public-api.md) and keeps it. Inventory: [docs/reports/game-api-inventory.md](../reports/game-api-inventory.md), generated by `tools/analysis/GameApi` (regenerate it before each sub-step).

At `6f7c5773` Game has 938 types visible outside the assembly (699 top-level; 505 are MonoBehaviour or ScriptableObject classes in a file of their name, which assets bind by script GUID when they use them) and 5,148 public or protected members (343 of them protected, plus 5 protected nested types). Of the members, 943 are used only inside their own type, 1,087 only inside their subsystem folder, 1,457 from another game folder, 465 nowhere in code, and 1,196 from code that is not in `RiseAndSwine.Game` after S and 2a (per consumer, overlapping: Desktop 175, the Editor assembly 71, TestSupport 533, Replay 125, SpineBake 1, tests by name 250 members plus 70 types; 212 only because the member they override or implement is). All of those uses are this repository's own code; there are no mods yet. No test assembly can reference `Assembly-CSharp` today; the tests reach game code by reflection strings.

Decisions:

1. **Game stays public.** Type-level `internal` was proposed and rejected: it breaks goal 3 in practice, because a typed Harmony patch (`[HarmonyPatch(typeof(Contraption), nameof(Contraption.IsBroken))]` with a typed `__instance`) no longer compiles and mods fall back to strings and `AccessTools`, or to a publicizer re-run after every update. RimWorld, Valheim (BepInEx) and KSP keep their game assemblies public too. The note has the before/after example.
2. **Only `RiseAndSwine.Modding` carries a SemVer promise.** Game is the at-your-own-risk tier; what mods need as value copies (contraption and part state, level phase, game time) still goes through Modding services and events: the [contraption query](../../.agents/notes/proposed/feature/2026-12-09-mod-contraption-query.md), I4's `LevelPhaseChanged`, and a game-time query when one is needed.
3. **Game API snapshot**: namecheck check 33 writes Game's whole public surface (and its serialized field names) to `tools/namecheck/expected/game-api.txt` in check 19's line format, so any change to it is a reviewed diff. It is a record, not a promise, and has no version.
4. **The zero-user window is spent on names and shapes (4d)**: side-effect-free queries (209 parameterless `Is`/`Has`/`Get`/`Can`/`NumOf`/`Should`/`Was` methods, 94 of them on override chains) and getter/setter pairs (21) become properties; public fields on MonoBehaviours and ScriptableObjects (775) become `[SerializeField] private` fields with properties where other types use them, and the 349 serialized fields used only in their own type (308 of them public fields on Unity objects) become `[SerializeField] private` directly; members get PascalCase names. Rename and reshape freely now, without forwarding stubs.
5. **Member-level narrowing is allowed, not required**, for members the inventory shows are unused outside their type or folder, when it is safe: Unity-serialized fields keep `[SerializeField]`; members reached by the known `BindingFlags.Public` reflection sites (`SimAttempt`, `SimWorld`, flagless `GetMethod` in tests), level-data members that would become a base class's private field, members named in `tools/namecheck/level-set-members.txt` (what the deleted binary level data set: a rename or move changes their line too), `XmlSerializer` members and overrides are refused.
6. **`harmony-targets.txt` is published as soon as names settle after 4d**, not only at milestone 10. Per-release diffs, release notes and one-minor-version forwarding stubs for renamed targets start at milestone 10.
7. **A typed sample Harmony mod** is an acceptance item of milestone 10 (the SDK): it compiles against the Game reference assembly with `typeof`/`nameof` targets and a typed `__instance`, and runs in the desktop player.
8. **`InternalsVisibleTo`** stays limited to this repository's assemblies (today only `RiseAndSwine.Desktop`), never a mod; an assembly is added only when it calls an `internal` hook.

Order:

| Sub-step | Content | Starts when | Safety net |
|---|---|---|---|
| 4.0 | The inventory tool and report (this design's PR) | Now | Self-test |
| 4a | Check 33 and the initial `game-api.txt`; the namecheck Unity stub gains the Unity types Game's public signatures use (the inventory lists them) | 2a merged | Self-test; `tools/check.py` |
| 4b | Tests reference `RiseAndSwine.Game` and call it directly instead of finding it by string (320 test-string entries today), except tests that check names on purpose | S and 2a | The tests |
| 4c | Tool PR: `compare_il.py --member-renames` maps a method to a property accessor (`X()` → `get_X`, with its override chain) and a public field to a private field behind a trivial property (done: `"becomes"` entries, `RenameMembers check-accessors`, and `apply`, which writes the change; `tools/format/README.md` "Methods and fields that become properties (H5)"); `--allow-access` masks member visibility bits, lists every change and accepts narrowing only, and `RenameMembers --allow-access` makes a field used only in its own type private, with `[SerializeField]` where Unity serialized it, each one a `"private"` entry the IL proof checks (done for fields; narrowing methods and other members is not); RenameMembers refuses what decision 5 refuses, including reflection that lists members by visibility at listed sites | Now | Self-tests |
| 4d | Style inside Game, per subsystem and where possible with that subsystem's step-3 PR: decision 4, plus optional narrowing under decision 5; each PR updates `game-api.txt`. Animation event receivers stay methods. Fields the replay lists by name (every instance field of Assembly-CSharp and the assemblies it references: `[field-names]` in `reflection-sites.txt`) are renamed like any other: the replay's field names are diagnostic output, and each PR lists the "replay keys that change" that `check-accessors` and `apply` print (the note's "回放字段名的取舍") | 4a and 4c | IL proof with the rename map and `--allow-access`; strict replay; NameGuards; the baked level checks (`EveryBakedLevelValidates`, `BakedLevelOverrides`) when a level-data member is renamed |
| 4e | The first `harmony-targets.txt`, from check 33's generator over every non-compiler-generated method, kept current by the check | 4d's names settled | `tools/check.py` |

4b and 4d are not one repository-wide rewrite; they interleave with other work.

**Acceptance.** After 4a, a change to Game's public surface without a snapshot change fails `tools/check.py`. Before 4e, the inventory's style columns are zero or every remaining entry has a stated reason. At milestone 10, the typed sample Harmony mod compiles and runs.

## Step 5 — `LevelManager`: transition table, no state objects

Design: [LevelManager transition table](../../.agents/notes/proposed/architecture/2026-12-11-levelmanager-transition-table.md). The generated table: [game-states.md](../architecture/game-states.md).

What the code does today, measured on `origin/main` at `3f5afc66` (2026-12-11) with the generator below. `LevelManager.GameState` has 24 states. `LevelManager.SetGameState` hands the current and the requested state to the game mode's `SetGameState(current, requested)` (`BaseGameMode`, `CakeRaceMode`), which runs the requested state's side effects and returns the state to store; LevelManager stores it and then sends `GameStateChanged`. No request is refused, so which transitions exist is decided by the conditions around the 46 requests in game code (8 files; 27 more in Editor, replay and capture tooling, 7 files). `Continue` is never stored: both modes turn it into `Building`, `CustomizingPart`, `Running` or `Completed` by the source state, without running those states' side effects. Four states (`IngamePurchase`, `Purchasing`, `Snapshot`, `MechanicInfoScreen`) are named by nothing but the enum. 20 receivers handle `GameStateChanged`, among them the physics objects (`LevelRigidbody`, `Bridge`, `PressureButton`, `WindArea`, `Goal`) and `AncestorPig`, which calls `UnityEngine.Random` on `Building` and `Running`.

1. **T0 (this design, now).** `tools/namecheck/GameStateTable.cs` writes `docs/architecture/game-states.md`: every request with its conditions and the source states they allow, each mode's statements per requested state in order with what they may reach (`UnityEngine.Random`, `Time.timeScale`, rigidbody flags, events, `GameProgress` writes), the stored state, the (source, stored) pairs, the receivers and every other reader. It is a static upper bound. `tools/check.py` fails when the page is stale, so every PR that changes a transition shows it in its diff. No game code changes.
2. **T1: recorder and pinned table.** An Editor-only (`#if UNITY_EDITOR`) `internal static event LevelManager.StateStored`, raised in `SetGameState` after the state is stored and before `GameStateChanged` is sent, with (mode, source, requested, stored); cleared in `ResetStatics`. The Editor-only `TestSupport/GameStateRecorder` records each request between the driver's `Open` (after its first scene) and `Close` (the end of its script), marking those from tooling (test drivers, the replay harness, the screenshot tool) by the source file of the caller on the stack, from the list `GameStateTable` reads too. `GameStateTransitionLog` in `PlayModeSmoke` arms it in each smoke test and I2 sample test and, when the driver is done, fails that test on a (mode, source, requested, stored) row missing from `Assets/Tests/Samples/Expected/GameStateTransitions.txt`; `MainMenuToLevelCompleteAndSave` also pins its exact sequence (`GameStateSequence.txt`). Both lists are seeded from `Library/Samples/` after the first full PlayMode run. `tools/check.py` checks that every observed row is within the static page's bound (name checker 28). Proof: `compare_il.py --player-dag 200000P --player-define-sets` finds `Assembly-CSharp` identical in every player configuration (only the Editor build and the PlayMode smoke tests differ); PlayMode smoke and samples pass.
3. **T2: dead states.** Remove the four states nothing names, giving every remaining member its current value explicitly; update the `LevelPhase` draft of the I4 note. Proof: IL differs only in the enum; strict replay identical; the page loses the four sections and nothing else.
4. **T3 (optional): one `Continue` rule.** Both modes resolve `Continue` with the same chain; it becomes one pure helper called at the same place in each case, and the generator learns to evaluate it, so the page's "stores it as" lines stay byte-identical. Proof: IL differs only in the two `Continue` cases and the helper; strict replay identical; page unchanged.
5. **State objects (`OnEnter`/`OnUpdate`/`OnExit`): not done.** The table shows no exit actions, entry actions that depend on the source in two places, a pseudo-state (`Continue`) that is a rule rather than a state, and most per-state behaviour outside LevelManager (20 receivers, about 45 readers). State objects would move only the two modes' switch cases and five `Update` methods, across frames and classes, for no reader-visible gain. Revisit only if a third game mode appears (for example from a code mod).

**Acceptance.** T0: the page matches the code and its self-test covers each rule. T1–T3: as listed above, each with strict replay identical and no change to the static page except what the PR states.

## Rejected in this plan

- **Splitting `EventManager` into a global bus and a per-level bus.** The most attractive option, because a level's subscriptions would die with the level's bus. But the subscribers of level events include objects that outlive the level: `GameManager` (`UIEvent`), `MusicManager` (`GameStateChanged`, `LoadLevelEvent`), `AudioManager` (`GameTimePaused`, `LevelLoadedEvent`) and `GameProgress` (`LoadLevelEvent`), all kept with `DontDestroyOnLoad`. Two buses dispatch one event in two passes, which changes the order between level and non-level handlers, and that order is behaviour (`GameStateChanged` has physics subscribers). Owner-scoped subscriptions (1c) get the same lifetime guarantee on one bus.
- **Turning getters into properties now.** They are public signatures in files that #441, H3 batches, H3g slices and I2 batches are all editing. Converting them before #441 and H4d means a repository-wide rename in the middle of the busiest queue. It waits for step 4d.
- **A repository-wide "why comments" pass.** Comments written without evidence restate the code or guess. A wrong "why" in decompiled physics code is worse than none, because the next reader trusts it. Comments are written by whoever restructures the code, with evidence (rule 5).
