# Retail save probe

This directory reproduces the retail Bad Piggies HD 2.3.6 save capture used by
the save-compatibility fixtures in `Assets/Tests/SaveCompat/Fixtures/`.

The capture runs in a **temporary private repository** and never publishes the
APK, the patched APK or the retail assemblies. The artifact contains only the
save files the game wrote and text logs.

## Source package

- Package: `com.rovio.BadPiggiesHD`, version code `2351`, version name `2.3.6`
- Download: <https://archive.org/download/bad-piggies-full-collection/Bad%20Piggies%2FAndroid%2FBad%20Piggies%20HD%2FBPHD%202.3.6.apk>
- SHA-256: `0df3bc9ca35214da08497c261f868543943a2f5290db50031b4bac66f1b86e42`

The workflow verifies the SHA-256 before it touches the package. APKPure's
Cloudflare challenge is not usable from a runner, so the archive.org copy of
the same 2.3.6 build is used.

## What the probe does

`RetailSaveProbe.cs` is compiled against the retail managed assemblies. The
compiled type is copied into the retail `Assembly-CSharp.dll` with
`RetailSavePatcher.cs` (Mono.Cecil), and `GameProgress.Update` calls
`RetailSaveProbe.Tick` once the game has initialized. Copying the type avoids
adding a separate managed assembly that the retail Unity 2017 player would
have to load.

The probe calls the game's own entry points, not `SettingsData` keys directly:

- `GameProgress.SetLevelCompleted`, `SetChallengeCompleted`, `SetBestTime`,
  `SetInt` for `_stars`, and `SetEpisodeThreeStarred`
- `GameProgress.AddSandboxParts`, `AddSandboxStar`, `AddPartBox`,
  `SetSandboxUnlocked`, `SetRaceLevelUnlocked`
- `AudioManager.ToggleMute` and `UserSettings` for audio and a recorded
  locale preference
- the private `CakeRaceMode.SavePersonalBest` through reflection
- `WPFPrefs.SaveContraptionDataset`
- `GameProgress.AddLootcrate`/`RemoveLootcrate` and the reward methods the
  crate dialog uses

It writes `retail-save-probe.txt` and a machine-readable
`retail-save-manifest.txt` in the app's persistent data directory with the
values it set, then `retail-save-done.txt` as the completion marker.

Retail 2.3.6 follows the system language and has no persisted language field.
The probe records `locale=de-DE` through the same `SettingsData` wrapper; the
current fork reads its own `rs_locale_override` key, so this fixture is
evidence about the carrier, not a claim that retail had a language setting.

## Running the capture

1. Create a private temporary repository and copy `retail-save-trace.yml` to
   `.github/workflows/retail-save-trace.yml`.
2. Copy this directory to `tools/retail-save/` in that repository.
3. Run the workflow manually.
4. Download the `retail-saves` artifact, then delete the repository with
   `gh repo delete --yes`. The workflow refuses to run unless the repository
   API reports `private=true`, and its upload is an explicit allowlist of save
   files and text logs (no screenshots or whole directories).

The workflow uses the KVM-backed API 30 Google APIs x86_64 emulator, removes
the x86 native libraries from the patched APK, installs with
`--abi armeabi-v7a` and lets the emulator's native bridge run the shipped ARM
libraries. Before installation it enables airplane mode, disables Wi-Fi and
mobile data, points DNS at loopback and drops all non-loopback IPv4/IPv6 output
with `iptables`/`ip6tables`. Both the IPv4 and IPv6 DROP rules and both pings
must be verified before install.
This retail build writes `Application.persistentDataPath` to
`/storage/emulated/0/Android/data/com.rovio.BadPiggiesHD/files`, so
`run-emulator.sh` captures that directory and the internal `shared_prefs`
directory.

`adb root` (the Google APIs image is rootable) is used to read the private
files. `run-as` works too if the patched APK is made debuggable, but the
capture does not need a manifest edit.

## Building locally without the emulator

The probe and patcher only need any C# compiler that can reference the retail
managed assemblies, for example Unity's bundled Mono compiler:

```sh
M=work/apk/assets/bin/Data/Managed
mono .../csc.exe -nologo -langversion:5 -target:library -out:RetailSaveProbe.dll \
  -nostdlib+ -r:$M/mscorlib.dll -r:$M/System.dll -r:$M/System.Core.dll \
  -r:$M/System.Xml.dll -r:$M/System.Xml.Linq.dll \
  -r:$M/UnityEngine.dll -r:$M/UnityEngine.CoreModule.dll \
  -r:$M/Assembly-CSharp.dll RetailSaveProbe.cs
mono .../csc.exe -nologo -target:exe -out:RetailSavePatcher.exe \
  -r:Mono.Cecil.dll RetailSavePatcher.cs
```

The patched assembly is then put back into a copy of the APK, the old
`META-INF` signature and `lib/x86` are removed, and the result is aligned and
signed with the Android debug key.

## Fixture files

The tests consume `Assets/Tests/SaveCompat/Fixtures/Retail*.bytes` and
`RetailSaveManifest.txt`. The capture script writes `save-sha256.txt` after pulling the
files; after download, provenance rows and one SHA-256 row per committed
fixture were added to the probe manifest. The decrypted plaintext copies were
produced separately during the same post-processing. Re-run the capture rather
than editing a fixture by hand.
