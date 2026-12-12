# Rise and Swine: rules for agents and contributors

`CLAUDE.md` is a symlink to this file. Every agent (Claude, Codex, DeepSeek, Gemini) and every human contributor works by these rules.

## What this project is

A maintained fork of a decompiled Bad Piggies 2.3.6. It is on Unity 6 (Universal Render Pipeline, IL2CPP) and ships Apple Silicon macOS and unsigned iOS builds. The goals, in priority order:

1. **The original game must feel exactly the same.** Physics behaviour is the core of the game. A behaviour regression is the worst kind of bug here, worse than slow or ugly code.
2. Readable, modern code. A modder should be able to read the game's code the way people read Minecraft's.
3. Freedom for modders: data mods and Harmony-level code mods. iOS, Android and Web cannot load C# mods; say so when a mod is loaded there.
4. The main line targets Unity 6.7 LTS, and the code must also compile on Unity 7.0.

## Repository layout

| Path | What it is |
|---|---|
| `Assets/Scripts/Game/` | The game code (about 700 files): the decompiled game and the code this fork added to it, in one namespace folder per subsystem (`Audio`, `CakeRace`, `Cameras`, `Construction`, `Core`, `Levels`, `Localization`, `Menus`, `Online`, `Parts`, `Presentation`, `Replay`, `Rewards`, `Saves`, `SpineBake`, `Store`, `TestSupport`, `Ui`; namespace `RiseAndSwine.<folder>`). It still compiles into `Assembly-CSharp`. Fork code that every platform uses lives here too, such as the URP bootstrap, RCAS and the graphics options in `Presentation/`, and the trackpad input and the settings panel. |
| `Assets/Scripts/Desktop/` | Desktop-only code (`ScreenshotCapture`), also compiled into `Assembly-CSharp` until the H4d split. |
| `Assets/Scripts/Messages/`, `Modding/`, `ModLoader/` | Assemblies written for this fork: the typed messages, the modding API (`RiseAndSwine.Modding`, versioned by `tools/namecheck/expected/modding-api.txt`) and the mod loader. |
| `Assets/Scripts/Assembly-CSharp/` | Decompiled third-party code only, each in its own read-only assembly: the `e2d*` terrain files (`RiseAndSwine.ThirdParty.E2d`) and `MentalTools/`. PlayFab, Ionic and the Spine runtime have been deleted. |
| `Assets/BundledAssets/` | Content shipped in AssetBundles, including level data (`*_data.bytes`). |
| `Assets/Editor/` | Build scripts used by CI (`MacReleaseBuild`, `IosReleaseBuild`, `ReleaseBuildSteps`, `CreateAssetBundles`) and Editor tools such as the level baker (`LevelBake/`). |
| `Assets/LevelBaked/` | Every level baked by `LevelBake`, one folder per episode: a prefab with the record table and the records that have prefab overrides, the level's terrain sections, and a report per level. Each level loader refers to its baked level, so the bakes ship in Resources with the loaders (never in an asset bundle: `BakedLevelReferenceTests`); every level still loads its binary data until its episode is switched to `Baked`. Rebake them with `LevelBaker.BakeAll()` after changing a level's data, a template or the baker, never edit them by hand: an unchanged level rebakes to the same bytes, every Unity check rebakes the pilot levels, and when a change can alter the bakes (`tools/ci/affected.py level-bake`) it rebakes every level and fails on any difference. |
| `.github/` | CI workflows and the scripts that install Unity on macOS runners. |
| `tools/` | Scripts and tools outside the Unity project: `check.py` and the Roslyn name checker (`tools/namecheck/`), the local Unity check, the Editor lock and the compile check (`tools/ci/`), the physics replay baselines and comparisons (`tools/physics-replay/`), analysis scripts, texture upscaling, the screenshot comparison (`tools/screenshots/`), the formatter passes and their proofs (`tools/format/`). |
| `.claude/skills/` | Agent skills: Unity's own (`unity-cli`, `unity-pipeline`) and `write-notes-like-deepseek` for decision notes. Agents other than Claude can read the `SKILL.md` files there directly. |
| `.agents/notes/` | Decision notes: why things are the way they are, and rejected alternatives. |

