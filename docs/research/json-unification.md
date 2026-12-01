# One JSON library (F4)

Research for task F4: replace the decompiled JSON libraries (MiniJSON, JsonFx, SharpJson) with the Newtonsoft Json.NET package the project already pins, without changing behaviour. Researched read-only on 2026-12-01 (GPT, from `main` after PR #72). Unity, IL2CPP players and live payloads were not run; the open points are listed at the end. **Status:** steps 1 to 3 are implemented; JsonFx and MiniJSON are gone, and the app-config pipeline and Cake Race replays read with Newtonsoft. The two-pass order is now reproduced by `MonoOrderedTable` instead of the runtime's `Hashtable` (issue #128). SharpJson goes with the Spine runtime (step 4).

## Where each library is used

| Library | Caller | What it reads or writes |
|---|---|---|
| Newtonsoft (F4 step 2) | `SecureJsonManager.Initialize` | Decodes `Resources/rawAppConfig.bytes`, picks a named section and rebuilds the old two-pass enumeration order in memory for the consumer. Both passes use `MonoOrderedTable`, so the order is Unity 6.7 Mono's Hashtable order on every runtime. No text is written back. |
| Newtonsoft (F4 step 2, via `JsonValue`) | `GameConfigurationManager.OnDataLoaded` | The `gameconfiguration` section through `JsonValue.DecodeObject` into `ConfigData`, keeping key order. Used by the loot wheel, shop ribbons, progression and Cake Race scoring. |
| Newtonsoft (F4 step 2, via `JsonValue`) | `VirtualCatalogManager`, `LootCrateRewards` | `virtualcatalog` and `lootcraterewards`. String prices and counts; the first record wins for a duplicate `productID`; crate slots follow array order. |
| Newtonsoft (F4 step 2, via `JsonValue`) | `DailyChallengeProgram` | `defaultdailyprogram` and `specialdays`. A second, private `LoadData` file reader and its two filename constants have no callers: delete them. |
| Newtonsoft (F4 step 3, via `JsonValue.DecodeObject`) | `CakeRaceReplay(string)` | Opponent replays from matchmaking and leaderboards, and personal bests stored as strings in `Progress.dat` (`cake_race_track_{0}_pb_replay`). The writer, `TrimmedString()`, is hand-written and stays as it is. MiniJSON, the old reader, is deleted. |
| JsonFx (removed in F4 step 1) | `BuildCustomizationLoader.Awake` | `Resources/gameconfig.bytes` into `BuildConfiguration`. Read only; it had no other caller. |
| SharpJson | `Spine.Json.Deserialize` | The 34 Spine skeleton exports (all JSON), read into Spine runtime data. Goes away with the Spine runtime. |
| Newtonsoft (already) | `PlayFabRest`, `PlayFabMatchMaking`, `OfflineCakeRace` | REST bodies and responses, matchmaking parameters, and `Resources/cakerace/offline_baseline.json`. Already on the target library. |

Editor-only JSON (physics replay reports, capture settings snapshots, the screenshot manifest) is out of scope. No JSON is stored in `PlayerPrefs`.

## Behaviour that must survive

### MiniJSON types

MiniJSON builds default `Hashtable` and `ArrayList` objects, lets a duplicate key overwrite the earlier one, and boxes every number as `double`. An explicit `null` creates an entry; a missing member creates none. It parses and formats numbers with the current culture, and escapes non-ASCII characters on write. The shipped config is ASCII, has no duplicate keys and only integral numbers (some negative), and the game configuration and catalog values are strings.

The replacement reads with `JsonTextReader` (`DateParseHandling.None`), boxes numbers as `double`, and leaves the consumers' conversions unchanged.

### MiniJSON order: two Hashtable passes

App configuration goes through two insertion passes: MiniJSON builds a `Hashtable` in source order and writes it out in that table's enumeration order; the callback then parses that text into a second `Hashtable`, which `JsonValue` copies into generic collections. Consumers see the second table's enumeration order, and that order is observable:

- **Loot crates.** A part table such as `Rare: 5, Epic: 2, Common: 93` is turned into cumulative thresholds in enumeration order, so a different order picks a different reward for the same random draw. A different tier can also change the duplicate-part retry loop in the opening dialog, and with it how many random numbers are consumed.
- **Loot wheel.** Inverse weights are summed in `float` in enumeration order. Swapping the last two terms changes the binary32 sum from `137.28973388671875` to `137.2897491455078`, which feeds the wheel's probabilities.
- **Catalog and shop.** Bundle items are granted in order; `PurchaseInfo` and the shop count lookup stop at the first eligible reward; shop ribbons follow config order.

Daily challenges, the experience table, leaderboard reward thresholds, alien crafting and weekly tracks use keyed or numbered lookups and do not depend on order.

So the migration reproduces both passes in memory: read with the streaming reader into a `MonoOrderedTable` exactly as MiniJSON filled its first `Hashtable`, then rebuild a second `MonoOrderedTable` in the first one's enumeration order, recursively. A sorted or source-ordered map, or a single pass, changes the second pass's input. Replays use one pass.

`MonoOrderedTable` (`Assets/Scripts/Assembly-CSharp/Desktop/`) computes Unity 6.7 Mono's bucket layout itself: three initial buckets, a 0.72 load factor, expansion to the first prime at least twice the old size, double hashing with `1 + seed * 101 % (buckets - 1)`, duplicate assignment checked after a possible expansion, and descending bucket enumeration. It uses Mono's 64-bit non-randomised string hash: two 5381 accumulators alternately updated with `hash * 33 ^ codeUnit` up to the first NUL, then `hash1 + hash2 * 1566083941` in unchecked `int` arithmetic. Key equality still compares the whole string, including characters after a NUL. The order therefore no longer depends on the running `Hashtable`: Unity 7.0's CoreCLR layout differs and its string hash is randomised per process. `MonoOrderedTableTests` proves the model against `new Hashtable()` on Unity 6.7 Mono (skipped on CoreCLR, where the runtime table is the thing being replaced), including keys whose first code unit is NUL; the snapshots pass on both, and a replay case with a leading-NUL collect-time key asserts its captured order literally. See issue #128.

### Cake Race replays

Keep the existing casts and `TryParse` calls: a quoted level or time is a string and a numeric token fails the string cast; missing required keys make the replay invalid; a present `null` name survives; negative cake indices are kept for explosion scoring. Order does not matter for well-formed replay fields, but `TrimmedString()` writes `collectTimes` in the parsed dictionary's order, so it uses the same single-pass `MonoOrderedTable` order and the stored text stays stable across runtimes. MiniJSON rejects escaped surrogate halves and accepts some loose separators, so check real replay payloads before relying on Json.NET's stricter or looser acceptance.

### JsonFx

Exact-case member names, unknown members skipped, missing ones left at their defaults, duplicates assigned in read order. The shipped `gameconfig.bytes` holds only strings and booleans, but spells `"BuildTypeAppup"` where the property is `BuildTypeAppUp`; JsonFx ignores it, while Json.NET's case-insensitive fallback would bind it. The shipped value is `false`, which hides the difference. Read with exact names into the existing type.

### SharpJson

Every number becomes an invariant `float`; objects are `Dictionary<string, object>` in insertion order, last duplicate wins, explicit nulls kept. A scan of all 34 exports found no duplicate keys and no difference between parsing straight to `float` and parsing to `double` first, over 11,105 distinct numeric lexemes (system C parser; confirm on Unity).

## Package

`Packages/manifest.json` pins `com.unity.nuget.newtonsoft-json` 3.2.2 directly (Json.NET 13.0.2; `com.unity.pipeline` asks for 3.0.2 transitively). The package is under the Unity Companion License with MIT notices for Json.NET, and is already listed in `THIRD-PARTY-NOTICES.md`. It ships an AOT DLL for IL2CPP. Keep the intentional `preserve="all"` in `Assets/link.xml`; read tokens directly and assign explicitly so IL2CPP sees every use, and run the changed loaders in macOS and iOS players before adding any preservation entries.

## Pull requests, in order

1. **Build configuration to Newtonsoft; delete JsonFx.** An EditMode test compares every `BuildConfiguration` property from the shipped asset against the old reader, plus a `BuildTypeAppup: true` case that would expose case-insensitive binding.
2. **App config pipeline; delete the unused daily file reader.** Implemented in F4 step 2; issue #128 replaced the runtime `Hashtable` with `MonoOrderedTable` so the snapshots no longer depend on the runtime. Compare the five real sections against the old two-pass result: crate thresholds in order, catalog grants and first matches, both loot wheel lists and the inverse-weight sum's float bits. A seeded crate opening through the part retries must end with the same `Random.state`. Run the strict physics replay once.
3. **Replay reads; delete MiniJSON.** Implemented in F4 step 3 (`.agents/notes/implemented/simplification/2026-12-01-cake-race-replay-newtonsoft.md`), including the malformed inputs the two readers treat differently. Same single-pass reader, writer unchanged. Compare validity, fields, cake lookups, explosion scores and personal-best decisions on the real writer's output, an anonymised saved personal best, and real matchmaking and leaderboard payloads; round-trip through `SettingsData` and check the stored replay string. The save-compat fixture has no Cake Race replay yet.
4. **SharpJson goes with the Spine runtime** (`.agents/notes/proposed/architecture/2026-11-30-bake-spine-to-native.md`). Swapping Spine's parser on its own would mean editing vendor code, which the rules allow only to delete or replace it.

## Not verified

- `MonoOrderedTable` on shipped players (IL2CPP); the model was checked against Unity 6.7 editor Mono and the five snapshots, not a player.
- Culture parity for signed integers under the locales the game runs in.
- Whether current live PlayFab replay payloads are accepted identically.
