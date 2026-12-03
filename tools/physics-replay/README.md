# Physics replay tests

Both layers are Edit Mode tests that enter Play mode themselves, run the replay in that session and leave Play mode again. Strict replay aligns the native clock from the start of a Play session, so it cannot share a session with Play Mode tests that ran before it. Run them in a batch-mode Editor. The tests use `AudioOutput.SilentMode`, which keeps `AudioSource` playback state (`isPlaying`, `time`, the active-sound lists and volumes) without calling `Play`, so the replay sees the same noise. `PhysicsReplay.Begin` turns it on unless `RS_REAL_AUDIO=1`; `PlayModeSmokeTestSupport` does the same for the smoke test. The tests still set `EditorUtility.audioMasterMute` as belt-and-braces. When you launch a resident Editor, set `unity command script eval 'AudioOutput.SilentMode = true; UnityEditor.EditorUtility.audioMasterMute = true; return "ok";' --project-path "$PWD"`.

Silent mode alone does not remove the Editor's `audio-out` assertion from `pmset`: Unity opens the audio device at Editor start-up even when nothing calls `Play`, and disabling `AudioListener`, `-noaudio` or `AudioSettings` does not close it. For a checked `pmset -g assertions` run, enable **Project Settings > Audio > Disable Unity Audio** (`m_DisableAudio: 1` in `ProjectSettings/AudioManager.asset`) before starting the Editor; the `AudioOutput` clock restores the state that setting changes. Keep `m_DisableAudio: 0` in the shipped project. `RS_REAL_AUDIO=1` runs the replay with real playback for the "silent off" check.

Unity must have the project’s startup bundles in `Assets/StreamingAssets/AssetBundles`. The release bundle staging step creates them. On macOS, run this once against the batch-mode Editor for the checkout:

```sh
unity command script eval 'return ReleaseBuildSteps.StageAssetBundles(UnityEditor.BuildTarget.StandaloneOSX, System.IO.Path.GetFullPath("Library/MacReleaseBundles"));' --project-path "$PWD" --timeout 1800
```

With the resident Editor closed, compare the checked-in strict baseline. It covers the whole campaign: 277 levels and 607 available blueprints, including the cave, sandbox and race loaders. It takes about 2.5 minutes. Editor launch flags such as `-job-worker-count` do not change the result:

```sh
unity test "$PWD" --mode EditMode --filter PhysicsReplayTests.Strict --timeout 1800
```

In a resident Editor, run `unity command test run --mode editor --filter PhysicsReplayTests.Strict --async-tests true --project-path "$PWD"` and poll `unity command test status`. Each replay test enters Play mode afresh, so earlier Play sessions, recompiles, package resolves and other tests in the same run do not matter.

The statistical layer is `[Explicit]`. A full comparison takes about 3.7 hours. A comparison may select any subset of the baseline's levels. For example:

```sh
PHYSICS_REPLAY_FILTER='episode_2/scenario_60_loader|episode_3/level_0[24]_loader' \
  unity test "$PWD" --mode EditMode --filter PhysicsReplayTests.Statistical --timeout 1200
```

In a resident Editor, pass `--include-explicit true --timeout 43200` to `unity command test run`.

`PHYSICS_REPLAY_FILTER` is a case-insensitive regular expression over paths such as `episode_3/level_02_loader.prefab`. A comparison defaults to the baseline's level selection. Recording without a filter covers all 277 loaders. `PHYSICS_REPLAY_SEEDS` defaults to 50 and applies to the statistical layer. `PHYSICS_REPLAY_STEPS` defaults to 120 for strict replay and 1,000 for statistical replay, about 2.4 s and 20 s of game time respectively. It must match the baseline when comparing results.