## Names are data: read this before you rename anything

In this project, many member and type names are stored in data and looked up by string at run time. Renaming one still compiles, but the game silently breaks. Before you rename or remove a field, property, method, class or enum value, check every list below.

1. **Level data `.bytes`** (`Assets/BundledAssets/**/*_data.bytes`). Rovio's private binary format stores about 80 **field names** directly, for example `m_constructionGridRows`, `m_partTypeCounts`, `m_targetTime`, `m_pressureID`, `targetForce`, `m_darkLevel`, `m_oneStarContraption`, `m_threeStarContraption`. `ObjectDeserializer` assigns them by name with `GetField`/`GetProperty` and **silently skips** names it cannot find. `[FormerlySerializedAs]` has no effect on this path. The hand-written aliases in `ObjectDeserializer` (`"time"` → `m_Time`, `m_IsKinematic` → `isKinematic`, `"orthographic size"`) exist for this reason. To rename such a member, keep its old name with `[LevelDataName("m_old")]` (plus `[FormerlySerializedAs("m_old")]` for prefabs and scenes), as `TimeChallenge.TargetTime` does: `ObjectDeserializer` tries the current name first and the alias only after no field or property has that name, and `Generic`, array and curve blocks only go to fields. `tools/namecheck` resolves every level name through the aliases and rejects one that is empty, repeated, shadowed by another member, lost under an override or redeclaration that does not repeat it, on a property without a setter (or one that is private to a base class), or one of the names the deserializer handles itself.
2. **Press actions** (formerly `MethodCaller` and `PullButton.methodToCall`): a button's call is a typed `PressAction` component on the button's GameObject (`Button.m_action`, `AnimatedButton.m_action`, `PullButton.m_action`); prefabs and scenes no longer store method or component names ([typed method calls note](.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md)). Code that gives a button its call at run time uses the action's `Set` and `Button.SetAction`. A `PressAction`'s nested `Kind`, and every other enum it serializes (such as `CrossPromotionOverlayAction.m_linkType`), is stored as a number: append members, never reorder or renumber them (the namecheck snapshot `press-actions`). The removed `methodToCall`, `callObject` and `DraggableButton` message keys may stay in assets until they are reserialized, but only empty (namecheck).
3. **`EventProperty`**: buttons store the event they send as the **integer value** of `EventProperty.EventType`, so never reorder or renumber it. A UI event stores its `UIEvent.Type` as a number in a string, so never reorder or renumber `UIEvent.Type` either. Event classes are not looked up by name. Level data stores `LevelLoader.DataType` as a byte, baked levels store it and `BakedLevel.EngineMember`, and level loader prefabs store `LevelLoader.DataSource`, as numbers too: never reorder or renumber them (the namecheck snapshot `baked-level-enums`).
4. **Messages**: the game's former `SendMessage` names (`Lit`, `TextUpdated`, `OnDataLoaded`, `VerticalScrollButtonActivate`, `On{Show,Hide,Enable,Disable}Button`) are now interfaces sent with `MessageDispatch` (`Assets/Scripts/Messages/`). A rename is a compile error; keep the receivers and their order exactly as `SendMessage` had them (`MessageDispatchTests`). No string message is left (`PullButton.methodToCall` was the last, now a press action); do not add new `SendMessage` / `BroadcastMessage` calls.
5. **Save data keys**: `GameProgress` (`Progress.dat`, AES with a SHA1 check), `Settings.xml`, `PlayerPrefs` keys, and the contraption XML from `WPFPrefs` (`partType` is stored as the **integer value** of the enum, so never reorder or renumber `LegacyPartType`, formerly `BasePart.PartType`). Part keys are still built from an enum member's name (`"part_" + part.ToString()`), so renaming a `LegacyPartType` member changes them. The save text of `LootCrateType`, `BasePart.PartTier`, `PlayerProgress.ExperienceType` and `LootCrateSlot.State` comes from the name tables of `RiseAndSwine.Saves` (`LootCrateSaveNames` and the others, snapshot `save-enum-names.txt`), but the app config and the crate graphics still look those members up by name, so do not rename them either; never renumber them. Key text belongs in the catalogues of `RiseAndSwine.Saves` (`ProgressKeys`, `SettingsKeys`, `PrefsKeys`, `ProgressTimerIds`): add a new key there, never as a literal at the call site. Namecheck checks every argument of a `[SaveKey]` parameter (`save-key-source`); the call sites not migrated yet are counted in its style baseline ([save DTOs note](.agents/notes/proposed/architecture/2026-12-05-save-dtos.md)).
6. **Unity YAML serialized field names** in prefabs and scenes. A rename needs `[FormerlySerializedAs("oldName")]`. Editor code and tests that read a serialized field by its path (`FindProperty`, `FindPropertyRelative`, `propertyPath`) see only the current name, which `[FormerlySerializedAs]` does not change: rename the path with the field, and prefer `nameof(Type.field)` where the field is visible (namecheck check 23).
7. **Unity asset bindings**: animation events name a method on the animated object (`StarLevelTransition.LoadLevel`, `CrossPromotionOverlay.DismissDialog`), animation curves name a component type, a field and a child path, and prefabs, scenes and assets find a MonoBehaviour or ScriptableObject class through its script file's GUID, so move a script together with its `.meta` and keep the class in that file. The name checker (`tools/check.py`) checks event receivers, script curves and script GUIDs in prefabs and scenes from their YAML; the EditMode tests in `Assets/Tests/NameGuards/` check Unity's own binding on prefab assets. Scenes are not opened in tests, because their Edit mode scripts leave state behind.

