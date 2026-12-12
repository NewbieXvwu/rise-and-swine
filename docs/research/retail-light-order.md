# Retail light-pool order

The Android HD 2.3.6 retail player built every dark-level light pool in **reverse creation order**: in all 48 pools across six targets, `PointLightContainer.UpdateMeshes` collected the `PointLightSource`s by ascending signed component ID, the newest light first, and `PointLightSource.Init` then ran over the pool in that same order. This is the `FindObjectsOfType` sort already found for dynamic templates ([retail dynamic-object order](retail-trace.md)), applied to lights that the loader, `LightManager` and contraption parts create at different times. A cold start and the full reload after it gave the same pool sequences, except where a light part's creation time itself differed. [Native ordering evidence](dynamic-object-order.md#what-the-engines-return)

## What the player did

Each target is one cold process: load, first **Running**, an in-level retry (back to **Building**, then Play), then a full reload through the restart event and the same three steps again. Load pools were collected in **Preview**, before the probe touched the level. The record number is the zero-based index counted as the retail `LevelLoader.ReadObject` reads the payload; it is the index into the `m_records` table of the fork's baked level prefab (`Assets/LevelBaked/`, the `BakedLevel` record list that `BakedLevelLoader` creates in that order) for every light below. A light's record is the record whose object holds it; a light that `LightManager` attached to a level object is listed by that object's record.

| Target | Loader lights (record, prefab) | `LevelManager` record | Contraption built | Lights it adds when Running |
| --- | --- | --- | --- | --- |
| `episode_6_level_30` | 3 goal, 93 `LitCrystal_02`, 96 `SecretStatue` | 24 | `episode_6_level_30_contraption_01` | 3 red rockets, pig, 1 point-light part |
| `episode_6_level_8` | 3 goal, 135–143 and 150 crystals and mushrooms | 26 | `episode_6_level_8_contraption` | TNT, pig, 1 point-light part |
| `episode_6_level_32` | 3 goal, 30 `SecretStatue`; `TNT_Box` records 4–7 have no light of their own | 22 | `episode_6_level_32_contraption` | 4 TNT boxes, TNT, pig |
| `episode_6_level_II` | 3 goal, 40, 118, 126, 165, 176 | 25 | `episode_6_level_II_contraption_01` | pig, 2 point-light parts |
| `episode_6_level_17` | 3 goal, 26, 30 | 18 | `episode_6_level_17_contraption` | pig, 1 spotlight part (beam light) |
| `S-D` (dark sandbox) | 74–82 crystals and mushrooms | 54 | Probe contraption, below | 2 red rockets, 1 rocket, 3 TNT, pig, 1 point-light part |

No campaign dark level offers TNT and rockets together, so the dark sandbox carried the mixed case. Its contraption was built in this order: frame and pig at (0,0), red rocket (1,0), TNT (2,0), frame and point light (3,0), rocket (4,0), TNT (−1,0), frame (0,1), TNT (1,1), red rocket (−1,1).

### Pool sequences

Each line is one pool, newest light first. `rN` is the light of loader record N, `Start` is `LightManager`'s `StartPointLight`, `box rN` is the light `LightManager` put on the TNT box of record N, and a part is named by its type and grid cell. Pools 1–4 are the cold load; pools 5–8 after the full reload were identical to 1–4 on every target except pool 7, given last.