Set `PHYSICS_REPLAY_RECORD=1` to record results in `Library/PhysicsReplay`. Pass `--output` to save the NUnit XML alongside the JSON. Review and copy each accepted JSON into `baselines/`. Reports are keyed by Unity runtime platform and process architecture, such as `osxeditor-arm64`. Strict comparisons also require the same Unity version. On Linux, strict reports are also keyed by CPU: `SystemInfo.processorType` in lower case, with `(R)` and `(TM)` dropped and every other run of spaces and punctuation turned into one hyphen, such as `linuxeditor-x64.intel-xeon-6975p-c.strict.json`. GitHub's Linux runners come with different CPUs, and the strict hashes depend on the CPU: 202 of the 607 hashes from an AMD EPYC 7763 differ from the Intel Xeon 6975P-C baseline, with the same step counts and results, while two AMD runs 38 commits apart gave identical reports. The Linux baselines come from the Linux Unity workflow, which compares against the baseline for its runner's CPU on every run and uploads its own report as the `physics-replay-linuxeditor-x64` artifact for re-recording.

When the runner's CPU has no baseline of its own, the strict test only records its report. The Linux workflow then compares that report with every Linux strict baseline using `match_baseline.py`, which applies the strict replay's rules: the same Unity version, timing and blueprints, and the same hash, steps and result for every entry. Durations and start ticks are not compared. So far the results group by CPU vendor: reports from an AMD EPYC 9V45 and an EPYC 9V74 match the EPYC 7763 baseline on all 698 entries. When the report matches a baseline, the step passes and names that baseline in an annotation and the job summary. When it matches none, the step fails, lists the differences from each baseline and uploads the report again as the `physics-replay-candidate-<cpu>` artifact. To add that CPU, take the candidate reports of two runs on it, at different commits if possible, check that they are identical apart from `seconds`, and check one in under its own file name. Do not treat a changed hash on a CPU that already has a baseline this way: it is a regression until shown otherwise. The matcher's unit tests (`test_match_baseline.py`) run in `tools/check.py`. To compare a report by hand, run `python3 -I tools/physics-replay/match_baseline.py <report.json>`.

For a full campaign diagnostic recording:

```sh
PHYSICS_REPLAY_RECORD=1 unity test "$PWD" --mode EditMode --filter PhysicsReplayTests.Strict --timeout 1800
```

For a filtered strict run, set `PHYSICS_REPLAY_BASELINE` to the path of a baseline recorded with that level selection. Strict runs reproduce the original scene sequence and launch times for their selected levels.

## Replay contract

The Edit Mode test opens an empty scene, enters Play mode and calls `PhysicsReplay.Begin` in the Editor-only harness in `Assembly-CSharp` through reflection. This keeps the level, goal and contraption code in their existing predefined assembly. `Begin` starts the replay as a coroutine on a host object, so each `yield return null` is one player-loop frame, as in a Play Mode test. The test polls until the replay finishes, leaves Play mode, and reports any failure. Entering and leaving Play mode reload the scripting domain, so the result crosses the reloads in `SessionState`. The harness reads episode assets from the Asset Database and then uses the normal binary level reader. Game saves and contraptions use a fixture profile under `Library/PhysicsReplay`. The fixture turns off live pointer and account input, daily challenges, and the post-goal rewards screen. Missing cosmetic pig sounds use another sound from the same expression on the replay instance.

Each attempt instantiates fresh level objects, loads the blueprint via the game’s reader, and drives the normal build and running states. The inventory covers the one-star asset and every nonempty three-star entry apart from the appended copy of the one-star asset. Missing blueprint slots are recorded explicitly. On the first frame after launch, the fixture activates engines and rockets and taps the boxing gloves. The shipped blueprints contain part layouts. Solutions that need steering, staged activations or manual construction changes can time out with this input schedule.

Unity runs the regular `Update`, `FixedUpdate`, `LateUpdate` and coroutine phases. A captured frame advances the scaled clock by exactly the project’s fixed timestep, `2822399` ticks at 141,120,000 ticks per second, including for `Time.time` and `WaitForSeconds`. The harness sets the rational capture interval itself. Converting the float `Time.fixedDeltaTime` would give one tick less, and then every 2,822,399th frame would have no fixed update. A loop hook simulates the attempt's physics scene at the usual 3D simulation phase in Script mode. The test requires one simulation step per frame while the game is not paused.