Rules that follow from this:

- If something can be written in code, do not use a string: use an interface, an enum or `nameof`.
- If something must stay data-driven, it must be covered by a check: in `tools/check.py` (the Roslyn name checker in `tools/namecheck/`) when the code and data can be read without Unity, or in an EditMode test, which the local Unity check runs on every PR that changes a file Unity reads, when only Unity can resolve it (`Assets/Tests/NameGuards/`). Such a test must not run game code: read assets through the AssetDatabase, do not open scenes, and leave the Editor as it found it.
- Any lookup that fails ("not found") must log an error, never skip silently.
- Changes that touch any of the seven lists above are made or approved by the main agent (Claude), and reviewed by a model from another provider.

## Behaviour must not change

Unless a task explicitly says it changes behaviour:

- Do not change the order or number of `UnityEngine.Random` calls. Blinking and facial expressions share the global random sequence with gameplay, so an extra or missing call shifts physics.
- Do not change the order of floating-point operations in physics code, or move logic between `Update` and `FixedUpdate`.
- Do not change physics settings, rigidbody settings, joint settings, or execution order.
- Do not "fix" code that looks wrong but defines current behaviour. Example: `DeviceInfo.ActiveDeviceFamily` always returned `Android`, so its branches for other platforms were dead and were folded as if it were `Android`, not activated (the property is gone now).
- Refactors must be provably behaviour-neutral. Run the physics replay tests (`Assets/Tests/PhysicsReplay/`, with their baselines and tools in `tools/physics-replay/`) for every refactor; every local Unity check runs the strict replay.

## Known non-issues: do not "fix" these

- `FindObjectsByType` without a `FindObjectsSortMode` argument is correct. The sort mode enum is obsolete from Unity 6.5.
- `Camera.main` is cached by Unity since 2020.2.
- `preserve="all"` in `Assets/link.xml` is intentional (reflection in `ObjectDeserializer`).
- `new WaitForSeconds`, `OverlapSphereNonAlloc`: not worth changing.

## Code style

