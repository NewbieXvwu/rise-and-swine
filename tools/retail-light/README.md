# Retail light-pool probe

This directory reproduces the retail Bad Piggies HD 2.3.6 sample of the
dark-level light pool in [`docs/research/retail-light-order.md`](../../docs/research/retail-light-order.md).
It is built like the save probe in [`tools/retail-save/`](../retail-save/README.md):
the same package, the same temporary private repository, the same emulator
and network isolation. Only the probe, its hooks and the driver differ.

## What the probe records

`RetailLightPatcher.cs` copies the compiled `RetailLightProbe` type into the
retail `Assembly-CSharp.dll` (Mono.Cecil) and adds these calls:

| Retail method | Where | What the probe does |
| --- | --- | --- |
| `GameProgress.Update` | entry | Drives the level (below). |
| `LevelLoader.Awake` | entry | Resets the record counter and the record map. |
| `LevelLoader.ReadObject` | entry | Counts records, zero-based, in the order the loader reads them (the record number of `retail-trace.md`). |
| `LevelLoader.ReadData` | entry | Maps the object a prefab record just instantiated to its record, and logs every `PointLightSource` under it. |
| `PointLightContainer.CollectMeshes` | entry | Logs `lightSources`, the pool in the order `UpdateMeshes` collected it, with each light's component and object IDs, path, position, loader record, what it is attached to and whether it already has a `LightTrigger`. |
| `PointLightContainer.CollectMeshes` | every return | Marks the end of the pool. |
| `PointLightSource.Init` | entry and every return | Logs the order `Init` runs in, whether it creates or updates the `LightCollider`, and the trigger, rigidbody and colliders it leaves. |

The driver reads the target from the launch intent (`--es rs_light_target`):
a scene name in `Episode6LevelSelection`, or `S-D` for the dark sandbox. It
opens the level through the level (or sandbox) selection, then:

1. waits for **Building** (load);
2. builds a contraption with `GameMode.BuildContraption`, the method the
   blueprint button uses, and sends `UIEvent.Play` (first **Running**);
3. after 2.5 seconds sends `UIEvent.Building`, then `UIEvent.Play` again
   (in-level retry);
4. sends `UIEvent.ReplayLevel` (the restart button: a full reload) and runs
   steps 1–3 again on the reloaded level.

For a campaign level it builds the shipped blueprint with the most TNT,
rocket and light parts. No campaign dark level offers TNT and rockets
together, so for the dark sandbox the probe adds those parts to the sandbox
save (`GameProgress.AddSandboxParts`, no unlock animation) and builds a fixed
contraption that mixes them out of hierarchy order.

Every line goes to `retail-light-<target>.txt` in the app's data directory;
`retail-light-done-<target>.txt` or `retail-light-error-<target>.txt` ends a
target.

## Running the capture

1. Create a private temporary repository and copy `retail-light-trace.yml` to
   `.github/workflows/retail-light-trace.yml`.
2. Copy this directory to `tools/retail-light/` in that repository.
3. Run the workflow manually (the `targets` input lists the levels).
4. Download the `retail-light` artifact, then delete the repository with
   `gh repo delete --yes`. The workflow refuses to run unless the repository
   is private, and uploads only text logs.

`run-emulator.sh` force-stops the game before each target, so every target
starts from a cold process; the full reload inside a target is the second
sample.

## Building locally without the emulator

The probe compiles against the retail managed assemblies with any C# 5
compiler, for example the `mcs.exe` in Unity's MonoBleedingEdge (see the save
probe's README for the command line; add `Mono.Cecil.Rocks.dll` to the
patcher's references). The retail assemblies are stripped: `File.AppendAllText`
and `Time.frameCount` do not exist there, which is why the probe opens a
`StreamWriter` per line and counts its own frames.