Each attempt's scene has its own PhysX scene (`LocalPhysicsMode.Physics3D`). It is created empty with the project's physics settings and destroyed when the scene unloads. Game code makes its raycasts, sphere casts and overlaps through `GamePhysics`. In the game that is exactly the `Physics` call. During an attempt it queries the attempt's scene with the same defaults. `OverlapSphere` and `CheckSphere` call the same internal functions the `Physics` versions use. `tools/namecheck` rejects direct `Physics` queries in game code. Before every step the harness fails if a rigidbody is outside the attempt's scene, or if the default physics scene contains a collider. Such an object would no longer touch the level, unlike in the game. Strict runs align the native clock before loading and hold it during asynchronous scene unload. Each strict report includes the native start times. Unscaled clocks remain live for presentation logic.

Strict replay uses seed 20261129. Each step hashes every active rigidbody's name and the exact 32-bit float representations of position, rotation, linear velocity and angular velocity with 64-bit FNV-1a. It sorts the body digests for that step before adding them to the trajectory hash, so equivalent snapshots produce the same result regardless of Unity's enumeration order. The camera's kinematic audio-zone trigger is excluded. The test compares the hash, simulated step count and completion result. Strict reference hashes are generated with the isolated gameplay stream in place.

Statistical replay uses consecutive seeds starting at 20261129. A pass means the game’s goal code set `LevelManager.HasCompleted` within the step budget. The goal code checks for the pig and, where required, the egg or pumpkin. The test compares per-blueprint pass rates using a five-percentage-point allowance plus 1.96 pooled standard errors. The tolerance is a regression threshold for this fixture and seed set. The checked-in baseline covers all 277 levels and 607 blueprints with 50 seeds each: 30,350 attempts, recorded in 3.7 hours with the per-attempt physics scenes. The 19 levels with two or more dynamic templates (birds and slingshots) were recorded again after the template order was fixed (see "Template order" below). 7,771 attempts reached the goal. 429 blueprints never passed, 137 always passed, and only 41 had mixed results. The seeds change only the draws of `Contraption.GameplayRandom` (balloons, boxing gloves and the like). A blueprint without such parts runs the same trajectory 50 times, so its rate is 0 or 100 %. Compared with the earlier four-blueprint sample, which was recorded in the shared default physics scene before gameplay RNG isolation, `episode_3/level_04/one-star` went from 0/50 to 50/50. A single trajectory flipped there, the kind of change measured under "What it means for the shipped game" below. The Editor tests run on the Editor’s scripting backend.

## Fixture coverage: real launch, clock and per-attempt state

The strict and statistical fixture now follows the audit's coverage fixes:

- **Launch goes through the real Play path.** The fixture sends `UIEvent.Play` after building the contraption, the same event the Play button sends. Scene `Fan`s start, dynamic `OneTimeCollectable` boxes drop `isKinematic`, and `RigidbodyFreezer` finds the pig, exactly as in a player. The old code set `Running` directly and skipped those subscribers.
- **A stand-in real-time clock.** During an attempt `ReplayFixture.RealTime` starts at 1000 and advances one fixed step per frame. `AudioManager.CheckRepeatLimit`, `GameTime`'s real deltas and the silent audio clock read it instead of the wall clock, so a slow frame or a host pause cannot change which repeated sounds play.
- **Per-attempt audio state.** Before each attempt the fixture stops and destroys the leftover 2D, 3D and looping sources and clears the sound-repeat table, the combined-loop cache and the cleanup counter.
- **Per-attempt save state.** Each attempt gets its own `<fixture>/attempt` save folder; the fixture deletes it, recreates it and reloads `GameProgress` before the level loads. In-level collection and statue writes no longer carry into the next attempt.