- New code: modern C# that Unity's compiler accepts. One naming convention for all first-party code: `m_camelCase` for private and protected instance fields, `s_camelCase` for private static fields, `PascalCase` for types, constants and all other members, `camelCase` for locals and parameters. A MonoBehaviour or ScriptableObject has no public fields: use `[SerializeField] private` with a property. Plain data structs and DTOs may keep `PascalCase` public fields. No `this.` unless needed. Use `+=`/`-=` for events. The reasons and the plan for existing code are in `docs/plans/phase-h.md` (H3).
- Two-letter acronyms may be uppercase (such as `IOStream`); longer acronyms use normal casing (such as `HttpClient` and `Hud`).
- Indent with tabs, as most existing files do. Keep the file's existing encoding (most `.cs` files have a UTF-8 BOM) and line endings.
- Comments explain *why*, especially when code preserves an odd original behaviour. Match the comment style of the code written for this fork, such as `Assets/Scripts/Modding/`, `Assets/Scripts/ModLoader/` and `Assets/Scripts/Game/Presentation/DesktopGraphicsPipeline.cs`.
- Code, comments, commit messages and PR descriptions are in English. Player-facing text goes through localization and must exist in all 8 languages.
- Decompiled code: do not reformat or rename outside the task you were given. Repository-wide mechanical rewrites (formatting, reserialization) are done as separate tasks, one at a time, never in parallel with other work.
- Third-party code (e2dTerrain and MentalTools, in `Assets/Scripts/Assembly-CSharp/`) is not edited except to delete it or replace it with upstream source.
- A Unity object subscribing to `EventManager` names itself as the owner (`EventManager.Connect(this, handler)`), so the subscription ends with it; namecheck counts the ones that don't.
- A Unity message method (`OnDestroy`, `Awake`, …) that a base class also declares must override it or call `base.<name>()`; namecheck rejects one that silently hides the base.

## Unity

- **Sub-agents edit files only and do not open Unity**, unless the task says otherwise. Unity compiles and tests run in one integration worktree, or in CI. Before every push that changes C#, run `python3 -I tools/ci/compile-check.py`: in a few seconds it compiles every first-party assembly of your checkout, for the Editor and for a macOS IL2CPP player, the player again with each set of scripting defines a build script adds (such as the replay player's `RS_PLAYER_REPLAY`), with the compiler command lines of the compile-input snapshot of your history (normally origin/main's, kept by `~/rs-logs/snapshot-main.sh`), or those the integration Editor last used when there is none (it only reads them; the first line says which). First-party assembly references are read from your checkout's `.asmdef` files, but it cannot see changes to an `.asmdef`'s references to package or precompiled assemblies, its constraints, `Packages/` or `ProjectSettings/`, a new assembly until Unity has compiled it once, or iOS-only code. It must print `no errors`. The Unity check still runs on every PR.
- **Tests must not depend on the order they run in.** The tests of a Play Mode assembly share one Play session and run in the order of their full names; a test that starts the game leaves it running, so a Play Mode test that starts the game belongs in `RiseAndSwine.PlayModeSmokeTests`, and every other Play Mode assembly expects an empty world (namecheck check 29, `tools/namecheck/TestSessions.cs`).
- **A game-code type that calls `TestProfile.Use` must also call `TestProfile.Leave`**, which stops `GameProgress` autosave before it restores the profile path, and must not assign `TestProfilePath` itself. `Use` sends every save the game writes to the test profile, so such a type leaves the saving to the game and calls `Save` on nothing but `GameProgress` (namecheck check 26, `tools/namecheck/TestProfileChecks.cs`).
- **Never show a window on the maintainer's Mac.** They work on it while agents run. Start the Editor only with `-batchmode`, take screenshots with the offscreen Editor capture (`tools/screenshots/capture.py --editor`), and never launch a player build (the capture `.app` included) or anything else that opens a window or takes the focus. Work that needs a real player window, such as the player capture or timing that only happens when a frame is presented, runs on a macOS CI runner.
- Only one Editor may have a project folder open at a time. Every worktree has its own `Library` (more than 10 GB, over ten minutes for the first import), so do not open Unity in a new worktree without being asked.
- **Never open the main working directory with Unity 7.0.** Assets serialized by 7.0 cannot go back to 6.7. Unity 7.0 is only used in a separate, throwaway worktree, and nothing it writes is committed.
- **The integration Editor is driven by one process at a time.** Wrap any session on it (checking out a branch there, tests, Play mode, captures, putting it back on `origin/main`) in `python3 -I tools/ci/editor_lock.py -- <command>`: it waits for the lock, runs the command with it held and releases it when the command ends, even if it is killed. Waiters get the lock in the order they came; only the merge queue (`~/rs-logs/queue.sh`) waits with `RS_EDITOR_LOCK_PRIORITY=high`, ahead of everyone else, so never set it yourself. `python3 -I tools/ci/editor_lock.py --status` shows the holder and the waiters in turn. Right after taking it, before using the Editor, run `python3 -I tools/ci/editor_reset.py <integration worktree>`: whatever an earlier holder left running is stopped, or the Editor is replaced with a fresh one. `tools/ci/local-unity-check.sh` and `tools/screenshots/capture.py --editor` do both themselves. To stop a holder, signal its command, never `editor_lock.py` alone: killing the helper releases the lock while the command still runs. The merge queue's checks also use a second integration worktree, `<checkout parent>/rise-and-swine-int2`, with its own Editor and lock (`editor_lock.py --worktree <folder>`), for half of their tests; it belongs to the queue: do not open or drive it. Everything else uses `rise-and-swine-int`. Do not use the old `/tmp/rs-local-check.lock` directory by hand; the helper still keeps it for scripts that have not moved.
- Drive a running Editor with the `unity` CLI (`unity command ...`), always with `--project-path <full path of your own checkout>`. Never drive an Editor that has a different checkout open. Never run `unity command console clear`. See `.claude/skills/unity-cli/SKILL.md` and `.claude/skills/unity-pipeline/SKILL.md`.
- Every new file or folder under `Assets/` needs a `.meta` file with a new random GUID (`uuid.uuid4().hex`). Never copy a `.meta` file from another asset. When you delete an asset, delete its `.meta` too.
- Prefer letting Unity write scenes, prefabs and project settings. Hand-edit Unity YAML only for small, well-understood changes, and say so in your report.
- The project renders with URP (Universal Renderer, `Assets/Settings/Rendering/`, set up by `Assets/Editor/UrpMigration.cs`); Unity 7.0 removes the Built-in Render Pipeline. Do not add code or shaders that need Built-in (`CameraEvent`, `OnRenderImage`, surface shaders, fixed-function shader syntax, `LightMode` passes URP does not draw); the name checker run by `tools/check.py` (`tools/namecheck/RenderingChecks.cs`) and the EditMode test in `Assets/Tests/Rendering/` look for them. A camera that draws over another must be an Overlay camera in the other's stack, and a full-screen effect is a renderer feature. Check rendering changes with `tools/screenshots/` (see its README).