```text
episode_6_level_30
  load      r96 > r93 > Start > r3
  Running   RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3
  retry     PointLight(2,0) > r96 > r93 > Start > r3
  Running   RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3
  reload, retry   r96 > r93 > Start > PointLight(2,0) > r3

episode_6_level_8
  load      r150 > r143 > r142 > r141 > r140 > r139 > r138 > r137 > r136 > r135 > Start > r3
  Running   TNT(0,0) > Pig > PointLight(0,2) > r150 > … > r135 > Start > r3
  retry     PointLight(0,2) > r150 > … > r135 > Start > r3
  Running   TNT(0,0) > Pig > PointLight(0,2) > r150 > … > r135 > Start > r3
  reload, retry   r150 > … > r135 > Start > PointLight(0,2) > r3

episode_6_level_32
  load      r30 > Start > r3
  Running   box r4 > box r5 > box r6 > box r7 > TNT(1,0) > Pig > r30 > Start > r3
  retry     box r4 > box r5 > box r6 > box r7 > r30 > Start > r3
  Running   box r4 > box r5 > box r6 > box r7 > TNT(1,0) > Pig > box r4 > box r5 > box r6 > box r7 > r30 > Start > r3
  reload, retry   (same as the cold retry)

episode_6_level_II
  load      r176 > r165 > r126 > r118 > r40 > Start > r3
  Running   Pig > PointLight(1,1) > PointLight(0,0) > r176 > r165 > r126 > r118 > r40 > Start > r3
  retry     PointLight(1,1) > PointLight(0,0) > r176 > … > r40 > Start > r3
  Running   Pig > PointLight(1,1) > PointLight(0,0) > r176 > … > r40 > Start > r3
  reload, retry   r176 > … > r40 > Start > PointLight(1,1) > PointLight(0,0) > r3

episode_6_level_17
  load      r30 > r26 > Start > r3
  Running   Pig > SpotLight(0,1) > r30 > r26 > Start > r3
  retry     SpotLight(0,1) > r30 > r26 > Start > r3
  Running   Pig > SpotLight(0,1) > r30 > r26 > Start > r3
  reload, retry   r30 > r26 > Start > SpotLight(0,1) > r3

S-D
  load      r82 > r81 > r80 > r79 > r78 > r77 > r76 > r75 > r74 > Start
  Running   RedRocket(1,0) > Rocket(4,0) > RedRocket(-1,1) > TNT(2,0) > TNT(-1,0) > TNT(1,1) > Pig > PointLight(3,0) > r82 > … > r74 > Start
  retry     PointLight(3,0) > r82 > … > r74 > Start
  Running   (same as the first Running)
  reload, retry   r82 > … > r74 > Start > PointLight(3,0)
```

### What decides each position

Every position above follows from when the light was created:

- **Loader lights** are created as their record is read, so they appear by **descending record**.
- **`StartPointLight`** is created by `LightManager.Init` inside the `LevelManager` record's `OnDataLoaded`, after that record's object and before the next record. It sits exactly where a light of that record would: after every loader light with a higher record and before record 3 (the goal) in every campaign level. In the sandbox, every loader light has a higher record than `LevelManager` (54), so it comes last.
- **Lights `LightManager` creates on entering Running** are the newest lights in the pool. The handler creates them in batches: the pig's, the golden pig's, one per object of `FindObjectsOfType<TNT>`, `<TNTBox>`, `<DynamicTNTBox>`, then one per `<Rocket>`. Each query returns its objects newest first, so the pool lists **the batches in reverse** (rockets, dynamic TNT boxes, TNT boxes, TNT parts, golden pig, pig) and **each batch in its owners' creation order**: TNT boxes by ascending record (4, 5, 6, 7 in `episode_6_level_32`), contraption parts in the order the running clone created them, which is the build order (sandbox: red rocket (1,0), rocket (4,0), red rocket (−1,1); TNT (2,0), (−1,0), (1,1)). The sandbox confirms that rocket lights precede TNT lights even when a TNT part comes before a rocket in the hierarchy.
- **Light parts** (`PointLight`, `SpotLight`) carry their own `PointLightSource`. In Running they are the running clone's, created by `Contraption.Clone` just before the handler's lights, and appear **last-built first** (`episode_6_level_II`: (1,1) before (0,0)). The hidden build contraption's light parts are not in the Running pool. In Building they are the build contraption's: newest of all when the player just built them, but when the level restored the saved contraption during the `LevelManager` record's `OnDataLoaded` (before `LightManager.Init`), they sit **between `StartPointLight` and the lower records**. That is the only cold/reload difference observed.
- **Lights on level objects survive a retry and accumulate.** Returning to Building destroys the running contraption with its lights, but the lights `LightManager` put on TNT boxes stay, and the next Running adds another batch, newest first (`episode_6_level_32`, second Running: 13 lights, eight on the four boxes). A full reload starts again from the load pool.