These changes intentionally change hashes. The macOS strict baseline changed in 128 of 698 rows because the launch frame now sends `Play` in the input phase; the number of completed attempts stayed 2. The macOS statistical baseline was recorded again with 50 seeds: 30,350 attempts, 38 blueprints changed their pass rate, and total completed attempts went from 7,773 to 7,814. The largest changes are `episode_2/course_04/one-star` (9/50 to 48/50) and `episode_6/episode_6_level_30/one-star` (45/50 to 6/50). Every Linux per-CPU strict baseline is tied to the old fixture and must be re-recorded by the Linux Unity workflow. Every Linux per-CPU strict baseline is tied to the old fixture and must be re-recorded by the Linux Unity workflow; do not compare the new fixture against the checked-in Linux reports.

**Known gap: end-of-frame light rebuild (audit item 2).** `LightManager.UpdateLights(true)` waits for `WaitForEndOfFrame` and then rebuilds the light meshes, which creates sphere triggers and sometimes kinematic rigidbodies. A batch-mode Editor does not run `WaitForEndOfFrame`, so the fixture never exercises that rebuild. Calling `UpdateLights(false)` earlier would create the same colliders at a different point of the frame and could change the next physics step, so no substitute is installed; the gap stays documented.

## Determinism: what the replay depends on

These findings come from the Unity 6000.7.0b11 arm64 Editor on macOS, in November 2026.

**PhysX scene history.** In the original harness, every attempt ran in Unity's default physics scene, which lives for the whole Play session. PhysX results depend on every actor that scene has held before, not only on the actors present. Before the first attempt, the following changes each changed between 60 and 83 of the 362 episode 1–3 hashes:

- creating and destroying one rigidbody with a box collider, or 5, 37 or 100 of them;
- 200 boxes simulated for 30 steps and then destroyed;
- a single extra empty `Physics.Simulate`.

Thirty-seven bodies reproduced `episode_1/level_17/three-star-3 → d11f831a078716f5`. That is the hash a long-running integration Editor produced. The extra empty step reproduced `episode_1/level_14/three-star-3 → f62fad2997f79072`. That is the hash produced by PR #41, which only removes UI prefabs: SingletonSpawner's shop and pop-up prefabs add box colliders to the default scene during bootstrap and deactivate them again. Nothing done in Edit mode, or in an earlier Play session, carried over into a new Play session.

With a new PhysX scene per attempt, the same changes gave identical hashes for the whole 120-step campaign. Changing the broadphase type, friction type or enhanced determinism in `DynamicsManager.asset` during Play mode, and changing it back, did not reset the default scene. Enhanced determinism is not needed for the replay, and turning it on would make the replay solve differently from the game, which ships with it off.

**Job worker threads are not a factor.** In fresh default Editors, the strict hashes were the same with `JobsUtility.JobWorkerCount` set to 0 and left at 14. They were also the same in `unity test` processes started with no flag, `-job-worker-count 0` and `-job-worker-count 2`. `-job-worker-count 0` only makes the physics module report `Threading Mode: Single-Threaded` at start-up. The harness no longer changes the worker count.

**No coupling to time or rendering in the strict window.** The strict hashes did not change in these cases:

- sleeping 3–4 ms every frame, which makes the run four times slower in wall-clock time;
- rendering every frame instead of every 1,000th;
- an extra global `UnityEngine.Random` draw during an attempt;
- `reuseCollisionCallbacks` off;
- `Physics.simulationMode` left at Script before the test.

`AudioManager.CheckRepeatLimit` does make a global random draw depend on wall-clock time: a repeated sound within 0.15 real seconds is skipped along with its random clip choice. Contraption physics draws come from `Contraption.GameplayRandom`, so this did not reach any hash. No game script reads `Renderer.isVisible` or sets a culling mode. `GameObjectEvents` forwards `OnBecameVisible` to its listeners but none of them touch physics. All 354 serialized `Animation` components use culling type 0 and all 5 `Animator`s use culling mode 0, so they always animate whether or not a camera sees them.

**Template order.** `Object.FindObjectsByType` without a sort mode returns objects in an order that depends on how many objects the process has created before. Eight new objects came back in three different orders after 0, 37 and 74 throwaway GameObjects. `LevelManager` clones the level's `DynamicObject` templates (birds and slingshots) one at a time, so this order is their PhysX insertion order. It used to clone them in query order. It now sorts them into the original game's order, reverse `LevelLoader` record order (`DynamicObject.SortInCloneOrder`). The retail Android player cloned in that order on every sampled load, and the sorted order matches its trace on all four sampled levels. [Retail trace](../../docs/research/retail-trace.md) · [Decision note](../../.agents/notes/implemented/bug-fix/2026-11-30-deterministic-dynamic-object-order.md)