## Disk

The maintainer's Mac has a fixed disk budget for this project. Anything large you create outside your worktree must be traceable so it can be deleted.

- Record every download, tool install, build output, capture set, log or scratch directory over about 100 MB that lives outside your worktree as one row in `~/rs-logs/downloads.md`, with the date, what it is, its path, its size and when it can be deleted. Do this when you create it, not at the end.
- Put scratch files under a named directory (`/private/tmp/rs-<task>-...`, `~/rs-screenshots/<area>/...`), never loose in `/tmp` or the home directory.
- Delete what your task created as soon as it is no longer needed, at the latest when the PR merges: captures and E6 evidence, temporary worktrees, Editor logs, builds. Mark the ledger row as deleted.
- Do not install SDKs, emulators, simulators, container images or Unity Editors without being asked.

## Before every commit

Run:

```sh
python3 -I tools/check.py
```

It must print `All checks passed.` Fix every problem it reports; do not commit around it. When a task adds a new name-is-data convention or a new invariant, add a check for it in `tools/check.py`, or in an EditMode test when only Unity can check it (see the next paragraph).

Checks must understand the structure of what they check. Use the Roslyn tool in `tools/namecheck/` for C# rules, Unity's own APIs in an EditMode test for shaders and assets (the local PR check runs EditMode tests), and a comment- and string-aware tokenizer only where neither exists. Do not write line-by-line regular expressions over source code or shaders: they match comments and strings and miss constructs split across lines.

## Decision notes

Why the code is the way it is, and which roads were tried and rejected, lives in `.agents/notes/` (method: `.claude/skills/write-notes-like-deepseek/SKILL.md`; agents other than Claude read that file directly).

