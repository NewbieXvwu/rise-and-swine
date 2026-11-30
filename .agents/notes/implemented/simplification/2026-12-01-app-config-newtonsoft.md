# Agent Note: 应用配置管线从 MiniJSON 迁到 Newtonsoft

Status: implemented

## Problem

`SecureJsonManager.Initialize` 先用 MiniJSON 解析 `Resources/rawAppConfig.bytes`，取出一个 section 再编码回字符串，回调又用 MiniJSON 解析一次，最后 `JsonValue` 把 `Hashtable`/`ArrayList` 复制成泛型集合。第二次解析的表枚举顺序就是消费者实际看到的顺序，而它会影响奖励选择：战利品箱的累计阈值、转盘反权重的 float 加法、目录发放顺序和商店 ribbon 都按这个顺序处理。F4 要删掉 MiniJSON，但不能改变这些顺序、值类型（数字统一 box 成 `double`）、显式 `null` 和重复键后值覆盖前值的行为。

## Decision

- 新增 `AppConfigJson.ReadSection`：用 `JsonTextReader`（`DateParseHandling.None`）把整份配置读进默认 `Hashtable`/`ArrayList`，数字转 `double`，重复键按出现顺序覆盖；然后递归地把选中 section 的 `Hashtable` **按它的枚举顺序**插入一个新的 `Hashtable`，数组同样重建。没有文本编码/再解析。
- `SecureJsonManager.Initialize` 的回调从 `Action<string>` 改成 `Action<object>`，把第二次 `Hashtable` 直接交给消费者；消费者用 `JsonValue.ToDictionary` 复制成原来的泛型集合。
- `GameConfigurationManager`、`VirtualCatalogManager`、`LootCrateRewards` 和 `DailyChallengeProgram` 的输入改成对象；`DailyChallengeProgram` 里没有调用方的 `LoadData` 文件读取器和 `SPECIAL_DAYS_JSON`、`DEFAULT_PROGRAM_JSON` 两个常量删除。
- 这一步之后 MiniJSON 只剩 `CakeRaceReplay`；F4 步骤 3 把它也改到同一个读取器（第一遍挪到 `JsonValue.Read`）并删除了 MiniJSON，见 [cake-race-replay-newtonsoft](2026-12-01-cake-race-replay-newtonsoft.md)。
- 测试在 `Assets/Tests/AppConfig/`：先比较旧/新管线的五个 section（递归键序列、值、值类型），以及转盘反权重 float 位、箱子阈值序列、目录顺序和按 seed 的 `Slot.GetRewards` 最终 `Random.state`；通过后把旧管线产物保存为 `Fixtures/`，切换实现后继续与这些快照比较。

## Alternatives considered

- **单次解析，或先排序再建字典** — 代码更短；但消费者看到的正是第二次 `Hashtable` 的枚举顺序，单次/排序都会改变箱子阈值和转盘概率，属于行为变化。
- **用 Newtonsoft 的 `JsonSerializer` 直接反序列化成 `Dictionary<string,object>`** — 省掉显式第一遍；但默认 `Dictionary` 的枚举顺序不是 MiniJSON 的桶顺序，且重复键/`null`/数字 box 类型需要额外配置，难以证明等同。
- **保留文本往返，只把解析器换成 Newtonsoft** — 看似最小；但 Newtonsoft 的序列化格式和 MiniJSON 的转义/数字格式不同，第二遍的输入顺序仍不可控，且保留了不必要的开销。
- **同时删掉 MiniJSON** — 能一次完成 F4；但 `CakeRaceReplay` 还在用，按计划留给步骤 3。

## Consequences

- **收益**：应用配置不再经过“解析 → 编码 → 再解析”，消费者拿到的顺序和值类型由显式两遍构造保证；五个真实 section、转盘 float 位、箱子阈值、目录顺序和 200 次/槽的随机序列都有快照测试。
- **代价与已知上限**：顺序等价只在同一 Unity/Mono 运行时成立，快照是在本机生成的；换运行时需要重录。`Slot.GetRewards` 的 seed 测试不包含 `LootCrateOpenDialog` 的重复零件重试，因为那需要已解锁零件和场景状态，重复重试仍靠结构化的阈值序列覆盖。
- **没有行为变化**：shipped 配置的五个 section 与旧管线逐项相同；没有改存档、关卡数据或 prefab。
- **删除的代码**：`DailyChallengeProgram.LoadData` 和两个文件名常量在树里没有调用方。

## Verification

```sh
python3 -I tools/check.py
unity command test run --mode editor --filter AppConfigTests --async-tests true --project-path "$PWD"
```

本机结果：切换前旧/新比较 5/5 通过（0.08 秒）；切换后快照比较 5/5 通过（0.05 秒）；full EditMode 48/48（109.94 秒，其中 `PhysicsReplayTests.Strict` 86.62 秒）；full PlayMode 27/27（13.22 秒，包含 `PlayModeSmokeTests`）。