Every attempt requires its level's templates to come from the loader in that order. 19 levels have two or more templates. No strict hash (120 steps) depends on the order: the strict baseline was identical before and after the change. Over 1,000 steps with seed 20261129, 12 of the 607 attempts differed from the old order's results in the same Editor session, all in those levels. `episode_6/episode_6_level_34/three-star` went from pass to fail, `episode_6_level_35/three-star-2` from fail to pass, and two `episode_6_level_33` blueprints finished at different steps. With the old order, 37 throwaway GameObjects before each attempt changed four of these attempts. With the new order, 37 or 74 throwaway GameObjects changed none of them. The statistical rates of the 19 levels stayed within tolerance. Five blueprints changed: `episode_6_level_34/three-star` 11 → 19 of 50, `episode_6_level_35/three-star-2` 16 → 12, `episode_6_level_33/three-star` 24 → 25, `episode_4/track_07/one-star` 0 → 3 and `scenario_39/one-star` 0 → 1.

One attempt still varies between runs: `episode_4/scenario_56/one-star` gave two different 1,000-step hashes in separate runs of the same code, with the same template order and no throwaway objects. Review found one concrete source. `AudioManager.CheckRepeatLimit` suppresses a repeated sound within 0.15 real seconds, which decides whether a second wood-collision 3D sound with a `NoiseLevel` is created. Sleeping birds add up the noise of the sounds that are playing (`Bird.Sleeping`, `Bird.GetNoiseAtPosition`), so wall-clock timing can wake a bird and change the physics. The original game behaves the same way, and so does a player's session. The replay cannot isolate it yet, and the first divergent step has not been located.

**What it means for the shipped game.** A player runs the whole session in one default physics scene, so a level's physics depends on everything the session created before it: menus, earlier levels and UI prefabs. The same is true of the original game. To measure this, the old harness mode ran the 607 campaign blueprints for 1,000 steps with seed 20261129, with and without 37 bodies created and destroyed first:

- 576 trajectories differed;
- the goal result flipped for 43 blueprints, in both directions;
- completion time changed for 96 of the blueprints that passed both times (median 5.5 steps, maximum 302);
- total passes were 144 and 153 of 607.

The new per-attempt scenes gave 152. These are the game's normal chaotic sensitivity, not a regression. Feel should therefore be judged with distributions: the statistical layer's pass rates and completion times over many seeds. Bit-identical trajectories only make sense for the fixed replay sequence.

**Headless players.** Nothing found here depends on rendering. A `-batchmode -nographics` player should reproduce the Editor's hashes if it runs the same sequence. Any difference there needs investigating.

## What caused the first strict mismatch

In the original 1,000-step campaign runs, `episode_2/scenario_70` diverged at step 1. A diagnostic rerun of the same first 60 levels reproduced it between `unity test` and a resident batch Editor. Both traces started the attempt at the same Unity clock tick and used the same fixed timestep and seed. One trace contained a `WoodenCrate(Clone)` rigidbody at `(-27.49021, 9.72896, 0)`. The other had no crate. Contraption velocities already differed in that step, even when comparing only the shared bodies. This matches PhysX's documented sensitivity to an added actor. [PhysX determinism](https://nvidia-omniverse.github.io/PhysX/physx/5.7.0/docs/Simulation.html#enhanced-determinism)

`DailyChallenge.OnLevelLoaded` spawns the crate after its reward and time services initialize. `TimeManager` uses unscaled elapsed time for readiness and the daily schedule uses the wall clock. As a result, fixed stepping alone could not reproduce the same crate placement. The campaign fixture now skips daily challenge initialization. The shipped level geometry, contacts and goal remain part of the replay. An earlier 120-step comparison also diverged with timed crates enabled, despite identical launch times, so the fix is independent of the shorter strict window.

