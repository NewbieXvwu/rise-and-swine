# Physics replay tests

Run each layer in a fresh batch-mode PlayMode session. Unity must have the project’s startup bundles in `Assets/StreamingAssets/AssetBundles`. The release bundle staging step creates them. On macOS, run this once against the batch-mode Editor for the checkout:

```sh
unity command script eval 'return ReleaseBuildSteps.StageAssetBundles(UnityEditor.BuildTarget.StandaloneOSX, System.IO.Path.GetFullPath("Library/MacReleaseBundles"));' --project-path "$PWD" --timeout 1800
```

With the resident Editor closed, compare the checked-in strict baseline. It covers 142 levels and 314 available blueprints from episodes 1–3, including their cave and sandbox loaders:

```sh
unity test "$PWD" --mode PlayMode --filter PhysicsReplayTests.Strict --timeout 1800 -- -job-worker-count 0
```

The checked-in statistical baseline covers four blueprints in three levels. To compare that set:

```sh
PHYSICS_REPLAY_FILTER='episode_2/scenario_60_loader|episode_3/level_0[24]_loader' \
  unity test "$PWD" --mode PlayMode --filter PhysicsReplayTests.Statistical --timeout 1200
```

`PHYSICS_REPLAY_FILTER` is a case-insensitive regular expression over paths such as `episode_3/level_02_loader.prefab`. A comparison defaults to the baseline's level selection. Recording without a filter covers all 277 loaders. `PHYSICS_REPLAY_SEEDS` defaults to 50 and applies to the statistical layer. `PHYSICS_REPLAY_STEPS` defaults to 120 for strict replay and 1,000 for statistical replay, about 2.4 s and 20 s of game time respectively. It must match the baseline when comparing results.

Set `PHYSICS_REPLAY_RECORD=1` to record results in `Library/PhysicsReplay`. Pass `--output` to save the NUnit XML alongside the JSON. Review and copy each accepted JSON into `baselines/`. Reports are keyed by Unity runtime platform and process architecture, such as `osxeditor-arm64` or `linuxeditor-x64`. Strict comparisons also require the same Unity version.

For a full campaign diagnostic recording:

```sh
PHYSICS_REPLAY_RECORD=1 unity test "$PWD" --mode PlayMode --filter PhysicsReplayTests.Strict --timeout 1800 -- -job-worker-count 0
```

For a filtered strict run, set `PHYSICS_REPLAY_BASELINE` to the path of a baseline recorded with that level selection. Strict runs reproduce the original scene sequence and launch times for their selected levels.

## Replay contract

The test assembly calls the Editor-only harness in `Assembly-CSharp` through one reflection entry point. This keeps the level, goal and contraption code in their existing predefined assembly. The harness reads episode assets from the Asset Database and then uses the normal binary level reader. Game saves and contraptions use a fixture profile under `Library/PhysicsReplay`. The fixture turns off live pointer and account input, daily challenges, and the post-goal rewards screen. Missing cosmetic pig sounds use another sound from the same expression on the replay instance.

Each attempt instantiates fresh level objects, loads the blueprint via the game’s reader, and drives the normal build and running states. The inventory covers the one-star asset and every nonempty three-star entry apart from the appended copy of the one-star asset. Missing blueprint slots are recorded explicitly. On the first frame after launch, the fixture activates engines and rockets and taps the boxing gloves. The shipped blueprints contain part layouts. Solutions that need steering, staged activations or manual construction changes can time out with this input schedule.

Unity runs the regular `Update`, `FixedUpdate`, `LateUpdate` and coroutine phases. A captured frame advances the scaled clock by the project’s fixed timestep, including for `Time.time` and `WaitForSeconds`. A loop hook calls `Physics.Simulate` at the usual 3D simulation phase in Script mode. The test requires one simulation step per frame. Strict runs align the native clock before loading and hold it during asynchronous scene unload. Each strict report includes the native start times. Unscaled clocks remain live for presentation logic.

Strict replay uses seed 20261129. Each step hashes every active rigidbody's name and the exact 32-bit float representations of position, rotation, linear velocity and angular velocity with 64-bit FNV-1a. It sorts the body digests for that step before adding them to the trajectory hash, so equivalent snapshots produce the same result regardless of Unity's enumeration order. The camera's kinematic audio-zone trigger is excluded. The test compares the hash, simulated step count and completion result. Strict reference hashes are generated with the isolated gameplay stream in place.

Statistical replay uses consecutive seeds starting at 20261129. A pass means the game’s goal code set `LevelManager.HasCompleted` within the step budget. The goal code checks for the pig and, where required, the egg or pumpkin. The test compares per-blueprint pass rates using a five-percentage-point allowance plus 1.96 pooled standard errors. The initial sample predates gameplay RNG isolation. The tolerance is a regression threshold for this fixture and seed set. The Editor tests run on the Editor’s scripting backend.

## What caused the first strict mismatch

In the original 1,000-step campaign runs, `episode_2/scenario_70` diverged at step 1. A diagnostic rerun of the same first 60 levels reproduced it between `unity test` and a resident batch Editor. Both traces started the attempt at the same Unity clock tick and used the same fixed timestep and seed. One trace contained a `WoodenCrate(Clone)` rigidbody at `(-27.49021, 9.72896, 0)`. The other had no crate. Contraption velocities already differed in that step, even when comparing only the shared bodies. This matches PhysX's documented sensitivity to an added actor. [PhysX determinism](https://nvidia-omniverse.github.io/PhysX/physx/5.7.0/docs/Simulation.html#enhanced-determinism)

`DailyChallenge.OnLevelLoaded` spawns the crate after its reward and time services initialize. `TimeManager` uses unscaled elapsed time for readiness and the daily schedule uses the wall clock. As a result, fixed stepping alone could not reproduce the same crate placement. The campaign fixture now skips daily challenge initialization. The shipped level geometry, contacts and goal remain part of the replay. An earlier 120-step comparison also diverged with timed crates enabled, despite identical launch times, so the fix is independent of the shorter strict window.

After disabling the crates, a second mismatch first appeared in `episode_4/scenario_41`. Two fresh Editor runs logged all 360 sampled steps of that level. In 240 steps, their raw body lists differed in the order of two same-named `Bird_Red(Clone)` bodies. The body states matched in every step after sorting the lists. The digest now canonicalizes each step's body order while retaining exact float values and duplicate body entries.

Later levels still show numeric divergence. For example, in `episode_6/episode_6_level_7` two attempts had different staircase velocities after the first simulation step. In a separate experiment an extra empty-world simulation step changed that level's three-star hash even though the recorded pre-step body states and game clock matched. At `episode_4/scenario_42` divergence started at step nine with the same rigidbody count, clock and timestep in both traces. Independent chapter sessions, a single Unity worker thread, running Unity jobs on the main thread, and flushing the default physics scene between attempts all left failures somewhere in the campaign. The exact cause of the remaining differences is unresolved. The strict baseline gates the verified episode subset. Full recording still exercises 277 levels and 607 available blueprints and reports 91 missing blueprint slots.
