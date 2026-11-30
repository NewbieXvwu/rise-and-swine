# Agent Note: 清理 gameconfig 里的旧平台开关

Status: implemented

## Problem

`Assets/Resources/gameconfig.bytes` 是 Android 2.3.6 构建留下的 `BuildConfiguration`，由 `BuildCustomizationLoader` 用 JsonFx 按属性名反序列化。里面的 `EnableAds`、`EnableFlurry`、`CustomerId`、`SkynestBackend` 来自已经不存在的平台/广告/统计链路；`EnableCheats` 则是这个 fork 特意为玩家打开的。逐个确认读者后，前四个要么没人读，要么只让一组平台分支永远为假，只有 `EnableCheats` 还在改变玩家看到的东西。

## Decision

- `EnableCheats: true` 保留。`BuildCustomizationLoader.CheatsEnabled` 仍被 `InGameFlightMenu`（作弊按钮）、`RewardSystem`（计时器调试）、`VisibilityConditionManager`（条件 33）、`LevelInfo` 和 `DesktopSettingsPanel` 读取，且这些代码没有 `#if UNITY_EDITOR` 包裹；release 包里确实会显示作弊入口。f0c1d870 的提交说明就是“为玩家打开 cheats menu”。删掉键会让属性默认成 false，直接关闭玩家可见功能，因此不动。
- `EnableAds`、`EnableFlurry`：全仓库没有读者，删除属性与键。
- `CustomerId`：只有 `"GooglePlay"`，`PartCounter` 的 amazon/nook 分支、`SandboxSelector` 的 nook 判断、`IapManager` 的 amazon/apple 促销 ID、`LevelsUnlockDialog` 的 chinatelecom 分支和 `IsOdyssey` 都因此为假。平台定制已经不在这个 fork 的发布范围内，删除属性与键，并按当前值折叠这些分支：`PartCounter` 不再换 shader，`SandboxSelector` 去掉 nook 项，`IapManager` 一律返回普通商品 ID，`LevelsUnlockDialog` 不再处理 chinatelecom，`IsOdyssey` 返回 false。
- `SkynestBackend`：Skynest SDK 已经不在，唯一读者是 `HatchManager.IsProductionBuild()`，它只决定 PlayFab 用 production 还是 dev title。当前配置固定为 `"production"`，因此删除属性与键，并让 `IsProductionBuild()` 返回 true；`PlayFabManager` 和 `NetworkManager` 仍拿到生产 title。`PlayFabManager.prefab` 里的 `devTitleID` 字段保留，避免改 Unity YAML。
- `gameconfig.bytes` 的缩进、逗号后空格和无结尾换行保持不变。

## Alternatives considered

- **保留这些键当作文档** — 看起来省事；但没人读的键会和真实配置混在一起，下次改配置的人无法判断哪些还生效。
- **把 `CustomerId` / `SkynestBackend` 的旧值搬到代码默认值** — 能保持行为；但会把过时的平台判断继续留在代码里，还要保留一个永远为真的字符串比较。
- **删掉 `EnableCheats` 并把默认值改成 true** — 行为相同；但玩家可见的开关会从配置里消失，违反“不要悄悄开关玩家功能”的要求，而且 mod 作者也失去覆盖点。

## Consequences

- 配置里只剩仍然生效的开关；旧配置即使带着被删的键也会被 JsonFx 静默忽略。
- `PartCounter`、`SandboxSelector`、`IapManager`、`LevelsUnlockDialog` 里少了一组永远不执行的平台分支。
- `IsOdyssey` 现在是常量 false；未来若真的要恢复 Odyssey 数据，需要重新引入它的数据来源，而不是改回这个键。
- `PlayFabManager.devTitleID` 暂时没有读者，但序列化字段保留在 prefab 中。