After disabling the crates, a second mismatch first appeared in `episode_4/scenario_41`. Two fresh Editor runs logged all 360 sampled steps of that level. In 240 steps, their raw body lists differed in the order of two same-named `Bird_Red(Clone)` bodies. The body states matched in every step after sorting the lists. The digest now canonicalizes each step's body order while retaining exact float values and duplicate body entries.

Later levels still showed numeric divergence. For example, in `episode_6/episode_6_level_7` two attempts had different staircase velocities after the first simulation step, and an extra empty-world simulation step changed that level's three-star hash even though the recorded pre-step body states and game clock matched. Neither worker threads nor flushing the default physics scene between attempts removed it. The cause was the default PhysX scene's history (see above). Since each attempt runs in a new PhysX scene, the strict baseline gates the full campaign: 277 levels and 607 available blueprints, with 91 missing blueprint slots.

## Operation guides: the SimHost and `rs_sim.py`

A guide is a Python program that plays a level the way a person can: press a run-bar gadget, tap a part, look at the result and decide the next move. The game runs as a lockstep simulation host (player code, `Assets/Scripts/Assembly-CSharp/Replay/SimHost.cs`); `tools/physics-replay/sim/rs_sim.py` (standard library only) drives it over localhost TCP, one JSON object per line. The host runs a frame only when the controller asks for it, so the controller can read state, take a screenshot or think for as long as it likes while no game clock moves.

- **One fresh attempt per Play session.** Game code computes elapsed time in float (`Time.time - start` in Bellows, rockets and other parts), so an attempt repeats bit for bit only when it launches at the same clock tick. The host holds `Time.timeScale = 0` outside attempts and a fresh load launches at the strict replay's tick (64 frames). A second fresh load in the same session answers `restart`; the test starts a new Play session and the controller reconnects. `fresh: false` loads at the current clock: a valid game run for quick exploration, but not repeatable. Rewind is a fresh load plus the actions that had been applied.
- **Stand-in real-time clock.** During an attempt `ReplayFixture.RealTime` advances one fixed step per frame and replaces `Time.realtimeSinceStartup` for the sound repeat limit, `GameTime`'s real deltas and the silent audio clock. Without it a controller's pause would change which repeated sounds play, and the noise that wakes sleeping birds would move. Strict replay leaves the hook null, so nothing changes there.
- **Real launch and fresh state.** A new attempt sends `UIEvent.Play` from `GuiManager.Update`, the input phase where a player's Play reaches the game, so `IngameCamera.Update` follows from that same frame and scene fans, dynamic collectables and `RigidbodyFreezer` subscribe as in real play. Each attempt gets its own save folder and resets the audio lists and the sound-repeat table, so collection writes and audio sources from an earlier attempt cannot reach the next one.
- **Actions are what a player can do.** `gadget(type, direction)` activates the one shown run-bar button and sends `UserInputEvent`; `touch(part, point)` runs the same `GuiManager` UI raycast a real tap does, then the game's own `Contraption.PartUnderTouch` hit test and the camera's on-screen check, then calls `ProcessTouch`. A tap a widget would take is rejected. At most four touches are applied per frame; the rest wait. A rejected action (no button is shown, a widget takes the tap, or the tap would reach another part) ends the attempt as `rejected`. Actions are validated when queued; an exception while applying one is recorded as `ActionRejected`. Real mouse, touch, scroll and key input is ignored during an attempt.
- **Everything is visible.** `state` returns typed records for the frame, parts, level bodies, goals/collectables/triggers and challenges. `describe` dumps every collider shape, rigidbody, joint, game-component field and the blueprint as JSONL. `get(id, path)` reads a field of a game type or a public property of an engine type. `screenshot` renders the game's own cameras in `follow`, `level` or `rect` mode. Every concrete `EventManager` event is recorded, plus observer events for part enable/detach, joint breaks, collection and goal entry.
- **Pause, breakpoints and sessions.** Pausing is the lockstep default: no frame runs until the controller asks. A guide may call `sim.breakpoint("label")`, `sim.break_at(frame)` or `sim.break_on("BirdWakeUpEvent")`; in an interactive session they stop the script, and `session ... state|step|act|eval|screenshot|continue|rewind` drives it. Breakpoints are no-ops in acceptance runs, so they can stay in a committed guide.
- **Guides in the repository.** `tools/physics-replay/guides/<episode>/<level>/<name>.py`. The header (`BLUEPRINT`, `TARGET`, `MIN_PASS`, `MAX_FRAMES`) is validated by `guide_header.py` from `tools/check.py` without executing the guide. Acceptance runs 10 held-out seeds that no guide was authored with; `MIN_PASS` defaults to 2 of 10.

