# Retail 2.3.6 save files

The `Retail*.bytes` fixtures in `Assets/Tests/SaveCompat/Fixtures/` were
written by the retail Android HD 2.3.6 game, not by this checkout. They pin the
outside edge of the save format: the files the original game produced for a new
profile after a scripted play session.

## Where the files came from

| Item | Value |
| --- | --- |
| Package | `com.rovio.BadPiggiesHD`, version code `2351`, version name `2.3.6` |
| APK source | [archive.org copy of the 2.3.6 HD APK](https://archive.org/download/bad-piggies-full-collection/Bad%20Piggies%2FAndroid%2FBad%20Piggies%20HD%2FBPHD%202.3.6.apk) |
| APK SHA-256 | `0df3bc9ca35214da08497c261f868543943a2f5290db50031b4bac66f1b86e42` |
| Temporary repository | `NewbieXvwu/rs-retail-save-tmp` (private, deleted) |
| Workflow run | `46897464446` |
| Workflow commit | `9bd13fb107870d325396e84ddbbd69f9c1bab79b` |
| Patched APK SHA-256 | `f1c65cb8c47c9d388453145c44077c67857341c3a3a0fc572a8a9473c7c9bb2b` |
| Emulator | API 30 Google APIs x86_64, `primaryCpuAbi=armeabi-v7a`, native bridge `libndk_translation.so` |

The workflow is kept in [`tools/retail-save/`](../../tools/retail-save/). It
downloads the APK, verifies the pinned SHA-256, removes the APK's x86 native
libraries, copies a probe type into the retail `Assembly-CSharp.dll` with
Mono.Cecil, signs the patched APK with the Android debug key, and runs it in a
KVM-backed emulator.

The unmodified APK at the checksum above carries `assets/bin/Data/Managed/Assembly-CSharp.dll`
and `libmono.so` for both `armeabi-v7a` and `x86`. Its ZIP directory has no
`libil2cpp.so` or IL2CPP `global-metadata.dat`. Mono is the closer scripting
backend by lineage. The retail Android Unity and PhysX versions, CPU and OS
also differ from the modern macOS player. [Retail engine provenance](physics-vs-original.md)

## How the probe drives the game

`RetailSaveProbe.Tick` is called from `GameProgress.Update` after
`GameManager` and `GameProgress` initialize. It calls the game's own save entry
points, not `SettingsData` keys directly:

- `GameProgress.SetLevelCompleted`, `SetInt(level + "_stars")`, `SetBestTime`,
  `SetChallengeCompleted` and `SetEpisodeThreeStarred` for four levels across
  Episodes 1, 2, 4 and 6 (`Level_21`, `Level_01`, `scenario_69`,
  `episode_6_level_1`) with 3, 2, 1 and 3 stars and times 12.34, 45.67, 78.9 and
  123.45 seconds.
- Counts and unlocks: 1,284 snout coins, 592 scrap, 4 blueprints, 2 super glue,
  4 magnets, 1 turbo, 2 night visions, 2 skulls, 1 statue.
- Sandbox `S-1`: unlocked, two stars, one part box, 2 engines, 4 cart wheels and
  3 balloons.
- Race `R-1`: unlocked, 12 unlock stars, best time 88.8 s.
- A wood crate award: add two crates, remove one, then apply the scrap, magnet
  and coin rewards the crate dialog uses. The save keeps one unopened crate and
  the awarded totals.
- `CakeRaceMode.SavePersonalBest(0, ...)` with a replay containing three cakes.
- `AudioManager.ToggleMute`, and `UserSettings` values `AudioMuted=True`,
  `MusicVolume=0.25`, `locale=de-DE`.
- Five parts through `WPFPrefs.SaveContraptionDataset("Level_21", ...)`.

The capture script writes `save-sha256.txt` in the artifact and the probe writes
`retail-save-manifest.txt` with the exact values it set. After download,
`RetailSaveManifest.txt` was produced by appending the provenance rows and one
SHA-256 row per committed fixture to that probe manifest. The decrypted
plaintext copies (`RetailProgress.xml.bytes`, `RetailContraption.xml.bytes`)
were produced during the same post-processing. The tests read representative
probe values through the current game layer and verify every fixture hash.

This build writes `Application.persistentDataPath` to
`/storage/emulated/0/Android/data/com.rovio.BadPiggiesHD/files`, not the
internal `files` directory. The capture therefore takes the external directory
and the internal `shared_prefs` directory.

## Network isolation

Before installing the patched APK the runner enabled airplane mode, disabled
Wi-Fi and mobile data, set both DNS properties to `127.0.0.1`, and installed
`iptables`/`ip6tables` OUTPUT rules dropping all traffic that does not leave
through `lo`. The external IPv4 ping failed as required. The hardened template
now verifies both the IPv4 and IPv6 DROP rules and both pings before install. The full command output
is in the run's `network-isolation.txt`.

Only these save files and text logs were uploaded as the run artifact. The APK,
the patched APK and the retail assemblies were never uploaded, committed or
published. The temporary repository was deleted after the artifact was
downloaded; a `gh repo view` of that name now returns not found.

## What the fixtures are

| Fixture | Origin |
| --- | --- |
| `RetailProgress.dat.bytes` | `files/Progress.dat`, unchanged |
| `RetailProgress.xml.bytes` | decrypted `Progress.dat` plaintext |
| `RetailProgress.dat.bak.bytes` | `files/Progress.dat.bak`, unchanged |
| `RetailSettings.xml.bytes` | `files/Settings.xml`, unchanged |
| `RetailSettings.xml.bak.bytes` | `files/Settings.xml.bak`, unchanged |
| `RetailContraption.contraption.bytes` | `files/contraptions/C2B52558F1B0F71F8D19.contraption`, unchanged |
| `RetailContraption.xml.bytes` | decrypted contraption plaintext |
| `RetailPlayerPrefs.xml.bytes` | `shared_prefs/com.rovio.BadPiggiesHD.v2.playerprefs.xml`, unchanged |
| `RetailSaveManifest.txt` | probe values; provenance, decrypted-fixture hashes and fixture SHA-256 lines added after download |

The tests live in `Assets/Tests/SaveCompat/SaveCompatRetailTests.cs`. They:

- decrypt the retail Progress carrier, verify the SHA-1
  prefix and compare the plaintext byte-for-byte;
- re-encrypt the plaintext and require the original carrier bytes;
- load each file through `SettingsData`, `CryptoUtility`,
  `WPFPrefs` and assert every value the probe recorded;
- read representative values through the game's public accessors
  (`GameProgress.GetInt`, `GetBestTime`, the sandbox/race/crate accessors and
  `SettingsData.Get*`), so a changed key prefix fails;
- corrupt the primary `Progress.dat`/`Settings.xml` in a temp copy and check
  that `SettingsData.Load` restores the recorded values from the `.bak` file;
- load and re-save Progress and Settings and re-check the same public values;
  assert the cake-race JSON survives the re-save;
- map every loaded contraption `partType` integer to its `BasePart.PartType`
  name and assert the expected members, then load and re-save and compare the
  deserialized units. Retail
  Unity 2017 wrote the `xsi` namespace before `xsd`; current Mono writes `xsd`
  first, which is a serializer declaration-order difference, not save data;
- check each fixture SHA-256 against `RetailSaveManifest.txt`;
- assert the real keys present in the retail PlayerPrefs XML.

## Limits

- Achievements are not part of this fixture set: the fork removed the achievement save code in #200, so there is no current reader to test.
- Retail 2.3.6 follows the system language and has no persisted language field.
  The `locale=de-DE` row was written through the game's `SettingsData` wrapper
  as a record of the requested setting, not because retail read it back. The
  current fork's own `rs_locale_override` key is unrelated.
- The cake race personal best is written through the private
  `CakeRaceMode.SavePersonalBest` method because it is the method
  `CakeRaceMode.EndRace` calls. A full race was not run.
- The crate rewards use the same `GameProgress` calls as
  `LootCrateOpenDialog`, but the dialog itself was not opened.
- The probe is a test harness: it calls the game's save methods with values a
  player would have produced, rather than simulating every UI tap.
