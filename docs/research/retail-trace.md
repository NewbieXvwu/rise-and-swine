# Capture the retail dynamic-object order

Use the **Android HD 2.3.6 x86 player** with a logging-only Mono patch. Its native engine is the binary used to recover the instance ID ordering rule. The patched APK was built, aligned and signature-verified on this Mac. The player has yet to run, so there are no retail order samples. [Native ordering evidence](dynamic-object-order.md#what-the-engines-return)

## Packages and runners

| Option | Result on the Apple Silicon Mac |
| --- | --- |
| Android HD APK | The provenance copy is `/private/tmp/rise-physics.rkIduB/rovio.apk`. Its SHA-256 is `0df3bc9ca35214da08497c261f868543943a2f5290db50031b4bac66f1b86e42`. Android Build Tools verified the Rovio signature and identified `com.rovio.BadPiggiesHD`, version code `2351`, and exactly `armeabi-v7a` and `x86`. The archive contains `libmono.so` and `assets/bin/Data/Managed/Assembly-CSharp.dll`. |
| Android emulator | The installed Google API 30 ARM image lists only `arm64-v8a` in `build.prop`. A fresh MuMuPlayer Pro 1.6.10 guest likewise reports `arm64-v8a`, with an empty 32-bit ABI list and no native bridge. Google's x86 emulator needs an x86 host. Homebrew QEMU 11.1.1 can emulate an x86 guest with TCG. The Android-x86 9.0-r2 official mirror delivered about 50 KiB/s in the trial, so the 726 MiB download was stopped. Guest boot and graphics are untested. |
| iOS IPA on macOS | The local cache contains the ZIP directory and selected data ranges. The directory lists `Data/Managed/Metadata/global-metadata.dat` and no `Assembly-CSharp.dll`, indicating IL2CPP. A full IPA with a decrypted arm64 executable and a working Mac install would be needed before testing native hooks. A Mac pairing or import tool still needs a compatible executable and signing setup. No system protection settings were changed. |
| Frida or LLDB | Both are installed. They still need a compatible running guest and matching target debugger support. The Unity internal call returns all queried types, so a hook must filter the caller or requested type and decode the Mono array. `mono_runtime_invoke` may see entry into managed methods from native code, while Mono executes calls within JIT-compiled managed methods directly. A native hook at the query alone also misses the later cloning loop. |

The earlier provenance study used the APK archive entry and HTTP byte ranges from the iOS archive. If the temporary files disappear, use a trusted copy matching the Android hash. [Package provenance](physics-vs-original.md#engine-provenance)

## Prepare the trace APK

The local experiment left `retail-probe.apk`, `Probe.cs` and the Mono.Cecil patcher under `/private/tmp/rise-retail-trace.JFFpff/`. The probe compiles against the APK's own `mscorlib.dll`, `UnityEngine.CoreModule.dll` and `Assembly-CSharp.dll`. Keep the APK and the temporary sources local.

1. Extract `assets/bin/Data/Managed/*.dll` into a scratch directory and add it to Mono.Cecil's assembly resolver. Compile the logging methods against those assemblies with `csc -nostdlib -target:library -optimize+`, then import the methods into a new type in the game's existing DLL.
2. Insert the hooks at the original IL offsets below. The capture hooks observe the existing array before deactivation. The clone hooks observe completed activations and retain the original loop's order. Use `Debug.Log` with the prefix `RETAIL_TRACE|`.

   | Method and original IL offset | Data to log |
   | --- | --- |
   | `LevelLoader.Awake`, before `0x31` | Duplicate the loaded `TextAsset` on the stack and log its name. |
   | `LevelManager.OnDataLoaded`, before `0x102` | Duplicate the existing lookup result, log its length and leave the array on the stack. |
   | `LevelManager.OnDataLoaded`, before `0x11e` | Read array index, `DynamicObject` and template `GameObject` from locals 6, 4 and 7. |
   | `LevelManager.SetupDynamicObjects`, before `0xa0` | Log the number of templates after the previous clone lists have been cleared. |
   | `LevelManager.SetupDynamicObjects`, after the list add at `0xd4` | Log the new list count minus one, template local 4 and clone local 6. Preserve the branch to `0xd9` so the initial loop check skips this hook. |

3. Replace only `assets/bin/Data/Managed/Assembly-CSharp.dll` in a copy of the APK and remove the old `META-INF` signature entries. Use Android Build Tools to run `zipalign -P 16 -f 4 unsigned.apk aligned.apk`, then `apksigner sign --ks debug.keystore --out retail-probe.apk aligned.apk` with a dedicated local debug key. Run `apksigner verify --verbose retail-probe.apk`. Install in a fresh guest because the signing key differs from the store APK.

## Run with no external network

Obtain the 32-bit `android-x86-9.0-r2.iso` from the Android-x86 project and compare `shasum -a 1` against its release checksum `d72bbd11c1bedbe99f50da54731c6a83b41becb0`. Boot **Live CD** in QEMU. `restrict=on` prevents guest-to-host and guest-to-internet routing. The sole explicit exception listens on host loopback and forwards incoming ADB connections into the guest. Keep that isolation in place from boot through shutdown, including account and menu screens. [Android-x86 release](https://www.android-x86.org/releases/releasenote-9-0-r2.html) · [QEMU user networking](https://www.qemu.org/docs/master/system/invocation.html)

```sh
qemu-system-x86_64 -machine pc -accel tcg,thread=multi -smp 4 -m 4096 \
  -cdrom android-x86-9.0-r2.iso -boot d -display cocoa -vga std \
  -netdev user,id=offline,restrict=on,ipv6=off,hostfwd=tcp:127.0.0.1:5559-:5555 \
  -device e1000,netdev=offline
```

From the guest console (Alt+F1), run `setprop service.adb.tcp.port 5555`, `stop adbd`, and `start adbd`. Return to Android with Alt+F7. On the host, confirm the guest ABI includes `x86`, then install and collect the logs.

```sh
adb connect 127.0.0.1:5559
adb -s 127.0.0.1:5559 shell getprop ro.product.cpu.abilist
adb -s 127.0.0.1:5559 install retail-probe.apk
adb -s 127.0.0.1:5559 logcat -v threadtime -s Unity:I | grep --line-buffered 'RETAIL_TRACE|'
```

For each target, force-stop `com.rovio.BadPiggiesHD`, then start `com.rovio.BadPiggiesHD/com.rovio.rcs.RovioUnityActivity` with `adb shell am start -n` and enter the level from its campaign menu. Match the level against the payload log. The fork's campaign lists map E4 `scenario_36`, `scenario_41`, `scenario_56` to menu levels 26, 34, 28 and E6 `episode_6_level_35` to 35. Use a local offline progress save if a level is locked. For a full reload, return to the selector, navigate the menu and re-enter the same level without stopping the process. Expect a new payload and capture batch. An in-level return to building gives a clone batch under the same manager with no new capture. [E4 campaign list](../../Assets/Prefab/Episode4Levels.prefab#L157) · [E6 campaign list](../../Assets/Prefab/Episode6Levels.prefab#L190)

The expected format describes the log fields. Compare the ordered template name, transform name path and world position against the level records across batches. The two red birds in `scenario_41` have different X positions. Use signed component IDs to check the query sort within a batch, and template GameObject IDs to join capture and clone rows in the same load.

```text
RETAIL_TRACE|payload|<asset>
RETAIL_TRACE|capture-begin|<scene>|<manager-id>|<count>
RETAIL_TRACE|capture|<manager-id>|<index>|<component-id>|<template-id>|<name>|<path>|<x,y,z>|0
RETAIL_TRACE|clone-begin|<scene>|<manager-id>|<count>
RETAIL_TRACE|clone|<manager-id>|<index>|0|<template-id>|<name>|<path>|<x,y,z>|<clone-id>
```

Budget 15–30 minutes for a guest boot and startup test once the ISO is local, then 20–40 minutes for four cold entries and four reloads with unlocked levels. Software-rendering compatibility and campaign progress are the remaining prerequisites. An offline x86 Android host that already runs the APK can use the same probe and skip QEMU setup.
