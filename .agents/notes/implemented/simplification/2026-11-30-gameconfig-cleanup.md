# Agent Note: 清理 gameconfig 里的旧平台开关

Status: implemented

## Problem

`Assets/Resources/gameconfig.bytes` 是 Android 2.3.6 构建留下的 `BuildConfiguration`，由 `BuildCustomizationLoader` 按属性名反序列化（当时是 JsonFx；F4 后换成了 Newtonsoft，见 [构建配置迁移](2026-12-01-build-config-newtonsoft.md)）。删掉 IAP 与广告的那个 PR（#41）已经带走了 `EnableIAP`、`EnableAds`、`EnableFlurry`、`IapProvider` 和这些键唯一的读者 `IapManager`；剩下的 `CustomerId`、`SkynestBackend` 只让一组平台分支永远为假或固定在同一个值。`EnableCheats` 则是这个 fork 特意为玩家打开的。逐个确认读者后，这两个键都没有再改变任何玩家可见的东西，只有 `EnableCheats` 还在生效。

## Decision

- `EnableCheats: true` 保留。`BuildCustomizationLoader.CheatsEnabled` 仍被 `InGameFlightMenu`（作弊按钮）、`RewardSystem`（计时器调试）、`VisibilityConditionManager`（条件 33）、`LevelInfo` 和 `DesktopSettingsPanel` 读取，且这些代码没有 `#if UNITY_EDITOR` 包裹；release 包里确实会显示作弊入口。ad28e030 的提交说明就是“为玩家打开 cheats menu”。删掉键会让属性默认成 false，直接关闭玩家可见功能，因此不动。
- `CustomerId`：只有 `"GooglePlay"`。`PartCounter` 的 amazon/nook 分支、`LevelsUnlockDialog` 的 chinatelecom 分支和 `IsOdyssey` 都因此为假，删除属性与键，并按当前值折叠这些分支：`PartCounter` 不再换 shader，`LevelsUnlockDialog` 不再处理 chinatelecom，`IsOdyssey` 返回 false。`SandboxSelector` 原来还有一项 nook 判断，但它所在的整段平台判断已经随 `IapManager` 删除而在 #41 里消失（`SandboxButtonSpecialIAP` 现在就是走金币购买 `S-F` 的入口，不再被销毁），所以这里没有可折叠的残留。
- `SkynestBackend`：Skynest SDK 已经不在，唯一读者是 `HatchManager.IsProductionBuild()`，它只决定 PlayFab 用 production 还是 dev title。当前配置固定为 `"production"`，因此删除属性与键，并让 `IsProductionBuild()` 返回 true；`PlayFabManager` 和 `NetworkManager` 仍拿到生产 title。`PlayFabManager.prefab` 里的 `devTitleID` 字段保留，避免改 Unity YAML。
- `EnableAds`、`EnableFlurry`、`EnableIAP`、`IapProvider` 与 `IapManager` 已由 #41 删除，这个 PR 不重复处理；#41 的说明记录在 [`2026-11-30-economy-without-iap-and-ads.md`](../../proposed/feature/2026-11-30-economy-without-iap-and-ads.md)。
- `gameconfig.bytes` 的缩进、逗号后空格和无结尾换行保持不变。

## Alternatives considered

- **保留这些键当作文档** — 看起来省事；但没人读的键会和真实配置混在一起，下次改配置的人无法判断哪些还生效。
- **把 `CustomerId` / `SkynestBackend` 的旧值搬到代码默认值** — 能保持行为；但会把过时的平台判断继续留在代码里，还要保留一个永远为真的字符串比较。
- **删掉 `EnableCheats` 并把默认值改成 true** — 行为相同；但玩家可见的开关会从配置里消失，违反“不要悄悄开关玩家功能”的要求，而且 mod 作者也失去覆盖点。

## Consequences

- 配置里只剩仍然生效的开关（`EnableCheats`、`EnableRovioNews`、`EnableTrialModeSimulation` 和 `BuildType*`）；旧配置即使带着被删的键也会被 `BuildConfigurationReader` 静默忽略。
- `PartCounter`、`LevelsUnlockDialog` 里少了一组永远不执行的平台分支。
- `IsOdyssey` 现在是常量 false；未来若真的要恢复 Odyssey 数据，需要重新引入它的数据来源，而不是改回这个键。
- `PlayFabManager.devTitleID` 暂时没有读者，但序列化字段保留在 prefab 中。
