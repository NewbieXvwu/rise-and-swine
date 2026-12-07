# Agent Note: 应用配置管线从 MiniJSON 迁到 Newtonsoft

Status: implemented

## Problem

`SecureJsonManager.Initialize` 先用 MiniJSON 解析 `Resources/rawAppConfig.bytes`，取出一个 section 再编码回字符串，回调又用 MiniJSON 解析一次，最后 `JsonValue` 把 `Hashtable`/`ArrayList` 复制成泛型集合。第二次解析的表枚举顺序就是消费者实际看到的顺序，而它会影响奖励选择：战利品箱的累计阈值、转盘反权重的 float 加法、目录发放顺序和商店 ribbon 都按这个顺序处理。F4 要删掉 MiniJSON，但不能改变这些顺序、值类型（数字统一 box 成 `double`）、显式 `null` 和重复键后值覆盖前值的行为。这个顺序来自运行时的 `Hashtable`：Unity 7.0 的 CoreCLR 桶布局与 6.7 的 Mono 不同，字符串哈希还按进程随机化，所以只靠 `Hashtable` 无法跨运行时保持顺序（issue #128）。

## Decision

- 新增 `AppConfigJson.TryReadSection`：用 `JsonValue.Read`（`JsonTextReader` + `DateParseHandling.None`）把整份配置读进 `MonoOrderedTable`/`ArrayList`，数字转 `double`，重复键按出现顺序覆盖；然后递归地把选中 section 的表 **按它的枚举顺序**插入一个新的 `MonoOrderedTable`，数组同样重建。没有文本编码/再解析。
- 新增 `Desktop/MonoOrderedTable`：只接受 string 键，按 Unity 6.7 Mono 的 `Hashtable` 规则计算桶布局（初始 3 桶、0.72 装载因子、扩容取 2 倍后的第一个质数、`1 + seed * 101 % (buckets - 1)` 双哈希、从高到低枚举），并使用 Mono 的 64 位非随机字符串哈希（两个 5381 累加器交替处理 UTF-16 code unit，遇到第一个 `\0` 停止；键相等仍比较整串）。两遍配置和回放的 `collectTimes` 单遍读取都走它，因此顺序不再取决于运行时的 `Hashtable`。见 [json-unification](../../../../docs/research/json-unification.md) 与 issue #128。
- `SecureJsonManager.Initialize` 的回调从 `Action<string>` 改成 `Action<object>`，把第二次表直接交给消费者；消费者用 `JsonValue.ToDictionary` 复制成原来的泛型集合。
- `GameConfigurationManager`、`VirtualCatalogManager`、`LootCrateRewards` 和 `DailyChallengeProgram` 的输入改成对象；`DailyChallengeProgram` 里没有调用方的 `LoadData` 文件读取器和 `SPECIAL_DAYS_JSON`、`DEFAULT_PROGRAM_JSON` 两个常量删除。
- 这一步之后 MiniJSON 只剩 `CakeRaceReplay`；F4 步骤 3 把它也改到同一个读取器（第一遍挪到 `JsonValue.Read`）并删除了 MiniJSON，见 [cake-race-replay-newtonsoft](2026-12-01-cake-race-replay-newtonsoft.md)。
- 测试在 `Assets/Tests/AppConfig/`：先比较旧/新管线的五个 section（递归键序列、值、值类型），以及转盘反权重 float 位、箱子阈值序列、目录顺序和按 seed 的 `Slot.GetRewards` 最终 `Random.state`；通过后把旧管线产物保存为 `Fixtures/`，切换实现后继续与这些快照比较。新增 `MonoOrderedTableTests` 在 6.7 Mono 上用固定种子生成键集，与 `new Hashtable()` 逐对比较一遍和两遍后的顺序，覆盖碰撞、空键、非 ASCII、内嵌 `\0`、前导 `\0` 以及扩容阈值上的重复赋值；7.0 CoreCLR 上跳过并说明原因。
- 按种子的木箱奖励序列（`slot-rewards.txt`）按运行时分两份。废料奖励是 `Mathf.RoundToInt(scrap * (1f + variation / 100f))`：6.7 Editor 的 Mono 用双精度保存 float 中间值，CoreCLR（7.0 Editor）和 IL2CPP 播放器每一步都舍入到单精度（见 [桌面脚本后端](../../proposed/architecture/2026-12-05-desktop-scripting-backend.md) 的浮点探针）。第 7 个槽位里 75 废料、+6 % 在双精度下是 79.5、舍入成 80，在单精度下是 79.49999、舍入成 79；7.0 金丝雀（run 47793300926）抓到的序列只有这一项不同，`Random.state` 各行相同。所以 79 才是发行版 IL2CPP 给的值，Mono 的 80 是 Editor 专有的；测试在 Mono 上比 `slot-rewards.txt`，在其他运行时比 `slot-rewards-single-precision.txt`（用 `Type.GetType("Mono.Runtime")` 判断，与 `MonoOrderedTableTests` 相同）。没有改游戏代码去强制单精度：那会改变 6.7 Editor 的行为，而 Editor 与 IL2CPP 在物理代码里的同类差异本来就按后端分开记基线。其余快照测试在 6.7 和 7.0 上用同一份夹具都通过。