### Triggers

`Init` ran in pool order in every pool. A light that can collide and has no `LightTrigger` child yet gets a new `LightCollider` (one `SphereCollider`, three for a beam light) at its pool position; one that already has one is updated in place. The second Running's clone of a light part already had a trigger, copied from the build contraption whose light part received one in the retry pool, so `Init` updated rather than created it. No sampled light source was static, so no light added a kinematic rigidbody. `StartPointLight` and `SecretStatue` cannot collide and get no trigger.

## What A1 should sort, and what it must not touch

**Sort** `PointLightContainer.lightSources` once, after the query and before `CreateLight`, by **reverse creation order**. A rule that only handles loader lights by descending record already reproduces every load pool apart from `StartPointLight`, and leaves every Running and retry pool to Unity 6's unsorted query. The sampled rule needs a key for every light:

- loader lights: their record;
- lights created while a record is being loaded (its `OnDataLoaded`: `StartPointLight`, a restored saved contraption's light parts): that record, after the record's own objects, in the order they were created;
- everything created after loading (`LightManager`'s Running batches, light parts the player builds, the running clone's light parts): a creation sequence that is higher than any record, newest first.

One way to get this is a creation key `(record being read, or "after load"; sequence within it)`, compared in descending order, taken when the `PointLightSource` is instantiated. The retail ID is assigned at instantiation, including for objects instantiated inactive, so a key taken in `Awake` or `OnEnable` would be wrong for anything activated later. The baked loader instantiates records together, so it must give loader lights their record explicitly (the `LoaderRecord` route in the I3 plan) rather than rely on the instantiation sequence.

**Do not touch**:

- the `FindObjectsByType<PointLightSource>` query and its candidate set: active objects only, so the hidden build contraption's lights stay out of the Running pool;
- the order of `LightManager`'s batches and queries; the pool order derives from it (rockets before TNT is a consequence, not a rule to encode);
- the extra light per TNT box on every Running entry, which retail accumulates until a full reload;
- `Init` running in pool order, and its create-or-update behaviour for triggers, including triggers cloned from the build contraption.

**Not sampled**: `DynamicTNTBox`, the golden pig, more than one light part with a TNT box in the same pool, `ToggleNightVision`'s refresh, Cake Race, desktop **ReplayFlight**, iOS, and any refresh later than 2.5 seconds into Running. The creation rule predicts them; A1 should state which of them it covers by construction rather than by sample.

## Sampling method

The source APK was `com.rovio.BadPiggiesHD`, version code `2351`, with SHA-256 `0df3bc9ca35214da08497c261f868543943a2f5290db50031b4bac66f1b86e42`. GitHub Actions runs `47538875423` (four targets) and `47541621076` (`episode_6_level_II`, `episode_6_level_17`) ran in a temporary private repository on the API 30 Google APIs x86_64 emulator, with the shipped `armeabi-v7a` libraries through the native bridge (`libndk_translation.so`). The workflow verified the IPv4 and IPv6 non-loopback DROP rules and both failed pings before installing, as the save probe does. The patched APKs had SHA-256 `805db4138e4ce77ac3b0c4aa20e3056f9c7dd75a46eadd867d8b5d938cbed378` and `67188f9776b281d7bfea1ec5977dfa7c568c2aab72483f4fb21eb93fb7f634fc`. The repository was deleted after the text logs were downloaded. [Package provenance](physics-vs-original.md#engine-provenance)

The probe, its hooks and the driver are in [`tools/retail-light/`](../../tools/retail-light/README.md). It was compiled against the retail assemblies, which Unity's stripping left without `File.AppendAllText` and `Time.frameCount`. It hooks `LevelLoader.Awake`, `ReadObject` and `ReadData` to number records, `PointLightContainer.CollectMeshes` to log the pool, and `PointLightSource.Init` to log triggers. It builds the contraption with `GameMode.BuildContraption`, the method the blueprint button uses, and sends the game's own `UIEvent.Play`, `Building` and `ReplayLevel`. The emulator ran at a few frames per second, so on six of the twelve loads the camera preview was still moving after 30 seconds and the probe sent `UIEvent.Building` once, as a player skipping the preview would. The load pool had already been logged in **Preview**, and the later pools match the loads without that event.

## Trace excerpt

The dark sandbox's first Running. Pool rows give the refresh number, pool index, component ID, object ID, name, path, position, light type, flags, loader record and depth, attached part (type, cell, part ID, contraption ID) and existing trigger ID. Init rows give the refresh number, sequence, component ID and whether it creates the trigger.

```text
RETAIL_LIGHT|contraption|built|probe-sandbox|proto=-33952|WoodenFrame@0,0#-76892;Pig@0,0#-76908;RedRocket@1,0#-77072;TNT@2,0#-77154;WoodenFrame@3,0#-77174;PointLight@3,0#-77194;Rocket@4,0#-77226;TNT@-1,0#-77308;WoodenFrame@0,1#-77328;TNT@1,1#-77344;RedRocket@-1,1#-77364
RETAIL_LIGHT|phase|play|load=1|play=1|proto=-33952|send=Play
RETAIL_LIGHT|pool-begin|2|18|state=Running|frame=332|load=1|play=1|proto=-33952|running=-77452
RETAIL_LIGHT|pool|2|0|-78084|-78080|PointLight(Clone)|/Contraption(Clone)(Clone)/Part_RedRocket_01_SET(Clone)/PointLight(Clone)|-114.27,-6.69,-0.10001|PointLight|collide=1|enabled=0|static=0|record=-|role=part:RedRocket@1,0#-77588:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|1|-78078|-78074|PointLight(Clone)|/Contraption(Clone)(Clone)/Part_Rocket_01_SET(Clone)/PointLight(Clone)|-111.27,-6.69,-0.10004|PointLight|collide=1|enabled=0|static=0|record=-|role=part:Rocket@4,0#-77734:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|2|-78072|-78068|PointLight(Clone)|/Contraption(Clone)(Clone)/Part_RedRocket_01_SET(Clone)/PointLight(Clone)|-116.27,-5.69,-0.10001|PointLight|collide=1|enabled=0|static=0|record=-|role=part:RedRocket@-1,1#-77864:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|3|-78066|-78062|PointLight(Clone)|/Contraption(Clone)(Clone)/Part_TNT_01_SET(Clone)/PointLight(Clone)|-113.27,-6.69,-0.10002|PointLight|collide=1|enabled=0|static=0|record=-|role=part:TNT@2,0#-77668:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|4|-78060|-78056|PointLight(Clone)|/Contraption(Clone)(Clone)/Part_TNT_01_SET(Clone)/PointLight(Clone)|-116.27,-6.69,-0.09999|PointLight|collide=1|enabled=0|static=0|record=-|role=part:TNT@-1,0#-77814:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|5|-78054|-78050|PointLight(Clone)|/Contraption(Clone)(Clone)/Part_TNT_01_SET(Clone)/PointLight(Clone)|-114.27,-5.69,-0.100030005|PointLight|collide=1|enabled=0|static=0|record=-|role=part:TNT@1,1#-77846:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|6|-78048|-78044|PointLight(Clone)|/Contraption(Clone)(Clone)/Part_Pig_01_SET(Clone)/PointLight(Clone)|-115.27,-6.69,-0.09|PointLight|collide=1|enabled=1|static=0|record=-|role=part:Pig@0,0#-77474:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|7|-77706|-77694|Part_PointLight_01_SET(Clone)|/Contraption(Clone)(Clone)/Part_PointLight_01_SET(Clone)|-112.27,-6.69,-0.11003|PointLight|collide=1|enabled=0|static=0|record=-|role=part:PointLight@3,0#-77704:contraption=-77452|trigger=0
RETAIL_LIGHT|pool|2|8|-67178|-67168|LitMushroom_03|/Dynamics & lights/LitMushroom_03|-233.297,113.919,8|PointLight|collide=1|enabled=1|static=0|record=82/0|role=-|trigger=-74470
RETAIL_LIGHT|pool|2|9|-67164|-67154|LitMushroom_03|/Dynamics & lights/LitMushroom_03|-105.833466,84.02261,8|PointLight|collide=1|enabled=1|static=0|record=81/0|role=-|trigger=-74478
RETAIL_LIGHT|pool|2|10|-67150|-67140|LitCrystal_02|/Dynamics & lights/LitCrystal_02|-272.360474,57.98661,0.84375|PointLight|collide=1|enabled=0|static=0|record=80/0|role=-|trigger=-74486
RETAIL_LIGHT|pool|2|11|-67136|-67126|LitCrystal_01|/Dynamics & lights/LitCrystal_01|-97.2199554,101.130005,0.84375|PointLight|collide=1|enabled=0|static=0|record=79/0|role=-|trigger=-74494
RETAIL_LIGHT|pool|2|12|-67122|-67112|LitMushroom_03|/Dynamics & lights/LitMushroom_03|-63.1824646,88.61961,0.84375|PointLight|collide=1|enabled=1|static=0|record=78/0|role=-|trigger=-74502
RETAIL_LIGHT|pool|2|13|-67108|-67098|LitCrystal_02|/Dynamics & lights/LitCrystal_02|-70.40947,68.66861,0.83875|PointLight|collide=1|enabled=0|static=0|record=77/0|role=-|trigger=-74510
RETAIL_LIGHT|pool|2|14|-67094|-67084|LitMushroom_03|/Dynamics & lights/LitMushroom_03|-268.535461,117.059608,0.125|PointLight|collide=1|enabled=1|static=0|record=76/0|role=-|trigger=-74518
RETAIL_LIGHT|pool|2|15|-67080|-67070|LitCrystal_02|/Dynamics & lights/LitCrystal_02|-245.41,72.37,0.84375|PointLight|collide=1|enabled=0|static=0|record=75/0|role=-|trigger=-74526
RETAIL_LIGHT|pool|2|16|-67066|-67056|LitCrystal_01|/Dynamics & lights/LitCrystal_01|-69.69997,31.27,0.84375|PointLight|collide=1|enabled=0|static=0|record=74/0|role=-|trigger=-74534
RETAIL_LIGHT|pool|2|17|-65880|-65876|StartPointLight|/StartPointLight|-115.27,-3.69,0|PointLight|collide=0|enabled=0|static=0|record=-|role=-|trigger=0
RETAIL_LIGHT|init|2|0|-78084|create
RETAIL_LIGHT|init|2|1|-78078|create
RETAIL_LIGHT|init|2|2|-78072|create
RETAIL_LIGHT|init|2|3|-78066|create
RETAIL_LIGHT|init|2|4|-78060|create
RETAIL_LIGHT|init|2|5|-78054|create
RETAIL_LIGHT|init|2|6|-78048|create
RETAIL_LIGHT|init|2|7|-77706|create
RETAIL_LIGHT|init|2|8|-67178|update
RETAIL_LIGHT|init|2|9|-67164|update
RETAIL_LIGHT|init|2|10|-67150|update
RETAIL_LIGHT|init|2|11|-67136|update
RETAIL_LIGHT|init|2|12|-67122|update
RETAIL_LIGHT|init|2|13|-67108|update
RETAIL_LIGHT|init|2|14|-67094|update
RETAIL_LIGHT|init|2|15|-67080|update
RETAIL_LIGHT|init|2|16|-67066|update
RETAIL_LIGHT|init|2|17|-65880|no-collider
RETAIL_LIGHT|pool-end|2|inits=18
```
