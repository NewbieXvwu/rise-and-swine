# Economy

This fork has no real-money purchases and no working advertisements. Every
purchase in the shop spends snout coins, and the rewards that used to ask for
a video are free with a cooldown. `BuildTypeContentLimited` is `false`, so the
full version is always available.

The numbers below come from `Assets/Resources/rawAppConfig.bytes` (sections
`gameconfiguration`, `virtualcatalog` and `lootcraterewards`) and from the
constants in the scripts named in each section.

## Currencies

| Currency | Stored as | Used for |
|---|---|---|
| Snout coins | `SnoutCoins` in `GameProgress` | Shop items, instant crate opening, loot-wheel spins, missing scrap, sandbox and race-level unlocks |
| Scrap | `Scrap` in `GameProgress` | Crafting parts in the workshop |

`GameProgress.AddSnoutCoins` does nothing in the Odyssey customization, which
this fork does not use. Coins start at 0 on a fresh save.

## Snout coin sources

| Source | Amount | Notes |
|---|---|---|
| Level completion objectives | 1 per objective, 3 per level | `level_complete_snout_reward` has `One`, `Two` and `Three` = 1. An objective pays only the first time its coin check is collected. While the double reward is active the payout is doubled. |
| Double-reward button | 50, plus 1 per objective already collected this run (up to 53) | `double_reward_coin_reward` plus the level star values. Free, once per 30 minutes; while active (30 minutes) level-completion coin pickups pay double. |
| Level-complete extra-coins button | 50 | `extra_coins_video`. Free, once per 30 minutes. |
| Cake Race season reward | 60-405 | Based on the local weekly win tier and cup, see below. |
| King Pig feeding | 1-3 | `king_pig_snout_reward`. |
| Sandbox star box / part box | 1 each | `star_box_snout_value`. The double reward doubles it. |
| Free Cardboard crate | Contents only | One free crate every 4 hours; the crate reward table currently has no coin rewards. |
| Loot crates | None | Every `CoinChance` in `lootcraterewards` is 0 in this build. |
| Loot wheel | None | The wheel gives parts, scrap, desserts and power-ups, never coins. |
| Debug cheat | 1000 | Cheats menu only, not part of normal play. |

## Snout coin sinks

### Shop and unlocks

All shop prices are in `virtualcatalog`; all of them use `SnoutCoin`.

| Item | Price |
|---|---|
| Blueprint single / small / medium / large / huge | 120 / 200 / 450 / 1500 / 8000 |
| Super glue single / small / medium / large / huge | 80 / 200 / 450 / 1500 / 4500 |
| Super magnet single / small / medium / large / huge | 120 / 200 / 450 / 1500 / 8000 |
| Turbo charge single / small / medium / large / huge | 50 / 200 / 450 / 1500 / 2400 |
| Night vision single / small / medium / large / huge | 80 / 200 / 450 / 1500 / 4500 |
| Starter / medium / big / huge power-up bundle | 360 / 3000 / 5500 / 15000 |
| Wooden / metal / gold crate | 160 / 360 / 720 |
| Wooden crate sale (legacy catalog entry) | 80 |
| Field of Dreams sandbox (`S-F`) | 300 |
| Basic mechanic (`PermanentBlueprint`) | 1500 |

The sandbox and race-level entry points also read these catalog IDs:

| Unlock | Price |
|---|---|
| First normal sandbox unlock | 50 |
| Second normal sandbox unlock | 100 |
| Little Pig Adventure sandbox | 300 (same as Field of Dreams) |
| Road Hogs level unlock | 50 |
| Road Hogs star unlock | 2 |
| Sandbox statue / skull collectable unlock | 50 each |

The `level_row_*` entries (20 to 60 coins) remain in the catalog but the
level-row unlock UI was removed with the ad unlock.

### Instant crate opening

`LootCrateSlot.GetSnoutCoinPrice` charges `15 * hours left`, rounded down and
clamped to 2-9999 coins. The `lootcrate_open_hour_rates` values are 15 for
every crate. Opening a crate normally is free; this is the price of skipping
the timer.

| Crate | Normal time | Instant-open price at full timer |
|---|---|---|
| Cardboard | 2 h | 30 |
| Glass | 4 h | 60 |
| Wood | 8 h | 120 |
| Bronze | 16 h | 240 |
| Metal | 24 h | 360 |
| Marble | 28 h | 420 |
| Gold | 48 h (script fallback; not in `lootcrate_open_times`) | 720 |