- Before changing a subsystem, read its notes: `rg --hidden --glob '!.agents/notes/archived/**' "<keyword>" .agents/notes/`. Do not re-propose something in `rejected/` without addressing its reasons.
- A non-trivial change (behaviour, architecture, cross-file contracts, process or tooling, testing strategy, on-disk/wire/config formats) carries a note in the same PR: update the note that already owns the decision, or add one under `{proposed,implemented,rejected}/{feature,bug-fix,simplification,architecture,process,testing}/yyyy-mm-dd-topic.md`. Mechanical edits need none.
- Note bodies are written in Simplified Chinese (the skill's convention); headers stay as the templates show. `tools/check.py` runs the skill's verifiers.

## Git and pull requests

- One task, one branch, one pull request. Never push to `main`.
- Branch names: `feat/...`, `fix/...`, `ci/...`, `chore/...`, `refactor/...`, `docs/...`.
- Commit messages: one plain English sentence in the imperative, no prefix, as in the existing history ("Fix the upside-down frame with RCAS"). Add a body when the why is not obvious.
- Mechanical commits (formatting, reserialization, API Updater, bulk renames by tool) are separate commits with nothing else in them, and their hashes are added to `.git-blame-ignore-revs` in a follow-up commit.
- High-risk changes are reviewed by a model from a different provider than the author.
- Unity compile, tests and a Play mode smoke test for every PR run on the maintainer's Mac in the integration worktree: `tools/ci/local-unity-check.sh <pr>` tests the PR merged onto `origin/main` (what merging would put on main) and posts the result on the PR head as the `local-unity-tests` commit status; a PR that conflicts with main fails until main is merged into it. When the PR changes no file Unity reads (notes, docs, workflows, most of `tools/`), the script posts success at once without running Unity. So it does when the PR's merge with `origin/main` has the same files as a tree a check already ran and passed, under the same check scripts, Editor, macOS and save baseline (a branch that passed and then merged an unchanged main). `tools/ci/local-unity-check.sh --shortcut-only <pr> ...` decides and posts only these two shortcuts, without the Editor's lock and without touching the worktree, and exits 10 with `needs Unity: <prs>` on its last line when some PR still needs Unity; the merge queue runs it before it waits for the lock, so such PRs never wait behind a Unity check.
- Several PRs can share one Unity run: `tools/ci/local-unity-check.sh 238 239 235` applies the same shortcuts to each PR (a lone member whose merge with main already passed, with nothing else that needs Unity, is not run again; two such members still run together), then merges the rest in the given order onto `origin/main` in the worktree and runs the checks once on the merge. Each included head gets `local-unity-tests` success. A PR that conflicts with `origin/main` by itself gets a failure status naming the files, at once, and is not re-run (merge main into it first); one that only conflicts with an earlier member, or that git cannot merge for another reason (the message says which), is reported with "run alone" and gets no status. Apart from those conflicts, a failed batch posts nothing and exits 2 (3 when nothing merged), with the PRs to re-run alone on its last line. When the Editor exits during the check (a crash), that is no PR's result: nothing more is posted and it exits 4, to be run again. The worktree is left clean and detached at `origin/main`, except that Disable Unity Audio is turned on in its `ProjectSettings/AudioManager.asset` (the script sets it after the merges and on exit; never commit it).
- Checks run only where they can catch something. `tools/ci/affected.py` decides it from the changed files: the GitHub `Repository checks` of a PR skip the tool self-tests and actionlint that its files cannot affect, and every push to `main` runs all of them. When `git diff --name-only origin/main... | python3 -I tools/ci/affected.py any` prints `no` (for example a PR of notes and docs), the GitHub run repeats exactly the local `tools/check.py`: merge after the local run without waiting for GitHub. Otherwise wait for the checks it selects.

## Reporting back (sub-agents)

End every task with a structured report:

1. **Files changed**: paths, one line each on what changed.
2. **Checks and tests run**: exact commands and their results (`tools/check.py`, Unity compile, tests). Say clearly what you could not run.
3. **Risks and uncertainties**: anything that might change behaviour, touch the "names are data" lists, or that you were unsure about. Write "none" only if there are none.
4. The branch name, the head commit, and the PR URL if you opened one.