## Alternatives considered

- **单次解析，或先排序再建字典** — 代码更短；但消费者看到的正是第二次 `Hashtable` 的枚举顺序，单次/排序都会改变箱子阈值和转盘概率，属于行为变化。
- **用 Newtonsoft 的 `JsonSerializer` 直接反序列化成 `Dictionary<string,object>`** — 省掉显式第一遍；但默认 `Dictionary` 的枚举顺序不是 MiniJSON 的桶顺序，且重复键/`null`/数字 box 类型需要额外配置，难以证明等同。
- **保留文本往返，只把解析器换成 Newtonsoft** — 看似最小；但 Newtonsoft 的序列化格式和 MiniJSON 的转义/数字格式不同，第二遍的输入顺序仍不可控，且保留了不必要的开销。
- **同时删掉 MiniJSON** — 能一次完成 F4；但 `CakeRaceReplay` 还在用，按计划留给步骤 3。

## Consequences

- **收益**：应用配置不再经过“解析 → 编码 → 再解析”，消费者拿到的顺序和值类型由显式两遍构造保证；五个真实 section、转盘 float 位、箱子阈值、目录顺序和 200 次/槽的随机序列都有快照测试。顺序由 `MonoOrderedTable` 计算，不再依赖运行时的 `Hashtable`，6.7 和 7.0 使用同一顺序。
- **代价与已知上限**：`MonoOrderedTable` 只处理 string 键（配置和回放只有 string 键）；它复刻的是 Unity 6.7 Mono 的桶布局，所以 7.0 上也按 6.7 的顺序比较，而不是按 CoreCLR 的顺序。`Slot.GetRewards` 的 seed 测试不包含 `LootCrateOpenDialog` 的重复零件重试，因为那需要已解锁零件和场景状态，重复重试仍靠结构化的阈值序列覆盖。
- **没有行为变化**：shipped 配置的五个 section 与旧管线逐项相同；没有改存档、关卡数据或 prefab。
- **删除的代码**：`DailyChallengeProgram.LoadData` 和两个文件名常量在树里没有调用方。

## Verification

```sh
python3 -I tools/check.py
unity command test run --mode editor --filter AppConfigTests --async-tests true --project-path "$PWD"
unity command test run --mode editor --filter MonoOrderedTableTests --async-tests true --project-path "$PWD"
```

本机结果：切换前旧/新比较 5/5 通过（0.08 秒）；切换后快照比较 5/5 通过（0.05 秒）；full EditMode 48/48（109.94 秒，其中 `PhysicsReplayTests.Strict` 86.62 秒）；full PlayMode 27/27（13.22 秒，包含 `PlayModeSmokeTests`）。

本轮改动另外用 Unity 6.7 自带的 Mono 6.13 `unityjit-macos` 配置（未打开 Unity）验证：`MonoOrderedTable` 对 `new Hashtable()` 跑了 134 组固定种子键集的一遍/两遍比较（含前导 `\0` 的键），0 失败；同一实现重建五份 `Fixtures/`，5/5 逐字节一致。Unity EditMode、PlayMode 和 7.0 canary 由维护者运行。