Commands, from the worktree. Start the host first and leave `unity command test status` alone until the run ends: a status request that arrives during a Play-mode domain reload makes the pipeline server log an error, and the test framework fails the session.

```sh
unity command test run --mode editor --filter PhysicsReplayTests.Host --include-explicit true --async-tests true --timeout 43200 --project-path "$PWD"
python3 -I -B tools/physics-replay/sim/rs_sim.py guides --report Library/PhysicsReplay/guides.json
python3 -I -B tools/physics-replay/sim/rs_sim.py selftest --pause 2
python3 -I -B tools/physics-replay/sim/rs_sim.py describe episode_1/level_05 one-star /tmp/l05.jsonl --screenshot /tmp/l05.png
python3 -I -B tools/physics-replay/sim/rs_sim.py session start episode_1/level_05 one-star --seed 3
python3 -I -B tools/physics-replay/sim/rs_sim.py step 60
python3 -I -B tools/physics-replay/sim/rs_sim.py screenshot /tmp/frame.png
python3 -I -B tools/physics-replay/sim/rs_sim.py session stop
```

`PhysicsReplayTests.SimHostInvariance` runs the selftest in every EditMode suite: a bellows guide with 11 pauses of 2 s, breakpoints, `describe` calls and screenshots at frames 1, 40 and 200, plus rewinds; and `episode_4/scenario_56` `one-star` with the engine pressed at frame 1, which wakes its four birds at frames 117–122, with pauses at several frames and on every wake-up. Both must reproduce their plain run's per-frame hash exactly. `PhysicsReplayTests.Guides` is `[Explicit]` and runs every guide on its held-out seeds. Measured on the maintainer's Mac (Unity 6000.7.0b11, arm64): an attempt costs about 1 s in one Play session and about 4–6 s with a fresh Play session when the machine is idle (7–20 s while several Editors run); the selftest takes about 2.6 minutes; the eight guides took about 16 minutes under that load, and every guide passed 10 of 10 held-out seeds.

Limits: the host currently starts from the Editor test. The `Replay/` code uses only player APIs (no `UnityEditor`), but a headless player still needs an entry point and a silent audio clock (`AudioOutput.SilentMode` is Editor-only), and the Linux software-rendering path for screenshots is untested. `describe` is large; use `kinds`, `ids` and `fields` to slice it. Do not recompile while a host Play session runs: a script recompile during Play mode fails the session. Unity also watches the whole project folder, so the controller disables Python bytecode (`-B` and `sys.dont_write_bytecode`); a handful of new `.pyc` files under `tools/` is enough to make the Editor force a recompile mid-run.

## Linux offline sandbox

`package linux-simhost` in `.github/scripts/unity-linux.sh` turns the normal Linux IL2CPP player into a `tar.zst` for the offline sandbox. The player contains `SimHostBootstrap`; launching it with `-rs-sim-port` starts the lockstep host, while a normal launch is unchanged. `tools/physics-replay/sandbox/player.py` starts it under Xvfb with the system Mesa and holds one of four shared slots in `/mnt/data/rs-sim-slots`; `slots.py` is the lock. `sandbox/README.md` describes the package, and `sandbox/PRO_TASK.md` is the prompt for the sandbox author. The Pro task requires every finished guide and acceptance report to go to Google Drive immediately (large files split into numbered parts), and it must read the Drive progress first and resume.
