# Agent Note: 用泛型集合替换配置与目录的 Hashtable/ArrayList

Status: implemented

## Problem

反编译代码把 MiniJSON 返回的非泛型对象图直接存成 `Hashtable` / `ArrayList`。这些类型没有编译期类型检查，读写要靠强制转换；但直接换成 `Dictionary` 又会改变枚举顺序。`ConfigData.Keys` 的顺序决定 `PurchaseInfo`、`Shop` 选中哪一条折扣，虚拟目录的 `rewards` 顺序决定 `PurchaseInfo`、`IapManager.GetPurchaseItemTypeCount` 取到哪个礼包数量，`LootCrateRewards` 的 `PartChances` 等表的顺序则决定同一个 `Random.Range` 落到哪个奖励。顺序不能靠“看起来一样”保证。

## Decision

- 新增 `Assets/Scripts/Assembly-CSharp/Desktop/JsonValue.cs`，在 MiniJSON 边界把 `IDictionary` / `IList` 递归转成 `Dictionary<string, object>` / `List<object>`。转换时按源表当前的枚举顺序插入；没有删除的 `Dictionary` 按插入顺序枚举，因此后续代码看到的顺序与旧 `Hashtable` 完全一致。
- 第三方 `MiniJSON` 不改。`SecureJsonManager` 仍用 `IDictionary` 持有 `rawAppConfig` 的子树，并把原始对象交回 `MiniJSON.jsonEncode`，因为 MiniJSON 只序列化 `Hashtable` / `ArrayList`。
- 游戏侧 API 改为泛型：`GameConfigurationManager.GetValues` 返回 `Dictionary<string, string>`，`VirtualCatalogManager.GetProductRewards` 返回 `Dictionary<string, string>`，`VirtualProductInfo.rewards` 改为 `Dictionary<string, string>`。`ConfigData` 继续用并行的 `keys` / `values` 列表保存顺序，避免 `Keys` / `Values` 变成字典枚举。
- `ConfigData` 的 `ToHashtable` 改成 `ToDictionary`。旧实现新建 `Hashtable` 时会重新散列，顺序与 `keys` 列表不同；新实现按 `keys` 列表顺序插入。唯一枚举 `GetValues` 结果的 `Shop.UpdateBestPrices` 按 Android 道具 ID 分行，当前数据每个 ID 只有一条，顺序不影响结果。
- `IngameCamera` 的字符串协程已在 1a545757 改为 `IEnumerator` / `Coroutine` 重载，本次不再改动。

## Alternatives considered

- **直接改 MiniJSON 用泛型集合** — 最彻底；但 MiniJSON 属于第三方代码，规则要求不编辑，而且会改变库的公开边界。
- **保留顺序敏感的表为 `Hashtable`** — 能保证顺序；但会留下半套非泛型类型，而且 `Dictionary` 按插入顺序枚举已足够。真正需要显式顺序的地方（`ConfigData`）已经有列表。
- **用 `List<KeyValuePair<,>>` 保存所有表** — 顺序最直白；但查询要线性扫描，改动面远大于收益。

## Consequences

- 游戏代码里不再出现 `Hashtable` / `ArrayList`；MiniJSON 边界仍然是非泛型对象图。
- 顺序保证依赖“`Dictionary` 无删除时按插入顺序枚举”这一运行时行为。以后若在 `JsonValue` 转换后删除条目，或换成别的字典实现，需要重新检查礼包、折扣和掉落表。
- `GetValues`、`GetProductRewards` 等程序集内 API 的返回类型变了；按旧类型编译的代码模组需要重新编译，存档和关卡数据不受影响。
