# Retail dynamic-object order

The Android HD 2.3.6 retail player collected and cloned dynamic templates in **reverse creation order** on all eight loads across the four sampled levels. Each fresh process and its full reload produced the same template sequence. The signed component IDs increased in collection order, consistent with the sort recovered from the retail x86 binary. [Native ordering evidence](dynamic-object-order.md#what-the-engines-return)

## What the player did

The record number below is the zero-based index counted as the retail `LevelLoader.ReadObject` reads the payload. The probe logged each marked prefab after instantiation. Within each load, the template GameObject ID joins the loader record, capture row and clone row. The signed component ID identifies the sort key. Across loads, the record number, template name, path and position identify the same template even as IDs change.

| Payload | Creation records | Capture and clone records on both loads | Templates in clone order |
| --- | --- | --- | --- |
| `scenario_36_data` | 10 → 11 → 12 | 12 → 11 → 10 | Slingshot → yellow bird → red bird |
| `scenario_41_data` | 13 → 14 → 15 | 15 → 14 → 13 | Red bird (X = 15.418) → slingshot → red bird (X = 14.216) |
| `scenario_56_data` | 8 → 9 → 10 → 11 → 12 | 12 → 11 → 10 → 9 → 8 | Red bird (X = −12.099) → slingshot → blue bird (X = −11.013) → blue bird (X = −8.815) → red bird (X = −9.910) |
| `episode_6_level_35_data` | 7 → 8 → 9 → 10 | 10 → 9 → 8 → 7 | Slingshot → yellow bird → red bird → blue bird |

Every reload logged a second payload, fresh template IDs and a new `LevelManager` ID. For `scenario_36` and `scenario_56`, the first manager's clone batch appeared after the reload request and before the second payload. Those clones matched the first manager and its template IDs. The trace covers full scene reloads through `GameManager.ReloadCurrentLevel(true)`. In-place build retries, player-driven menu reloads, iOS, scene-authored templates and mod templates remain outside this sample. The dark-level light pool, including in-level retries, is sampled separately in [Retail light-pool order](retail-light-order.md).

## Sampling method

The source APK was `com.rovio.BadPiggiesHD`, version code `2351`, with SHA-256 `0df3bc9ca35214da08497c261f868543943a2f5290db50031b4bac66f1b86e42`. It contains the retail Mono assemblies and native libraries for `armeabi-v7a` and `x86`. The KVM-backed GitHub Actions run `46402825573` used the API 30 Google APIs x86_64 emulator with `x86` in its ABI list. The workflow selected the shipped `armeabi-v7a` libraries through the emulator's native bridge and checked the installed ABI before launch. The earlier native x86 launch failed on a missing library. The APK ships `libRCSSDK.so` only for ARMv7. [Package provenance](physics-vs-original.md#engine-provenance)

The probe compiled against the retail assemblies and called `UnityEngine.Debug.Log` explicitly. Mono.Cecil copied all three `finally` regions for the Android intent lookup. The signed APK had SHA-256 `ff64342c7e08676fc91d1ec63e405da7056632120bef3a74c476e0e0e456f772`. Offline inspection of the packaged assembly confirmed seven Unity log calls in the probe and the three `finally` regions. Android Build Tools verified the debug signature.

| Retail method and original IL offset | Observation |
| --- | --- |
| `LevelLoader.Awake` before `0x31` | Log the loaded payload name and reset the record index. |
| `LevelLoader.ReadObject` at entry and `ReadPrefabInstance` before `0x9a` | Count records and log the index and IDs of a newly instantiated prefab with a root `DynamicObject`. |
| `LevelManager.OnDataLoaded` before `0x102` and `0x11e` | Log the original lookup array length and each template before deactivation. |
| `LevelManager.SetupDynamicObjects` before `0xa0` and after the list add at `0xd4` | Log the template count and the clone after activation. The branch to `0xd9` still skips the clone hook on initial loop entry. |

An added `GameManager.Update` reads the target from the Android intent, opens the episode selector, loads the level, and requests a full reload after the first capture. The workflow force-stopped the app before each target. Before installing it, the runner set the emulator DNS to `127.0.0.1`, enabled airplane mode, disabled Wi-Fi and data, and installed IPv4 and IPv6 OUTPUT rules dropping traffic outside loopback. The temporary repository was deleted after the text logs were downloaded.

## Trace logs

Each level excerpt starts at its own `requested` marker. The fields for `record` are the record index, component ID, template ID and name. Batch headers give the scene, manager ID and count. Collection and clone rows give the manager ID, loop index, component ID (zero for clones), template ID, name, path, world position and clone ID (zero for collection).

### `scenario_36`

```text
RETAIL_TRACE|requested|scenario_36
RETAIL_TRACE|startup|GameManager.LoadLevelSelection
RETAIL_TRACE|payload|scenario_36_data
RETAIL_TRACE|record|10|-28676|-28662|Bird_Red
RETAIL_TRACE|record|11|-28788|-28776|Bird_Yellow
RETAIL_TRACE|record|12|-28902|-28896|Slingshot
RETAIL_TRACE|capture-begin|LevelStub|-29020|3
RETAIL_TRACE|capture|-29020|0|-28902|-28896|Slingshot|/Slingshot|-3.456815,18.8392429,0|0
RETAIL_TRACE|capture|-29020|1|-28788|-28776|Bird_Yellow|/Bird_Yellow|-5.99193573,17.1517143,0|0
RETAIL_TRACE|capture|-29020|2|-28676|-28662|Bird_Red|/Bird_Red|-1.35831416,18.8857059,0|0
RETAIL_TRACE|reload|scenario_36
RETAIL_TRACE|clone-begin|LevelStub|-29020|3
RETAIL_TRACE|clone|-29020|0|0|-28896|Slingshot|/Slingshot|-3.456815,18.8392429,0|-59018
RETAIL_TRACE|clone|-29020|1|0|-28776|Bird_Yellow|/Bird_Yellow|-5.99193573,17.1517143,0|-59086
RETAIL_TRACE|clone|-29020|2|0|-28662|Bird_Red|/Bird_Red|-1.35831416,18.8857059,0|-59206
RETAIL_TRACE|payload|scenario_36_data
RETAIL_TRACE|record|10|-60216|-60202|Bird_Red
RETAIL_TRACE|record|11|-60328|-60316|Bird_Yellow
RETAIL_TRACE|record|12|-60442|-60436|Slingshot
RETAIL_TRACE|capture-begin|LevelStub|-60560|3
RETAIL_TRACE|capture|-60560|0|-60442|-60436|Slingshot|/Slingshot|-3.456815,18.8392429,0|0
RETAIL_TRACE|capture|-60560|1|-60328|-60316|Bird_Yellow|/Bird_Yellow|-5.99193573,17.1517143,0|0
RETAIL_TRACE|capture|-60560|2|-60216|-60202|Bird_Red|/Bird_Red|-1.35831416,18.8857059,0|0
RETAIL_TRACE|clone-begin|LevelStub|-60560|3
RETAIL_TRACE|clone|-60560|0|0|-60436|Slingshot|/Slingshot|-3.456815,18.8392429,0|-89278
RETAIL_TRACE|clone|-60560|1|0|-60316|Bird_Yellow|/Bird_Yellow|-5.99193573,17.1517143,0|-89346
RETAIL_TRACE|clone|-60560|2|0|-60202|Bird_Red|/Bird_Red|-1.35831416,18.8857059,0|-89466
RETAIL_TRACE|done|scenario_36
```

### `scenario_41`

```text
RETAIL_TRACE|requested|scenario_41
RETAIL_TRACE|startup|GameManager.LoadLevelSelection
RETAIL_TRACE|payload|scenario_41_data
RETAIL_TRACE|record|13|-26432|-26418|Bird_Red
RETAIL_TRACE|record|14|-26538|-26532|Slingshot
RETAIL_TRACE|record|15|-26602|-26588|Bird_Red
RETAIL_TRACE|capture-begin|LevelStub|-26812|3
RETAIL_TRACE|capture|-26812|0|-26602|-26588|Bird_Red|/Bird_Red|15.4184818,15.9435024,0|0
RETAIL_TRACE|capture|-26812|1|-26538|-26532|Slingshot|/Slingshot|11.5345688,17.1674461,0|0
RETAIL_TRACE|capture|-26812|2|-26432|-26418|Bird_Red|/Bird_Red|14.2157478,15.4002438,0|0
RETAIL_TRACE|clone-begin|LevelStub|-26812|3
RETAIL_TRACE|clone|-26812|0|0|-26588|Bird_Red|/Bird_Red|15.4184818,15.9435024,0|-57376
RETAIL_TRACE|clone|-26812|1|0|-26532|Slingshot|/Slingshot|11.5345688,17.1674461,0|-57490
RETAIL_TRACE|clone|-26812|2|0|-26418|Bird_Red|/Bird_Red|14.2157478,15.4002438,0|-57558
RETAIL_TRACE|reload|scenario_41
RETAIL_TRACE|payload|scenario_41_data
RETAIL_TRACE|record|13|-58564|-58550|Bird_Red
RETAIL_TRACE|record|14|-58670|-58664|Slingshot
RETAIL_TRACE|record|15|-58734|-58720|Bird_Red
RETAIL_TRACE|capture-begin|LevelStub|-58944|3
RETAIL_TRACE|capture|-58944|0|-58734|-58720|Bird_Red|/Bird_Red|15.4184818,15.9435024,0|0
RETAIL_TRACE|capture|-58944|1|-58670|-58664|Slingshot|/Slingshot|11.5345688,17.1674461,0|0
RETAIL_TRACE|capture|-58944|2|-58564|-58550|Bird_Red|/Bird_Red|14.2157478,15.4002438,0|0
RETAIL_TRACE|clone-begin|LevelStub|-58944|3
RETAIL_TRACE|clone|-58944|0|0|-58720|Bird_Red|/Bird_Red|15.4184818,15.9435024,0|-87312
RETAIL_TRACE|clone|-58944|1|0|-58664|Slingshot|/Slingshot|11.5345688,17.1674461,0|-87426
RETAIL_TRACE|clone|-58944|2|0|-58550|Bird_Red|/Bird_Red|14.2157478,15.4002438,0|-87494
RETAIL_TRACE|done|scenario_41
```

### `scenario_56`

```text
RETAIL_TRACE|requested|scenario_56
RETAIL_TRACE|startup|GameManager.LoadLevelSelection
RETAIL_TRACE|payload|scenario_56_data
RETAIL_TRACE|record|8|-26670|-26656|Bird_Red
RETAIL_TRACE|record|9|-26784|-26770|Bird_Blue
RETAIL_TRACE|record|10|-26898|-26884|Bird_Blue
RETAIL_TRACE|record|11|-27004|-26998|Slingshot
RETAIL_TRACE|record|12|-27068|-27054|Bird_Red
RETAIL_TRACE|capture-begin|LevelStub|-27350|5
RETAIL_TRACE|capture|-27350|0|-27068|-27054|Bird_Red|/Bird_Red|-12.0988,5.7440896,0|0
RETAIL_TRACE|capture|-27350|1|-27004|-26998|Slingshot|/Slingshot|-13.7940235,7.7494154,0|0
RETAIL_TRACE|capture|-27350|2|-26898|-26884|Bird_Blue|/Bird_Blue|-11.0129328,5.616318,0|0
RETAIL_TRACE|capture|-27350|3|-26784|-26770|Bird_Blue|/Bird_Blue|-8.814992,5.888316,0|0
RETAIL_TRACE|capture|-27350|4|-26670|-26656|Bird_Red|/Bird_Red|-9.91041851,5.83250427,0|0
RETAIL_TRACE|reload|scenario_56
RETAIL_TRACE|clone-begin|LevelStub|-27350|5
RETAIL_TRACE|clone|-27350|0|0|-27054|Bird_Red|/Bird_Red|-12.0988,5.7440896,0|-58224
RETAIL_TRACE|clone|-27350|1|0|-26998|Slingshot|/Slingshot|-13.7940235,7.7494154,0|-58338
RETAIL_TRACE|clone|-27350|2|0|-26884|Bird_Blue|/Bird_Blue|-11.0129328,5.616318,0|-58406
RETAIL_TRACE|clone|-27350|3|0|-26770|Bird_Blue|/Bird_Blue|-8.814992,5.888316,0|-58520
RETAIL_TRACE|clone|-27350|4|0|-26656|Bird_Red|/Bird_Red|-9.91041851,5.83250427,0|-58634
RETAIL_TRACE|payload|scenario_56_data
RETAIL_TRACE|record|8|-59578|-59564|Bird_Red
RETAIL_TRACE|record|9|-59692|-59678|Bird_Blue
RETAIL_TRACE|record|10|-59806|-59792|Bird_Blue
RETAIL_TRACE|record|11|-59912|-59906|Slingshot
RETAIL_TRACE|record|12|-59976|-59962|Bird_Red
RETAIL_TRACE|capture-begin|LevelStub|-60258|5
RETAIL_TRACE|capture|-60258|0|-59976|-59962|Bird_Red|/Bird_Red|-12.0988,5.7440896,0|0
RETAIL_TRACE|capture|-60258|1|-59912|-59906|Slingshot|/Slingshot|-13.7940235,7.7494154,0|0
RETAIL_TRACE|capture|-60258|2|-59806|-59792|Bird_Blue|/Bird_Blue|-11.0129328,5.616318,0|0
RETAIL_TRACE|capture|-60258|3|-59692|-59678|Bird_Blue|/Bird_Blue|-8.814992,5.888316,0|0
RETAIL_TRACE|capture|-60258|4|-59578|-59564|Bird_Red|/Bird_Red|-9.91041851,5.83250427,0|0
RETAIL_TRACE|clone-begin|LevelStub|-60258|5
RETAIL_TRACE|clone|-60258|0|0|-59962|Bird_Red|/Bird_Red|-12.0988,5.7440896,0|-88924
RETAIL_TRACE|clone|-60258|1|0|-59906|Slingshot|/Slingshot|-13.7940235,7.7494154,0|-89038
RETAIL_TRACE|clone|-60258|2|0|-59792|Bird_Blue|/Bird_Blue|-11.0129328,5.616318,0|-89106
RETAIL_TRACE|clone|-60258|3|0|-59678|Bird_Blue|/Bird_Blue|-8.814992,5.888316,0|-89220
RETAIL_TRACE|clone|-60258|4|0|-59564|Bird_Red|/Bird_Red|-9.91041851,5.83250427,0|-89334
RETAIL_TRACE|done|scenario_56
```

### `episode_6_level_35`

```text
RETAIL_TRACE|requested|episode_6_level_35
RETAIL_TRACE|startup|GameManager.LoadLevelSelection
RETAIL_TRACE|payload|episode_6_level_35_data
RETAIL_TRACE|record|7|-27334|-27320|Bird_Blue
RETAIL_TRACE|record|8|-27448|-27434|Bird_Red
RETAIL_TRACE|record|9|-27560|-27548|Bird_Yellow
RETAIL_TRACE|record|10|-27674|-27668|Slingshot
RETAIL_TRACE|capture-begin|LevelStub|-27792|4
RETAIL_TRACE|capture|-27792|0|-27674|-27668|Slingshot|/Slingshot|-158.1587,15.8460979,0|0
RETAIL_TRACE|capture|-27792|1|-27560|-27548|Bird_Yellow|/Bird_Yellow|-160.048,14.106,0|0
RETAIL_TRACE|capture|-27792|2|-27448|-27434|Bird_Red|/Bird_Red|-156.406,13.395,0|0
RETAIL_TRACE|capture|-27792|3|-27334|-27320|Bird_Blue|/Bird_Blue|-162.32,13.97,0|0
RETAIL_TRACE|clone-begin|LevelStub|-27792|4
RETAIL_TRACE|clone|-27792|0|0|-27668|Slingshot|/Slingshot|-158.1587,15.8460979,0|-59164
RETAIL_TRACE|clone|-27792|1|0|-27548|Bird_Yellow|/Bird_Yellow|-160.048,14.106,0|-59232
RETAIL_TRACE|clone|-27792|2|0|-27434|Bird_Red|/Bird_Red|-156.406,13.395,0|-59352
RETAIL_TRACE|clone|-27792|3|0|-27320|Bird_Blue|/Bird_Blue|-162.32,13.97,0|-59466
RETAIL_TRACE|reload|episode_6_level_35
RETAIL_TRACE|payload|episode_6_level_35_data
RETAIL_TRACE|record|7|-61578|-61564|Bird_Blue
RETAIL_TRACE|record|8|-61692|-61678|Bird_Red
RETAIL_TRACE|record|9|-61804|-61792|Bird_Yellow
RETAIL_TRACE|record|10|-61918|-61912|Slingshot
RETAIL_TRACE|capture-begin|LevelStub|-62036|4
RETAIL_TRACE|capture|-62036|0|-61918|-61912|Slingshot|/Slingshot|-158.1587,15.8460979,0|0
RETAIL_TRACE|capture|-62036|1|-61804|-61792|Bird_Yellow|/Bird_Yellow|-160.048,14.106,0|0
RETAIL_TRACE|capture|-62036|2|-61692|-61678|Bird_Red|/Bird_Red|-156.406,13.395,0|0
RETAIL_TRACE|capture|-62036|3|-61578|-61564|Bird_Blue|/Bird_Blue|-162.32,13.97,0|0
RETAIL_TRACE|clone-begin|LevelStub|-62036|4
RETAIL_TRACE|clone|-62036|0|0|-61912|Slingshot|/Slingshot|-158.1587,15.8460979,0|-91212
RETAIL_TRACE|clone|-62036|1|0|-61792|Bird_Yellow|/Bird_Yellow|-160.048,14.106,0|-91280
RETAIL_TRACE|clone|-62036|2|0|-61678|Bird_Red|/Bird_Red|-156.406,13.395,0|-91400
RETAIL_TRACE|clone|-62036|3|0|-61564|Bird_Blue|/Bird_Blue|-162.32,13.97,0|-91514
RETAIL_TRACE|done|episode_6_level_35
```

### Network isolation

```text
ABI list: x86_64,x86,arm64-v8a,armeabi-v7a,armeabi
Airplane mode enabled; Wi-Fi and data disabled.
-P OUTPUT ACCEPT
-A OUTPUT ! -o lo -j DROP
-A OUTPUT -j oem_out
-A OUTPUT -j fw_OUTPUT
-A OUTPUT -j st_OUTPUT
-A OUTPUT -j bw_OUTPUT
-P OUTPUT ACCEPT
-A OUTPUT ! -o lo -j DROP
-A OUTPUT -j oem_out
-A OUTPUT -j fw_OUTPUT
-A OUTPUT -j st_OUTPUT
-A OUTPUT -j bw_OUTPUT
External IPv4 ping failed.
```

## Retail save fixtures

The same package was used again to make `Assets/Tests/SaveCompat/Fixtures/Retail*` by running the game in a private temporary repository and driving its own save methods. The run, isolation evidence and fixture list are in [Retail 2.3.6 save files](retail-save.md).