### Other coin sinks

| Sink | Price |
|---|---|
| Loot-wheel spin | First spin is free. Later spins use `roundTo10((averageRewardValue * (1 - 0.9) + spin * averageRewardValue * 2 * 0.9 / totalRewards) * 1)`, from `loot_wheel_spin_price_params`; prices rise with each paid spin. |
| Buying missing scrap | 3 coins per scrap (`scrap_to_coin_value`). |
| Cake Race cup entry | No entry fee. |

## Scrap

### Sources

| Source | Amount |
|---|---|
| Salvaging a duplicate part | 30 Common / 55 Rare / 110 Epic (`part_salvage_rewards`) |
| Loot crates | Scrap appears in the 50% scrap slice of the crate table, with 5-75 depending on the crate; the exact table is `lootcraterewards`. |
| Loot wheel | 25 or 50 scrap (`loot_wheel_prize_amounts`) |
| King Pig feeding | 1-3 (`king_pig_scrap_reward`) |
| Workshop introduction | 80 (the Common craft price) |

### Sinks

| Sink | Amount |
|---|---|
| Craft a Common part | 80 |
| Craft a Rare part | 160 |
| Craft an Epic part | 320 |
| Craft an alien part | 3000 |

The scrap balance is what the workshop's crafting machine consumes. Buying
missing scrap with coins adds scrap but does not spend it.

## Cake Race season rewards

A season is settled once (`cake_race_rewarded_week`) as soon as the local
calendar week moves past the week the wins were recorded under. Both that key
and the wins week store the ISO year together with the week, so they keep
counting across the year boundary instead of repeating every year. The settlement
runs whenever the cake race menu opens, offline as well as online, and it
grants the coins and the season chest together before the settled week is
stored. The tier comes from the number of races won locally during that week,
online or offline:

| Local wins that week | Reward tier |
|---|---|
| 15 or more | rank 1 tier |
| 7 to 14 | rank 10 tier |
| 3 to 6 | rank 50 tier |
| fewer than 3 | no reward |

Each tier uses the existing cup reward table. The base coin amount by tier is
135 / 75 / 60 for rank 1 / 10 / 50, and the cup multiplier is added on top:

| Cup | Multiplier |
|---|---|
| 1 | 0% |
| 2 | 15% |
| 3 | 30% |
| 4 | 50% |
| 5 | 100% |
| 6 | 200% |

So the rank-1 tier pays 135 coins in cup 1 and 405 in cup 6. The cup crate
reward still follows the old top-five rule, so only the rank-1 tier receives a
crate: cup 1 Glass, cup 2 Wood, cup 3 Bronze, cup 4 Metal, cup 5 Marble and
cup 6 Gold. The leaderboard itself remains viewable online but no
longer decides the reward.

## Free rewards that used to need an ad

| Reward | Cooldown | Where |
|---|---|---|
| Double reward (50 coins plus the level's collected star coins, and 30 min of doubled level coins) | 30 min | Level-complete screen and the King Pig feed level |
| Level-complete +50 coins | 30 min | Level-complete menu |
| Cardboard crate | 4 h | Main menu and Cake Race menu |
| Daily-challenge location reveal | none | Opening the daily challenge reveals the location |
| Branded mechanic gift (one random power-up) | 2 per day, 24 h reset | Every fifth retry in a non-sandbox level; no promo texture is shown |

The +2 s time reward button is unchanged and stays free.

## Removed from the economy

- Real-money snout-coin packs, the Starter/Piggy Pack, coin and crate sale
  pop-ups, and the full-version unlock.
- The gold-crate three-pack.
- All IAP, product-list, restore and advertisement code. The shop is now
  `ShopManager` (`ShopManager.cs`), and only `snout` prices are read from the catalog.

## Where to change the numbers

- Shop prices, bundle contents and the sandbox/mechanic unlocks:
  `Assets/Resources/rawAppConfig.bytes`, `virtualcatalog`.
- Crate contents: the same file, `lootcraterewards`.
- Timings, multipliers and reward amounts: `gameconfiguration` in the same
  file; the free-crate and extra-coins cooldowns are constants in
  `FreeCrateAdReward.cs` and `ExtraCoinsRewardButton.cs`.
- Cake Race thresholds and settlement: `CakeRaceMenu.cs`.
- Scrap craft prices and salvage values: `gameconfiguration`
  (`part_crafting_prices`, `part_salvage_rewards`, `scrap_to_coin_value`).
